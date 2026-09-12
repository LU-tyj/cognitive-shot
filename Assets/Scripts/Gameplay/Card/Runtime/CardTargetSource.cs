using System;
using System.Collections.Generic;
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

        public CardTargetSource(CardModel card, ITargetExpander expander = null,
                                IReadOnlyList<ITargetFilter> filters = null)
        {
            SourcePlayerId = card.OwnerPlayerId;
            TargetType = card.TargetType;
            RequiredCount = card.TargetCount;
            Expander = expander;
            Filters = filters ?? Array.Empty<ITargetFilter>();
        }
    }
}
