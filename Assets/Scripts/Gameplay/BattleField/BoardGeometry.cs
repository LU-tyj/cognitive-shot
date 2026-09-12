using System;
using System.Collections.Generic;
using Gameplay.Data.Node;
using Gameplay.Target;

namespace Gameplay.Data
{
    public static class BoardGeometry
    {
        public static int GridRows { get; set; } = 5;
        public static int GridCols { get; set; } = 5;
        public static int CellCount => GridRows * GridCols;

        public static int RowColToId(int row, int col) => row * GridCols + col;
        public static (int row, int col) IdToRowCol(int nodeId) => (nodeId / GridCols, nodeId % GridCols);

        /// <summary>区域展开：None → 锚点自身；Cross → 锚点 + 正交邻点（越界裁剪）；
        /// Grid2x2 → anchor 为左上角，右/下越界收缩。</summary>
        public static int[] GetArea(int anchorId, AreaShape shape)
        {
            var (row, col) = IdToRowCol(anchorId);

            if (shape == AreaShape.None)
                return new[] { anchorId };

            if (shape == AreaShape.Cross)
            {
                var cross = new List<int> { anchorId };
                if (row > 0) cross.Add(RowColToId(row - 1, col));
                if (row < GridRows - 1) cross.Add(RowColToId(row + 1, col));
                if (col > 0) cross.Add(RowColToId(row, col - 1));
                if (col < GridCols - 1) cross.Add(RowColToId(row, col + 1));
                return cross.ToArray();
            }

            int rows = Math.Min(2, GridRows - row);
            int cols = Math.Min(2, GridCols - col);
            var result = new int[rows * cols];
            int i = 0;
            for (int r = row; r < row + rows; r++)
                for (int c = col; c < col + cols; c++)
                    result[i++] = RowColToId(r, c);
            return result;
        }

        public static NodeModel[] GetNeighborhood(NodeModel[] grid, int row, int col, int radius = 1)
        {
            var result = new List<NodeModel>();
            for (int r = row - radius; r <= row + radius; r++)
                for (int c = col - radius; c <= col + radius; c++)
                    if (r >= 0 && r < GridRows && c >= 0 && c < GridCols)
                    {
                        var node = grid[RowColToId(r, c)];
                        if (!node.IsDestroyed)
                            result.Add(node);
                    }
            return result.ToArray();
        }

        public static NodeModel[] GetCross(NodeModel[] grid, int row, int col)
        {
            var result = new List<NodeModel>();
            for (int r = 0; r < GridRows; r++)
                result.Add(grid[RowColToId(r, col)]);
            for (int c = 0; c < GridCols; c++)
                if (c != col)
                    result.Add(grid[RowColToId(row, c)]);
            return result.ToArray();
        }

        public static NodeModel[] GetSector(NodeModel[] grid, int rStart, int cStart, int rEnd, int cEnd)
        {
            var result = new List<NodeModel>();
            for (int r = rStart; r <= rEnd; r++)
                for (int c = cStart; c <= cEnd; c++)
                    if (r >= 0 && r < GridRows && c >= 0 && c < GridCols)
                        result.Add(grid[RowColToId(r, c)]);
            return result.ToArray();
        }

        public static NodeModel[] GetRow(NodeModel[] grid, int row)
        {
            var result = new NodeModel[GridCols];
            for (int c = 0; c < GridCols; c++)
                result[c] = grid[RowColToId(row, c)];
            return result;
        }

        public static NodeModel[] GetColumn(NodeModel[] grid, int col)
        {
            var result = new NodeModel[GridRows];
            for (int r = 0; r < GridRows; r++)
                result[r] = grid[RowColToId(r, col)];
            return result;
        }

        public static NodeModel[] GetPath(NodeModel[] grid, int r1, int c1, int r2, int c2)
        {
            var result = new List<NodeModel>();
            int dr = Math.Sign(r2 - r1);
            int dc = Math.Sign(c2 - c1);
            int steps = Math.Max(Math.Abs(r2 - r1), Math.Abs(c2 - c1));
            for (int i = 0; i <= steps; i++)
            {
                int r = r1 + dr * i;
                int c = c1 + dc * i;
                if (r >= 0 && r < GridRows && c >= 0 && c < GridCols)
                    result.Add(grid[RowColToId(r, c)]);
            }
            return result.ToArray();
        }
    }
}
