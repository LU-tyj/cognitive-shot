using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gameplay.Card.Cost;
using Gameplay.Card.Zones;
using Gameplay.Target;
using UnityEngine;

namespace Gameplay.Card.ActionSteps
{
    /// <summary>代价选牌步骤：组装手牌会话请求并等待确认。
    /// 候选动态重判由 CostFilter + TargetSelector 重解析承担。</summary>
    public sealed class SelectCostStep : IActionStep<TargetResult>
    {
        private readonly CostSystem _costs;
        private TargetingSessionRequest _request;

        public SelectCostStep(CostSystem costs) { _costs = costs; }

        public void OnEnter(ActionContext ctx)
        {
            _request = new TargetingSessionRequest
            {
                Source = new HandCostTargetSource(ctx, _costs),
                Reason = TargetingReason.Cost,
                HasCost = true,
                ArrowOrigin = null,
            };
        }

        public async UniTask<TargetResult> ExecuteAsync()
        {
            return await TargetSelector.Instance.BeginTargetingAsync(_request);
        }

        public void OnExit() { }

        private sealed class HandCostTargetSource : ITargetSource
        {
            public int SourcePlayerId { get; }
            public TargetType TargetType => TargetType.CardInHand;
            public int RequiredCount { get; }
            public ITargetExpander Expander => null;
            public IReadOnlyList<ITargetFilter> Filters { get; }

            public HandCostTargetSource(ActionContext ctx, CostSystem costs)
            {
                SourcePlayerId = ctx.PlayedCard.OwnerPlayerId;
                RequiredCount = ctx.ResolvedCost.DiscardCount;
                Filters = new ITargetFilter[] { new CostFilter(ctx, costs) };
            }
        }
    }
}
