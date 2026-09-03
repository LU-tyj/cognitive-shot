using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Cost;
using Gameplay.Card.Zones;
using Gameplay.Target;
using Managers;
using UnityEngine;

namespace Gameplay.Card.Runtime
{
    /// <summary>出牌流程编排：组装 ActionStep 链、消费步骤结果、提交边界（Payment.Commit → 动画 → PlayCard）。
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

            if (card.SelectionMode == SelectionMode.Random && card.Cost.DiscardCount == 0)
            {
                ResolveRandom(card);
                CommitPlay(card, view);
                Debug.Log("[CardPlayer] 无需代价和目标选择，直接打出");
                return;
            }

            Debug.Log($"[CardPlayer] 开始出牌流程：{card.CardName}（代价 {card.Cost.DiscardCount}，目标 {card.RequiresTarget}）");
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

                CommitPlay(card, view);
            }
            catch (OperationCanceledException)
            {
                ctx.Payment.Cancel();
                view.NotifyCancelled();
            }
        }

        private void CommitPlay(CardModel card, CardViewController view)
        {
            // 动画须在 PlayCard 之前：PlayCard 触发 CardZoneChangedEvent → HandView 回收视图
            view.PlayUseAnimation(() =>
            {
                CardManager.Instance.PlayCard(card.CardId);
                Debug.Log($"[CardPlayer] {card.CardName} 打出完成（效果引擎未落地，Debug 结算）");
            });
        }

        private void ResolveRandom(CardModel card)
        {
            var valid = TargetResolver.Resolve(card.AsTargetSource(), Array.Empty<int>());
            var ids = new List<int>(valid);
            if (ids.Count == 0)
            {
                Debug.LogWarning($"[CardPlayer] {card.CardName} 无合法随机目标");
                return;
            }

            int index = RandomManager.Instance.GetNextInt(RngSystem.CardTarget, 0, ids.Count);
            Debug.Log($"[CardPlayer] {card.CardName} 随机命中目标 #{ids[index]}");
        }

        private IReadOnlyList<IActionStep<TargetResult>> BuildSteps(CardModel card, Transform arrowOrigin)
        {
            var steps = new List<IActionStep<TargetResult>>();
            bool hasCost = card.Cost.DiscardCount > 0;
            if (hasCost)
                steps.Add(new SelectCostStep(card.Cost, card.CardId));
            if (card.RequiresTarget)
                steps.Add(new SelectTargetStep(card.AsTargetSource(), arrowOrigin, hasCost));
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
