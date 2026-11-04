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
        {
            // A four-node 2x2 card keeps its footprint at the bottom/right edge.
            // Shift the anchor inward instead of silently turning it into a 1/2-node scan.
            if (_shape == AreaShape.Grid2x2 && BoardGeometry.GridRows >= 2 && BoardGeometry.GridCols >= 2)
            {
                var (row, col) = BoardGeometry.IdToRowCol(anchorId);
                anchorId = BoardGeometry.RowColToId(System.Math.Min(row, BoardGeometry.GridRows - 2),
                    System.Math.Min(col, BoardGeometry.GridCols - 2));
            }
            return BoardGeometry.GetArea(anchorId, _shape);
        }
    }
}
