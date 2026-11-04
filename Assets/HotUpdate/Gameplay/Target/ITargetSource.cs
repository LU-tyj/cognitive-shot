using System.Collections.Generic;

namespace Gameplay.Target
{
    public interface ITargetSource
    {
        int SourcePlayerId { get; }
        TargetType TargetType { get; }
        int RequiredCount { get; }
        ITargetExpander Expander { get; }
        IReadOnlyList<ITargetFilter> Filters { get; }
    }
}
