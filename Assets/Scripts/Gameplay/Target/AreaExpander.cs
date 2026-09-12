using System.Collections.Generic;
using Gameplay.Data;

namespace Gameplay.Target
{
    /// <summary>AreaShape → BoardGeometry.GetArea 的运行时适配。</summary>
    public sealed class AreaExpander : ITargetExpander
    {
        private readonly AreaShape _shape;

        public AreaExpander(AreaShape shape)
        {
            _shape = shape;
        }

        public IReadOnlyList<int> Expand(int anchorId)
            => BoardGeometry.GetArea(anchorId, _shape);
    }
}
