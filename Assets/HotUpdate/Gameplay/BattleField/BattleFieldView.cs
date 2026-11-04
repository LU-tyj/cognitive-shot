using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Gameplay.Data.Node;
using Gameplay.Target;

namespace Gameplay.Data
{
    public class BattleFieldView : MonoBehaviour
    {
        [SerializeField] private BattleFieldConfig _config;
        [SerializeField] private GameObject _nodePrefab;
        [SerializeField] private GameObject _badgePrefab;
        [SerializeField] private GameObject _scanOverlayPrefab;
        [SerializeField] private RectTransform _gridContainer;
        [SerializeField] private Image _frameGlowImage;

        public BattleFieldModel Model { get; private set; }
        public NodeView[] NodeViews { get; private set; }

        private int _localPlayerId;

        private TargetingSessionContext _context;
        private readonly List<int> _previewIds = new();
        private int _cachedExpandAnchor = int.MinValue;
        private int[] _cachedExpandIds;

        private readonly Dictionary<int, GameObject> _scanGroupToBadge = new();
        private readonly Queue<GameObject> _badgePool = new();

        private readonly Dictionary<int, List<ScanAreaOverlay>> _scanGroupToOverlay = new();
        private readonly Queue<ScanAreaOverlay> _overlayPool = new();

        private int _currentOutlinedGroupId = -1;

        #region Public API
        /// <summary>由 BattleFieldController 在 Awake 时调用。View 只创建视觉网格，不创建 Model、不订阅 EventBus。</summary>
        public void Initialize(BattleFieldModel model, int localPlayerId, BattleFieldConfig config)
        {
            Model = model;
            _localPlayerId = localPlayerId;
            _config = config;

            FitGridLayout();

            BoardGeometry.GridRows = _config.GridRows;
            BoardGeometry.GridCols = _config.GridCols;

            int cellCount = _config.GridRows * _config.GridCols;
            NodeViews = new NodeView[cellCount];

            for (int row = 0; row < _config.GridRows; row++)
            {
                for (int col = 0; col < _config.GridCols; col++)
                {
                    int nodeId = BoardGeometry.RowColToId(row, col);
                    var go = Instantiate(_nodePrefab, _gridContainer);
                    var view = go.GetComponent<NodeView>();

                    float x = _config.GridOrigin.x + col * (_config.CellSize + _config.CellSpacing);
                    float y = _config.GridOrigin.y - row * (_config.CellSize + _config.CellSpacing);
                    (go.transform as RectTransform).anchoredPosition = new Vector2(x, y);

                    view.SetSize(_config.CellSize);
                    view.Model = Model.GetNode(nodeId);
                    view.SetViewingPlayerId(_localPlayerId);

                    NodeViews[nodeId] = view;
                }
            }
        }

        public void SetNodeOverlay(int nodeId, OverlayType type)
        {
            NodeViews[nodeId].SetOverlayImage(
                GetOverlaySpriteByType(type),
                GetOverlayColorByType(type));
        }

        public void ClearNodeOverlay(int nodeId)
        {
            NodeViews[nodeId].SetOverlayImage(null, Color.clear);
        }

        public void RefreshNodeOverlay(int nodeId)
        {
            var effective = Model.GetEffectiveOverlay(nodeId);
            if (effective.HasValue)
                SetNodeOverlay(nodeId, effective.Value.type);
            else
                ClearNodeOverlay(nodeId);
        }

        /// <summary>敌人意图着色：节点基色临时变色（null 恢复）。由 EnemyIntentDisplay 驱动。</summary>
        public void SetIntentTint(int nodeId, Color? tint)
        {
            if (nodeId < 0 || nodeId >= NodeViews.Length) return;
            NodeViews[nodeId].SetIntentTint(tint);
        }

        /// <summary>添加扫描叠层视觉。数据层已由 Model.AddScanArea 完成，此处只做视觉。</summary>
        public void AddScanOverlayVisual(int scanGroupId, OverlayType type, int coreCount, NodeModel[] nodes)
        {
            Sprite sprite = GetOverlaySpriteByType(type);
            Color color = GetOverlayColorByType(type);
            float cellSize = _config.CellSize;

            var overlays = new List<ScanAreaOverlay>();
            foreach (var n in nodes)
            {
                var overlay = GetOverlayFromPool();
                overlay.Setup(sprite, color,
                    GridToCanvasPos(n.Row, n.Col),
                    new Vector2(cellSize, cellSize));
                overlays.Add(overlay);
                RefreshNodeOverlay(n.NodeId);
            }
            _scanGroupToOverlay[scanGroupId] = overlays;

            var (centroidRow, centroidCol) = Model.GetCentroid(nodes);
            var badgeGo = GetBadgeFromPool();
            var badge = badgeGo.GetComponent<Badge>();
            badge.Initialize(scanGroupId, type, coreCount);
            badge.OnHovered += OnBadgeHovered;
            badge.OnExited += OnBadgeExited;

            (badgeGo.transform as RectTransform).anchoredPosition = GridToCanvasPos(centroidRow, centroidCol);

            _scanGroupToBadge[scanGroupId] = badgeGo;

            badgeGo.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);
        }

