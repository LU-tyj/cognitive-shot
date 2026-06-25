using System.Collections.Generic;
using System.Linq;
using Gameplay.Card;

namespace Gameplay.Target
{
    public static class TargetingFilter
    {
        public static HashSet<ITarget> GetValidTargets(ITargetSource source, IEnumerable<ITarget> allTargets)
        {
            var result = new HashSet<ITarget>(new TargetEqualityComparer());

            if (source.TargetType == TargetType.None)
                return result;

            foreach (var target in allTargets)
            {
                if (target.IsImmune)
                    continue;

                bool ownsTarget = target.OwnerPlayerId == source.SourcePlayerId;

                bool typeMatch = source.TargetType switch
                {
                    TargetType.EnemyNode   => !ownsTarget,
                    TargetType.FriendlyNode => ownsTarget,
                    TargetType.AnyNode      => true,
                    TargetType.EnemyCore    => !ownsTarget,
                    TargetType.SelfCore     => ownsTarget,
                    TargetType.AnyCore      => true,
                    _ => false,
                };

                if (!typeMatch)
                    continue;

                result.Add(target);
            }

            // TODO: 应用 source.ExtraFilters 进一步过滤

            return result;
        }
    }
}
