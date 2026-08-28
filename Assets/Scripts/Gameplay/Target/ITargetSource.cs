using System.Collections.Generic;

namespace Gameplay.Target
{
    public interface ITargetSource
    {
        int SourcePlayerId { get; }
        TargetType TargetType { get; }
        int RequiredCount { get; }
        AreaShape AreaShape { get; }
        IReadOnlyList<ITargetFilter> Filters { get; }
    }
}
