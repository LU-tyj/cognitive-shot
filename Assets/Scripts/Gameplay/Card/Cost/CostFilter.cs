using System.Collections.Generic;
using Gameplay.Card.Zones;
using Gameplay.Target;
using Managers;

namespace Gameplay.Card.Cost
{
    /// <summary>代价会话候选过滤器：判定委托 CostSystem（cost-system-architecture.md §2.2）。</summary>
    public sealed class CostFilter : ITargetFilter
    {
        private readonly CostData _cost;
        private readonly int _excludeEntityId;

        public CostFilter(CostData cost, int excludeEntityId)
        {
            _cost = cost;
            _excludeEntityId = excludeEntityId;
        }

        public bool IsValid(int candidateEntityId, IReadOnlyCollection<int> selectedIds)
            => CostSystem.CanCompletePayment(_cost, selectedIds, candidateEntityId,
                                             CardManager.Instance.HandModels, _excludeEntityId);

        public ITargetFilter Clone()
        {
            return new CostFilter(_cost, _excludeEntityId);
        }
    }
}
