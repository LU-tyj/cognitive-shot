using UnityEngine;

namespace Gameplay.BattleField
{
    /// <summary>屏幕点 → 网格坐标 O(1) 反算（战场悬停轮询用）。</summary>
    public static class ScreenPointGridMapper
    {
        public static bool TryMapToCell(Vector2 screenPoint, RectTransform gridContainer,
                                        Vector2 gridOrigin, float cellSize, float cellSpacing,
                                        out int nodeId)
        {
            nodeId = -1;
            var canvas = gridContainer.GetComponentInParent<Canvas>();
            if (canvas == null) return false;

            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(gridContainer, screenPoint, cam, out var local))
                return false;

            // 原点为 (0,0) 格中心：加半格再向下取整，抵消中心坐标系下的负半区
            float pitch = cellSize + cellSpacing;
            int col = Mathf.FloorToInt((local.x - gridOrigin.x + cellSize * 0.5f) / pitch);
            int row = Mathf.FloorToInt((-(local.y - gridOrigin.y) + cellSize * 0.5f) / pitch);

            if (row < 0 || row >= BoardGeometry.GridRows || col < 0 || col >= BoardGeometry.GridCols)
                return false;
            nodeId = BoardGeometry.RowColToId(row, col);
            return true;
        }
    }
}
