using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Data.Card;
using Data.Effect;
using Gameplay.Battle.ActionQueue;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Cost;
using Gameplay.Card.Zones;
using Gameplay.Data;
using Gameplay.Data.Node;
using Gameplay.Target;
using Managers;
using UnityEngine;

namespace Gameplay.Card.Runtime
{
    /// <summary>出牌流程编排：组装 ActionStep 链、消费步骤结果、提交边界（Payment.Commit → 动画 → PlayCard → 效果装配入队）。
    /// 不实现代价规则、不判断目标合法性。</summary>
    public class CardPlayer : SceneSingleton<CardPlayer>
    {
        [SerializeField] private HandView _handView;

        #region Unity Lifecycle
        private void Start()
        {
            if (_handView == null)
                _handView = FindFirstObjectByType<HandView>();
        }
        #endregion

        # region Public API - 出牌流程
        /// <summary>出牌意图（CardViewController.PlayedState.OnEnter 直调）。</summary>
        public void OnPlayRequested(int cardId)
        {
            var manager = CardManager.Instance;
            if (manager == null) return;
            var card = FindCard(cardId);
            if (card == null) return;
            if (!TryGetView(cardId, out var view)) return;

            if (!CostSystem.CanPlay(card.Cost, manager.HandModels, 0, card.CardId))
            {
                view.NotifyCancelled();
                Debug.Log("[CardPlayer] 代价不足，取消出牌");
                return;
            }

            Debug.Log($"[CardPlayer] 开始出牌流程：{card.CardName}（代价 {card.Cost.DiscardCount}，效果 {card.Data.Effects.Count} 条）");
            PlayCardAsync(card, view).Forget();
        }
        #endregion

        #region Private API - 私有辅助方法
        private async UniTaskVoid PlayCardAsync(CardModel card, CardViewController view)
        {
            var ctx = new ActionContext
            {
                PlayedCard = card,
                Player = this,
                Payment = new PaymentSession(card.Cost),
            };

            var steps = BuildSteps(card, view.transform);
            try
            {
                foreach (var step in steps)
                {
                    step.OnEnter(ctx);
                    try
                    {
                        var result = await step.ExecuteAsync();
                        HandleStepResult(step, result, ctx);
                    }
                    finally
                    {
                        step.OnExit();
                    }
                }

                if (!ctx.Payment.Validate())
                    throw new OperationCanceledException("支付组合校验失败");

                if (!ctx.Payment.Commit())
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 支付提交失败");

                CommitPlay(card, view, ctx);
            }
            catch (OperationCanceledException)
            {
                ctx.Payment.Cancel();
                view.NotifyCancelled();
            }
        }

        private void CommitPlay(CardModel card, CardViewController view, ActionContext ctx)
        {
            // 动画须在 PlayCard 之前：PlayCard 触发 CardZoneChangedEvent → HandView 回收视图
            view.PlayUseAnimation(() =>
            {
                CardManager.Instance.PlayCard(card.CardId);
                BuildAndEnqueueEffects(card, ctx);
            });
        }

        #region 效果装配（提交边界之后）
        private void BuildAndEnqueueEffects(CardModel card, ActionContext ctx)
        {
            var effects = card.Data.Effects;
            for (int i = 0; i < effects.Count; i++)
            {
                var entry = effects[i];
                if (entry.Payload == null)
                {
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 第 {i} 条效果缺少 Payload，跳过");
                    continue;
                }

                var ids = ResolveEffectTargets(card, entry, ctx, i);
                IGameAction ga = entry.Payload.Build(ids);
                if (ga == null)
                {
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 效果装配失败（目标不足），跳过");
                    continue;
                }

                BattleManager.Instance.ActionQueue.Enqueue(ga);
                Debug.Log($"[CardPlayer] {card.CardName} 效果入队：{ga.GetType().Name}（目标 {ids.Count} 个）");
            }
        }

        private IReadOnlyList<int> ResolveEffectTargets(CardModel card, CardEffectEntry entry, ActionContext ctx, int stepIndex)
        {
            var spec = entry.TargetSpec;
            if (spec.TargetType == TargetType.None)
                return Array.Empty<int>();

            switch (spec.SelectionMode)
            {
                case SelectionMode.Targeted:
                {
                    if (stepIndex >= ctx.StepResults.Count)
                    {
                        Debug.LogWarning($"[CardPlayer] {card.CardName} 缺少步骤结果，目标解析失败");
                        return Array.Empty<int>();
                    }
                    var selected = ctx.StepResults[stepIndex].TargetIds;
                    return entry.Payload is MoveCorePayload move
                        ? ResolveMoveCoreTargets(move, selected)
                        : selected;
                }
                case SelectionMode.Random:
                    return ResolveRandomTargets(card, spec);
                default:
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 的选择模式 {spec.SelectionMode} 未支持，目标解析为空");
                    return Array.Empty<int>();
            }
        }

