using System;
using System.Collections.Generic;

namespace Gameplay.Target
{
    public record TargetResult(ITargetSource Source, IReadOnlyList<ITarget> Targets)
    {
        public IReadOnlyList<int> TargetIds
        {
            get
            {
                if (Targets == null) return Array.Empty<int>();
                var ids = new int[Targets.Count];
                for (int i = 0; i < Targets.Count; i++)
                    ids[i] = Targets[i].EntityId;
                return ids;
            }
        }
    }
}
