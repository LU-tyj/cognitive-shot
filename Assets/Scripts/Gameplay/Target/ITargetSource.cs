using System.Collections.Generic;
using Gameplay.Card;

namespace Gameplay.Target
{
    public interface ITargetSource
    {
        int SourcePlayerId { get; }
        TargetType TargetType { get; }
        int RequiredCount { get; }
        IEnumerable<ITargetFilter> ExtraFilters { get; }
    }
}
