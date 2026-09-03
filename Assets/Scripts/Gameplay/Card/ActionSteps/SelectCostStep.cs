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
        private readonly CostData _cost;
        private readonly int _excludeEntityId;
        private TargetingSessionRequest _request;

        public SelectCostStep(CostData cost, int excludeEntityId)
        {
            _cost = cost;
            _excludeEntityId = excludeEntityId;
        }

        public void OnEnter(ActionContext ctx)
        {
            _request = new TargetingSessionRequest
            {
                Source = new HandCostTargetSource(ctx.PlayedCard.OwnerPlayerId, _excludeEntityId, _cost),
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
            public AreaShape AreaShape => AreaShape.None;
            public IReadOnlyList<ITargetFilter> Filters { get; }

            public HandCostTargetSource(int playerId, int excludeEntityId, CostData cost)
            {
                SourcePlayerId = playerId;
                RequiredCount = cost.DiscardCount;
                Filters = new ITargetFilter[] { new CostFilter(cost, excludeEntityId) };
            }
        }
    }
}