        /// <summary>清除叠层视觉：Badge/Overlay 淡出回收 + 受影响节点刷新。仅视觉操作，不接触 Model 写方法。</summary>
        public void ClearOverlayVisuals(OverlayType type, int[] clearedGroupIds, int[] affectedNodeIds)
        {
            ClearBadgeHighlight();

            foreach (var gid in clearedGroupIds)
            {
                if (_scanGroupToBadge.TryGetValue(gid, out var badgeGo))
                {
                    var badge = badgeGo.GetComponent<Badge>();
                    if (badge != null)
                    {
                        badge.OnHovered -= OnBadgeHovered;
                        badge.OnExited -= OnBadgeExited;
                    }

                    var img = badgeGo.GetComponent<Image>();
                    if (img != null)
                    {
                        float startAlpha = img.color.a;
                        img.DOFade(0f, 0.5f)
                            .OnComplete(() =>
                            {
                                img.color = new Color(img.color.r, img.color.g, img.color.b, startAlpha);
                                ReturnBadgeToPool(badgeGo);
                            });
                    }
                    else
                    {
                        ReturnBadgeToPool(badgeGo);
                    }
                    _scanGroupToBadge.Remove(gid);
                }

                if (_scanGroupToOverlay.TryGetValue(gid, out var overlays))
                {
                    foreach (var o in overlays)
                        o.CanvasGroup.DOFade(0f, 0.5f)
                            .OnComplete(() => ReturnOverlayToPool(o));
                    _scanGroupToOverlay.Remove(gid);
                }
            }

            foreach (var nid in affectedNodeIds)
            {
                RefreshNodeOverlay(nid);
                NodeViews[nid].RefreshVisuals();
            }
        }

        /// <summary>刷新徽章数字（核心变动重算后由 Controller 转发）。仅视觉操作，计数以 Model 的 ScanAreaData.CoreCount 为准。</summary>
        public void RefreshBadgeCounts(int[] groupIds)
        {
            foreach (var gid in groupIds)
            {
                var area = Model.GetScanArea(gid);
                if (area == null) continue;

                if (_scanGroupToBadge.TryGetValue(gid, out var badgeGo))
                    badgeGo.GetComponent<Badge>().UpdateCount(area.CoreCount);
            }
        }
        #endregion

        #region 选择会话模式
        public void EnterTargetMode(TargetingSessionContext context)
        {
            _context = context;
            _cachedExpandAnchor = int.MinValue;

            foreach (var nodeView in NodeViews)
                nodeView.SetTargetingContext(context);

            OnValidSetChanged(context);

            if (_frameGlowImage != null)
                _frameGlowImage.gameObject.SetActive(true);
        }

        /// <summary>合法集变化后刷新交互态与选中着色（TargetSelector.Revalidate → 适配器转发）。
        /// SetInteractState 内部重绘，选中节点据此立即切换为选中色。</summary>
        public void OnValidSetChanged(TargetingSessionContext context)
        {
            if (context == null) return;
            bool highlightValid = context.Source.TargetType == TargetType.AnyNode;

            foreach (var nodeView in NodeViews)
            {
                var state = highlightValid && context.ValidIds.Contains(nodeView.Model.NodeId)
                    ? InteractState.Highlighted
                    : InteractState.Dimmed;
                nodeView.SetInteractState(state);
            }
        }

        public void ExitTargetMode()
        {
            foreach (var nodeView in NodeViews)
            {
                nodeView.SetInteractState(InteractState.Normal);
                nodeView.SetTargetingContext(null);
            }

            _previewIds.Clear();

            _context = null;

            if (_frameGlowImage != null)
                _frameGlowImage.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_context == null) return;
            if (_context.Source.TargetType != TargetType.AnyNode) return;

            int nodeId = -1;
            var mouse = Mouse.current;
            if (mouse != null && ScreenPointGridMapper.TryMapToCell(
                    mouse.position.ReadValue(), _gridContainer, _config.GridOrigin,
                    _config.CellSize, _config.CellSpacing, out int mapped) &&
                _context.ValidIds.Contains(mapped))
                nodeId = mapped;

            _context.FocusedId = nodeId;

