using System.Collections.Generic;
using Gameplay.Card.ActionSteps;

namespace Gameplay.Card.Cost
{
    /// <summary>Selection only; CostSystem validates and CardPlayer coordinates submission.</summary>
    public sealed class PaymentSession
    {
        private readonly ActionContext _context;
        private readonly List<int> _reservedIds = new();
        public ResolvedCost Cost => _context.ResolvedCost;
        public IReadOnlyList<int> ReservedIds => _reservedIds.AsReadOnly();
        internal PaymentSession(ActionContext context) { _context = context; }
        public void Reserve(IReadOnlyList<int> cardIds)
        { _reservedIds.Clear(); if (cardIds != null) _reservedIds.AddRange(cardIds); }
        public void Cancel() => _reservedIds.Clear();
    }
}
