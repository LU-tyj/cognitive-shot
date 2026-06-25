using System.Collections.Generic;

namespace Gameplay.Target
{
    public class TargetEqualityComparer : IEqualityComparer<ITarget>
    {
        public bool Equals(ITarget x, ITarget y)
            => x?.EntityId == y?.EntityId;
        public int GetHashCode(ITarget obj)
            => obj.EntityId.GetHashCode();
    }
}
