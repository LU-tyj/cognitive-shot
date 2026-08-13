using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using Gameplay.BattleField.Node;
using Gameplay.Turn;
using Utils.EventBus;

namespace Gameplay.BattleField
{
    public class BattleFieldView : MonoBehaviour
    {
        [SerializeField] private BattleFieldConfig _config;
        [SerializeField] private GameObject _nodePrefab;
        [SerializeField] private GameObject _badgePrefab;
        [SerializeField] private GameObject _scanOverlayPrefab;
        [SerializeField] private RectTransform _gridContainer;
        [SerializeField] private int _localPlayerId;

        public BattleFieldModel Model { get; private set; }
        public NodeView[] NodeViews { get; private set; }

        private readonly Dictionary<int, GameObject> _scanGroupToBadge = new();
        private readonly Queue<GameObject> _badgePool = new();

        private readonly Dictionary<int, List<ScanAreaOverlay>> _scanGroupToOverlay = new();
        private readonly Queue<ScanAreaOverlay> _overlayPool = new();

        private int _currentOutlinedGroupId = -1;

        private EventBinding<TurnPhaseEvent> _turnPhaseBinding;

        #region Unity Lifecycle
        private void Awake()
        {
            BoardGeometry.GridRows = _config.GridRows;
            BoardGeometry.GridCols = _config.GridCols;

            Model = new BattleFieldModel(_config);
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

            _turnPhaseBinding = new EventBinding<TurnPhaseEvent>(OnTurnPhaseChanged);
            EventBus<TurnPhaseEvent>.Subscribe(_turnPhaseBinding);
        }

        private void OnDestroy()
        {
            EventBus<TurnPhaseEvent>.Unsubscribe(_turnPhaseBinding);
        }
        #endregion

        #region Public API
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

        public int AddScanOverlay(OverlayType type, NodeModel[] nodes)
        {
            int coreCount = Model.CountCoresInNodes(nodes);
            var (scanGroupId, affectedNodeIds) = Model.AddScanArea(nodes, type, coreCount);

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
            }
            _scanGroupToOverlay[scanGroupId] = overlays;

            // Badge
            var (centroidRow, centroidCol) = Model.GetCentroid(nodes);
            var badgeGo = GetBadgeFromPool();
            var badge = badgeGo.GetComponent<Badge>();
            badge.Initialize(scanGroupId, type, coreCount);
            badge.OnHovered += OnBadgeHovered;
            badge.OnExited += OnBadgeExited;

            var badgeRect = badgeGo.transform as RectTransform;
            badgeRect.anchoredPosition = GridToCanvasPos(centroidRow, centroidCol);

            _scanGroupToBadge[scanGroupId] = badgeGo;

            badgeGo.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);

            EventBus<OverlayAddedEvent>.Publish(new OverlayAddedEvent
            {
                ScanGroupId = scanGroupId,
                Type = type,
                CoreCount = coreCount,
                NodeIds = affectedNodeIds
            });

            return scanGroupId;
        }

        public int AddScanOverlay(OverlayType type, int[] nodeIds)
        {
            NodeModel[] nodes = new NodeModel[nodeIds.Length];
            nodes = nodeIds.Select(nid => Model.GetNode(nid)).ToArray();
            return  AddScanOverlay(type, nodes);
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

        #region 事件调用方法
        private void OnTurnPhaseChanged(TurnPhaseEvent e)
        {
            if (e.Phase != TurnPhase.TurnEnd) return;

            // Collect ephemeral groups before clearing
            var ephemeralGroups = new List<int>();
            foreach (var (gid, _) in _scanGroupToBadge)
            {
                var area = Model.GetScanArea(gid);
                if (area != null && area.Type == OverlayType.Ephemeral)
                    ephemeralGroups.Add(gid);
            }

            ClearBadgeHighlight();

            var affectedNodeIds = Model.ClearEphemeralAreas();

            foreach (var gid in ephemeralGroups)
            {
                // Fade + recycle badge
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

                // Fade + recycle area overlays
                if (_scanGroupToOverlay.TryGetValue(gid, out var overlays))
                {
                    foreach (var o in overlays)
                        o.CanvasGroup.DOFade(0f, 0.5f)
                            .OnComplete(() => ReturnOverlayToPool(o));
                    _scanGroupToOverlay.Remove(gid);
                }
            }

            foreach (var nid in affectedNodeIds)
                NodeViews[nid].RefreshVisuals();

            EventBus<OverlayBatchClearedEvent>.Publish(new OverlayBatchClearedEvent
            {
                Type = OverlayType.Ephemeral
            });
        }
        #endregion
    }
}
