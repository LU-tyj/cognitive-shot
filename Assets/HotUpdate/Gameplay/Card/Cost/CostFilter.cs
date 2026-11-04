using System.Collections.Generic;
using Gameplay.Card.ActionSteps;
using Gameplay.Target;
namespace Gameplay.Card.Cost
{
    public sealed class CostFilter : ITargetFilter
    {
        private readonly ActionContext _context;
        private readonly CostSystem _costs;
        public CostFilter(ActionContext context, CostSystem costs) { _context = context; _costs = costs; }
        public bool IsValid(int candidateEntityId, IReadOnlyCollection<int> selectedIds) =>
            _costs.CanCompletePayment(_context, selectedIds, candidateEntityId);
        public ITargetFilter Clone() => new CostFilter(_context, _costs);
    }
}