        /// <summary>随机目标：合法集抽 TargetCount 个不重复（RngSystem.CardTarget）。</summary>
        private static IReadOnlyList<int> ResolveRandomTargets(CardModel card, TargetSpec spec)
        {
            if (spec.TargetCount <= 0) return Array.Empty<int>();

            var source = new CardTargetSource(card.OwnerPlayerId, spec, null);
            var pool = new List<int>(TargetResolver.Resolve(source, Array.Empty<int>()));
            if (pool.Count == 0)
            {
                Debug.LogWarning($"[CardPlayer] {card.CardName} 无合法随机目标");
                return Array.Empty<int>();
            }

            int count = Mathf.Min(spec.TargetCount, pool.Count);
            var result = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                int index = RandomManager.Instance.GetNextInt(RngSystem.CardTarget, 0, pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }

            Debug.Log($"[CardPlayer] {card.CardName} 随机命中目标 [{string.Join(",", result)}]");
            return result;
        }

        /// <summary>烟雾目的地派生：选定核心所在节点 → Cross 相邻（非摧毁、排除自身）→ 随机 1（RngSystem.CoreMove），平铺为 [from, to]。</summary>
        private static IReadOnlyList<int> ResolveMoveCoreTargets(MoveCorePayload payload, IReadOnlyList<int> selectedIds)
        {
            if (selectedIds == null || selectedIds.Count == 0)
            {
                Debug.LogWarning("[CardPlayer] 烟雾目标解析：未选定核心");
                return Array.Empty<int>();
            }

            var model = BattleManager.Instance?.BattlefieldModel;
            if (model == null) return Array.Empty<int>();

            NodeModel fromNode = null;
            foreach (var node in model.NodeModels)
            {
                if (node.FindCore(selectedIds[0]))
                {
                    fromNode = node;
                    break;
                }
            }
            if (fromNode == null)
            {
                Debug.LogWarning($"[CardPlayer] 烟雾目标解析：核心 #{selectedIds[0]} 未找到所在节点");
                return Array.Empty<int>();
            }

            var candidates = new List<int>();
            foreach (var id in BoardGeometry.GetArea(fromNode.NodeId, payload.AreaShape))
            {
                if (id == fromNode.NodeId) continue;
                var neighbor = model.GetNode(id);
                if (neighbor != null && !neighbor.IsDestroyed)
                    candidates.Add(id);
            }
            if (candidates.Count == 0)
            {
                Debug.LogWarning("[CardPlayer] 烟雾目标解析：无可移动的相邻节点");
                return Array.Empty<int>();
            }

            int toNodeId = candidates[RandomManager.Instance.GetNextInt(RngSystem.CoreMove, 0, candidates.Count)];
            Debug.Log($"[CardPlayer] 烟雾：核心 #{selectedIds[0]} 节点 {fromNode.NodeId} → {toNodeId}");
            return new[] { fromNode.NodeId, toNodeId };
        }
        #endregion

        /// <summary>步骤链（MVP 单 entry）：代价步骤 + 目标步骤（entry TargetSpec 驱动；扩展器仅节点域注入）。</summary>
        private IReadOnlyList<IActionStep<TargetResult>> BuildSteps(CardModel card, Transform arrowOrigin)
        {
            var steps = new List<IActionStep<TargetResult>>();
            bool hasCost = card.Cost.DiscardCount > 0;
            if (hasCost)
                steps.Add(new SelectCostStep(card.Cost, card.CardId));

            var effects = card.Data.Effects;
            if (effects.Count == 0) return steps;

            var entry = effects[0];
            var spec = entry.TargetSpec;
            if (spec.SelectionMode != SelectionMode.Targeted) return steps;

            ITargetExpander expander = null;
            if (spec.TargetType == TargetType.AnyNode && entry.Payload is NodeAreaPayload area)
                expander = new AreaExpander(area.AreaShape);

            steps.Add(new SelectTargetStep(
                new CardTargetSource(card.OwnerPlayerId, spec, expander), arrowOrigin, hasCost));
            return steps;
        }

        private void HandleStepResult(IActionStep<TargetResult> step, TargetResult result, ActionContext ctx)
        {
            switch (step)
            {
                case SelectCostStep:
                    ctx.Payment.Reserve(result.TargetIds);
                    if (!ctx.Payment.Validate())
                        throw new OperationCanceledException("支付组合校验失败");
                    break;
                case SelectTargetStep:
                    ctx.StepResults.Add(result);
                    break;
            }
        }

        private static CardModel FindCard(int cardId)
        {
            foreach (var card in CardManager.Instance.HandModels)
                if (card.CardId == cardId)
                    return card;
            return null;
        }

        private bool TryGetView(int cardId, out CardViewController view)
        {
            if (_handView != null && _handView.TryGetCardView(cardId, out view))
                return true;
            view = null;
            return false;
        }
        #endregion
    }
}
