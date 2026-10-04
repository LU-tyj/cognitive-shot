using System;
using Cysharp.Threading.Tasks;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Cost;
using Gameplay.Card.Zones;
using Gameplay.Target;
using Managers;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Card.Runtime
{
    /// <summary>出牌流程编排：驱动步骤链、提交边界（Payment.Commit → 动画 → PlayCard → 效果入队）。
    /// 不实现代价规则、不判断目标合法性；步骤链与效果装配见 CardPlayAssembler。</summary>
    public class CardPlayer : SceneSingleton<CardPlayer>
    {
        [SerializeField] private HandView _handView;

        private readonly CardPlayAssembler _assembler = new();

        #region Unity Lifecycle
        private void Start()
        {
            if (_handView == null)
                _handView = FindFirstObjectByType<HandView>();
        }
        #endregion

        # region Public API - 出牌流程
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

            Debug.Log($"[CardPlayer] 开始出牌流程：{card.CardName}（代价 {card.Cost.DiscardCount}，效果 {card.Effects.Count} 条）");
            PlayCardAsync(card, view).Forget();
        }
        #endregion

        private async UniTaskVoid PlayCardAsync(CardModel card, CardViewController view)
        {
            var ctx = new ActionContext
            {
                PlayedCard = card,
                Player = this,
                Payment = new PaymentSession(card.Cost),
            };

            var steps = _assembler.BuildSteps(card, view.transform);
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
                // 效果入队之前发布：buff 反应经 InsertFrontBatch 插到队首，先于本卡效果执行
                EventBus<CardPlayedEvent>.Publish(new CardPlayedEvent { CardId = card.CardId });
                foreach (var ga in _assembler.AssembleEffects(card, ctx))
                {
                    BattleManager.Instance.ActionQueue.Enqueue(ga);
                    Debug.Log($"[CardPlayer] {card.CardName} 效果入队：{ga.GetType().Name}");
                }
            });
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
    }
}
