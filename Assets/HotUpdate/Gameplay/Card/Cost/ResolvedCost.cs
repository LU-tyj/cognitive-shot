using System.Collections.Generic;
using Data.Card;

namespace Gameplay.Card.Cost
{
    /// <summary>Only ActionContext.InitializeCost constructs this one-play snapshot.</summary>
    public sealed class ResolvedCost
    {
        public int DiscardCount { get; }
        public int HpCost { get; }
        public IReadOnlyList<CardSuit> RequiredSuits { get; }
        public int RequiredMatchCount => System.Math.Min(DiscardCount, RequiredSuits.Count);
        public int AnyCount => System.Math.Max(0, DiscardCount - RequiredSuits.Count);
        public bool IsSuitChoice => DiscardCount > 0 && DiscardCount < RequiredSuits.Count;
        internal ResolvedCost(int discardCount, int hpCost, IReadOnlyList<CardSuit> suits)
        {
            DiscardCount = discardCount; HpCost = hpCost;
            RequiredSuits = new List<CardSuit>(suits).AsReadOnly();
        }
    }
}
