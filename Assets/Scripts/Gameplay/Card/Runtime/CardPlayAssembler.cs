using System;
using System.Collections.Generic;
using Data.Card;
using Data.Effect;
using Gameplay.Battle.ActionQueue;
using Gameplay.Card.ActionSteps;
using Gameplay.Data;
using Gameplay.Data.Node;
using Gameplay.Target;
using Managers;
using UnityEngine;

namespace Gameplay.Card.Runtime
{
    /// <summary>出牌流程装配：步骤链 + 目标解析 + GA 构建（纯 C#，不入队）。</summary>
    public sealed class CardPlayAssembler
    {
        public IReadOnlyList<IActionStep<TargetResult>> BuildSteps(CardModel card, Transform arrowOrigin)
        {
            var steps = new List<IActionStep<TargetResult>>();
            bool hasCost = card.Cost.DiscardCount > 0;
            if (hasCost)
                steps.Add(new SelectCostStep(card.Cost, card.CardId));

            var effects = card.Effects;
            if (effects.Count == 0) return steps;

            foreach (var effect in effects)
            {
                var step = ResolveEffectTargetStep(card, effect, arrowOrigin);
                if (step != null)
                    steps.Add(step);
            }
            return steps;
        }

        public IReadOnlyList<IGameAction> AssembleEffects(CardModel card, ActionContext ctx)
        {
            var result = new List<IGameAction>();
            var effects = card.Effects;
            int targetStepIndex = 0;
            for (int i = 0; i < effects.Count; i++)
            {
                var effect = effects[i];
                if (effect == null)
                {
                    Debug.LogWarning($"[CardPlayAssembler] {card.CardName} 第 {i} 条效果为空，跳过");
                    continue;
                }

                bool isTargeted = effect.TargetSpec.SelectionMode == SelectionMode.Targeted;
                var ids = ResolveEffectTargets(card, effect, ctx, isTargeted ? targetStepIndex : -1);
                if (isTargeted)
                    targetStepIndex++;
                IGameAction ga = effect.Build(ids);
                if (ga == null)
                {
                    Debug.LogWarning($"[CardPlayAssembler] {card.CardName} 效果装配失败（目标不足），跳过");
                    continue;
                }

                result.Add(ga);
            }
            return result;
        }

        private IReadOnlyList<int> ResolveEffectTargets(CardModel card, IEffect effect, ActionContext ctx, int targetStepIndex)
        {
            var spec = effect.TargetSpec;
            if (spec.TargetType == TargetType.None)
                return Array.Empty<int>();

            switch (spec.SelectionMode)
            {
                case SelectionMode.Targeted:
                {
                    if (targetStepIndex < 0 || targetStepIndex >= ctx.StepResults.Count)
                    {
                        Debug.LogWarning($"[CardPlayAssembler] {card.CardName} 缺少步骤结果，目标解析失败");
                        return Array.Empty<int>();
                    }
                    var selected = ctx.StepResults[targetStepIndex].TargetIds;
                    return effect is MoveCorePayload move
                        ? ResolveMoveCoreTargets(move, selected)
                        : selected;
                }
                case SelectionMode.Random:
                    return ResolveRandomTargets(card, spec);
                default:
                    Debug.LogWarning($"[CardPlayAssembler] {card.CardName} 的选择模式 {spec.SelectionMode} 未支持，目标解析为空");
                    return Array.Empty<int>();
            }
        }

        private SelectTargetStep ResolveEffectTargetStep(CardModel card, IEffect effect, Transform arrowOrigin)
        {
            var spec = effect.TargetSpec;
            if (spec.SelectionMode != SelectionMode.Targeted) return null;

            ITargetExpander expander = null;
            if (spec.TargetType == TargetType.AnyNode && effect is NodeAreaPayload area)
                expander = new AreaExpander(area.AreaShape);

            return new SelectTargetStep(
                new CardTargetSource(card.OwnerPlayerId, spec, expander), arrowOrigin, card.Cost.DiscardCount > 0);
        }

        private static IReadOnlyList<int> ResolveRandomTargets(CardModel card, TargetSpec spec)
        {
            if (spec.TargetCount <= 0) return Array.Empty<int>();

            var source = new CardTargetSource(card.OwnerPlayerId, spec, null);
            var pool = new List<int>(TargetResolver.Resolve(source, Array.Empty<int>()));
            if (pool.Count == 0)
            {
                Debug.LogWarning($"[CardPlayAssembler] {card.CardName} 无合法随机目标");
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

            Debug.Log($"[CardPlayAssembler] {card.CardName} 随机命中目标 [{string.Join(",", result)}]");
            return result;
        }

        private static IReadOnlyList<int> ResolveMoveCoreTargets(MoveCorePayload payload, IReadOnlyList<int> selectedIds)
        {
            if (selectedIds == null || selectedIds.Count == 0)
            {
                Debug.LogWarning("[CardPlayAssembler] 烟雾目标解析：未选定核心");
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
                Debug.LogWarning($"[CardPlayAssembler] 烟雾目标解析：核心 #{selectedIds[0]} 未找到所在节点");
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
                Debug.LogWarning("[CardPlayAssembler] 烟雾目标解析：无可移动的相邻节点");
                return Array.Empty<int>();
            }

            int toNodeId = candidates[RandomManager.Instance.GetNextInt(RngSystem.CoreMove, 0, candidates.Count)];
            Debug.Log($"[CardPlayAssembler] 烟雾：核心 #{selectedIds[0]} 节点 {fromNode.NodeId} → {toNodeId}");
            return new[] { fromNode.NodeId, toNodeId };
        }
    }
}