            UpdateAreaPreview(nodeId);
        }

        private void UpdateAreaPreview(int anchorId)
        {
            int[] newIds = GetExpandedIds(anchorId);

            foreach (var id in _previewIds)
                if (newIds == null || System.Array.IndexOf(newIds, id) < 0)
                    NodeViews[id].SetFocused(false);
            if (newIds != null)
                foreach (var id in newIds)
                    if (!_previewIds.Contains(id))
                        NodeViews[id].SetFocused(true);

            _previewIds.Clear();
            if (newIds != null)
                _previewIds.AddRange(newIds);
        }

        // 扩展集只依赖锚点与本次会话的 Expander：锚点未变时复用缓存，避免每帧 GetArea 的数组分配
        private int[] GetExpandedIds(int anchorId)
        {
            if (anchorId < 0) return null;
            if (anchorId == _cachedExpandAnchor) return _cachedExpandIds;

            _cachedExpandAnchor = anchorId;
            var expander = _context.Source.Expander;
            if (expander == null)
            {
                _cachedExpandIds = new[] { anchorId };
                return _cachedExpandIds;
            }

            var raw = expander.Expand(anchorId);
            _cachedExpandIds = raw as int[] ?? raw.ToArray();
            return _cachedExpandIds;
        }
        #endregion

        #region 辅助方法
        /// <summary>按容器尺寸自适应格子大小并居中网格，使任意 N×N 都完整落在战场框内。</summary>
        private void FitGridLayout()
        {
            if (_gridContainer == null) return;

            var rect = _gridContainer.rect;
            if (rect.width > 0f && rect.height > 0f)
            {
                const float padding = 40f;
                float maxCellByWidth = (rect.width - padding * 2f - (_config.GridCols - 1) * _config.CellSpacing) / _config.GridCols;
                float maxCellByHeight = (rect.height - padding * 2f - (_config.GridRows - 1) * _config.CellSpacing) / _config.GridRows;
                _config.CellSize = Mathf.Max(24f, Mathf.Min(_config.CellSize, Mathf.Min(maxCellByWidth, maxCellByHeight)));
            }

            float totalWidth = _config.GridCols * _config.CellSize + (_config.GridCols - 1) * _config.CellSpacing;
            float totalHeight = _config.GridRows * _config.CellSize + (_config.GridRows - 1) * _config.CellSpacing;
            _config.GridOrigin = new Vector2(-totalWidth / 2f + _config.CellSize / 2f, totalHeight / 2f - _config.CellSize / 2f);
        }

        private Sprite GetOverlaySpriteByType(OverlayType type) => type switch
        {
            OverlayType.Ephemeral => _config.PencilStrokeSprite,
            OverlayType.Persistent => _config.SolidOverlaySprite,
            _ => null
        };

        private Color GetOverlayColorByType(OverlayType type) => type switch
        {
            OverlayType.Ephemeral => _config.EphemeralOverlayColor,
            OverlayType.Persistent => _config.PersistentOverlayColor,
            _ => Color.clear
        };

        private Vector2 GridToCanvasPos(float row, float col)
        {
            return _config.GridOrigin + new Vector2(col * (_config.CellSize + _config.CellSpacing), -row * (_config.CellSize + _config.CellSpacing));
        }
        #endregion

        #region Overlay 对象池
        private ScanAreaOverlay GetOverlayFromPool()
        {
            if (_overlayPool.Count > 0)
            {
                var overlay = _overlayPool.Dequeue();
                overlay.gameObject.SetActive(true);
                overlay.CanvasGroup.alpha = 1f;
                return overlay;
            }
            var go = Instantiate(_scanOverlayPrefab, _gridContainer);
            return go.GetComponent<ScanAreaOverlay>();
        }

        private void ReturnOverlayToPool(ScanAreaOverlay overlay)
        {
            overlay.gameObject.SetActive(false);
            _overlayPool.Enqueue(overlay);
        }
        #endregion

        #region Badge 相关方法
        private GameObject GetBadgeFromPool()
        {
            if (_badgePool.Count > 0)
            {
                var go = _badgePool.Dequeue();
                go.SetActive(true);
                return go;
            }
            return Instantiate(_badgePrefab, _gridContainer);
        }

        private void ReturnBadgeToPool(GameObject go)
        {
            go.SetActive(false);
            _badgePool.Enqueue(go);
        }
        
        private void OnBadgeHovered(int scanGroupId)
        {
            if (scanGroupId == _currentOutlinedGroupId) return;
            ClearBadgeHighlight();

            _currentOutlinedGroupId = scanGroupId;

            var groupNodes = Model.GetNodesByScanGroup(scanGroupId);
            if (groupNodes.Length == 0) return;

            if (_scanGroupToOverlay.TryGetValue(scanGroupId, out var overlays))
                foreach (var o in overlays)
                    o.CanvasGroup.alpha = 0.85f;

            foreach (var node in groupNodes)
                NodeViews[node.NodeId].ShowGroupOutline(true);
        }

        private void OnBadgeExited() => ClearBadgeHighlight();

        private void ClearBadgeHighlight()
        {
            if (_currentOutlinedGroupId >= 0 && _scanGroupToOverlay.TryGetValue(_currentOutlinedGroupId, out var overlays))
                foreach (var o in overlays)
                    o.CanvasGroup.alpha = 1f;

            var groupNodes = _currentOutlinedGroupId >= 0
                ? Model.GetNodesByScanGroup(_currentOutlinedGroupId)
                : null;

            if (groupNodes != null)
                foreach (var node in groupNodes)
                    NodeViews[node.NodeId].ShowGroupOutline(false);

            _currentOutlinedGroupId = -1;
        }
        #endregion
    }
}
