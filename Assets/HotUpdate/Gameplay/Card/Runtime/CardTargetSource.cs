using System.Collections.Generic;
using Data.Card;
using Gameplay.Target;

namespace Gameplay.Card.Runtime
{
    public sealed class CardTargetSource : ITargetSource
    {
        public int SourcePlayerId { get; }
        public TargetType TargetType { get; }
        public int RequiredCount { get; }
        public ITargetExpander Expander { get; }
        public IReadOnlyList<ITargetFilter> Filters { get; }

        public CardTargetSource(int sourcePlayerId, TargetSpec spec, ITargetExpander expander)
        {
            SourcePlayerId = sourcePlayerId;
            TargetType = spec.TargetType;
            RequiredCount = spec.TargetCount;
            Expander = expander;
            Filters = spec.Filters;
        }
    }
}
