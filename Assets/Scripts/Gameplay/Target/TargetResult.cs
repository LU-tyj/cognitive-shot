using System.Collections.Generic;

namespace Gameplay.Target
{
    public record TargetResult(ITargetSource Source, IReadOnlyList<ITarget> Targets);
}
