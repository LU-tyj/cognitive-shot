using UnityEngine;

namespace Gameplay.BattleField
{
    [CreateAssetMenu(menuName = "Cognitive Shot/BattleField Config", fileName = "BattleFieldConfig")]
    public class BattleFieldConfig : ScriptableObject
    {
        [Header("Grid")]
        [Tooltip("棋盘行数")]
        public int GridRows = 5;

        [Tooltip("棋盘列数")]
        public int GridCols = 5;

        [Header("Layout")]
        [Tooltip("每个格子的边长（Canvas 像素）")]
        public float CellSize = 120f;

        [Tooltip("格子之间的间距（Canvas 像素）")]
        public float CellSpacing = 0f;

        [Tooltip("原点 (0,0) 格子的 anchoredPosition（Canvas 像素）")]
        public Vector2 GridOrigin = new Vector2(-240f, 180f);

        [Header("Overlay Sprites")]
        public Sprite PencilStrokeSprite;
        public Sprite SolidOverlaySprite;
        public Sprite DestroyedSprite;

        [Header("Overlay Colors")]
        public Color EphemeralOverlayColor = new Color(1f, 1f, 0.6f, 0.4f);
        public Color PersistentOverlayColor = new Color(0.4f, 1f, 0.4f, 0.3f);
        public Color DestroyedOverlayColor = new Color(1f, 0.2f, 0.2f, 0.6f);
    }
}
