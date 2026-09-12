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
        private int _focusedNodeId = -1;
        private readonly List<int> _previewIds = new();

        private readonly Dictionary<int, GameObject> _scanGroupToBadge = new();
        private readonly Queue<GameObject> _badgePool = new();

        private readonly Dictionary<int, List<ScanAreaOverlay>> _scanGroupToOverlay = new();
        private readonly Queue<ScanAreaOverlay> _overlayPool = new();

        private int _currentOutlinedGroupId = -1;

        #region Public API
        /// <summary>由 BattleFieldController 在 Awake 时调用。View 只创建视觉网格，不创建 Model、不订阅 EventBus。</summary>
        public void Initialize(BattleFieldModel model, int localPlayerId)
        {
            Model = model;
            _localPlayerId = localPlayerId;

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
        #endregion

        #region 选择会话模式
        /// <summary>由 BattleFieldTargetingAdapter 在 SessionStarted 时调用。整体高亮（外框光效）+ 按 ValidIds 分发交互态。</summary>
        public void EnterTargetMode(TargetingSessionContext context)
        {
            _context = context;

            foreach (var nodeView in NodeViews)
            {
                nodeView.SetTargetingContext(context);
                nodeView.SetInteractState(InteractState.Dimmed);
            }

            if (context.Source.TargetType == TargetType.AnyNode)
                foreach (var id in context.ValidIds)
                    NodeViews[id].SetInteractState(InteractState.Highlighted);

            if (_frameGlowImage != null)
                _frameGlowImage.gameObject.SetActive(true);
        }

        public void ExitTargetMode()
        {
            foreach (var nodeView in NodeViews)
            {
                nodeView.SetInteractState(InteractState.Normal);
                nodeView.SetTargetingContext(null);
            }

            if (_focusedNodeId >= 0)
            {
                NodeViews[_focusedNodeId].SetFocused(false);
                _focusedNodeId = -1;
            }
            foreach (var id in _previewIds)
                NodeViews[id].ShowGroupOutline(false);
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

            if (nodeId != _focusedNodeId)
            {
                if (_focusedNodeId >= 0) NodeViews[_focusedNodeId].SetFocused(false);
                _focusedNodeId = nodeId;
                if (nodeId >= 0) NodeViews[nodeId].SetFocused(true);
            }
            _context.FocusedId = nodeId;

            UpdateAreaPreview(nodeId);
        }

        private void UpdateAreaPreview(int anchorId)
        {
            var raw = anchorId >= 0 && _context.Source.Expander != null
                ? _context.Source.Expander.Expand(anchorId)
                : null;
            int[] newIds = raw == null ? null : raw.ToArray();

            foreach (var id in _previewIds)
                if (newIds == null || System.Array.IndexOf(newIds, id) < 0)
                    NodeViews[id].ShowGroupOutline(false);
            if (newIds != null)
                foreach (var id in newIds)
                    if (!_previewIds.Contains(id))
                        NodeViews[id].ShowGroupOutline(true);

            _previewIds.Clear();
            if (newIds != null)
                _previewIds.AddRange(newIds);
        }
        #endregion

        #region 辅助方法
        private Sprite GetOverlaySpriteByType(OverlayType type) => type switch
        {
            OverlayType.Ephemeral => _config.PencilStrokeSprite,
            OverlayType.Persistent => _config.SolidOverlaySprite,
            OverlayType.Destroyed => _config.DestroyedSprite,
            _ => null
        };

        private Color GetOverlayColorByType(OverlayType type) => type switch
        {
            OverlayType.Ephemeral => _config.EphemeralOverlayColor,
            OverlayType.Persistent => _config.PersistentOverlayColor,
            OverlayType.Destroyed => _config.DestroyedOverlayColor,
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
