using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using Gameplay.BattleField.Node;
using Utils.EventBus;

namespace Gameplay.BattleField
{
    public class BattleFieldView : MonoBehaviour
    {
        [SerializeField] private GameObject _nodePrefab;
        [SerializeField] private GameObject _badgePrefab;
        [SerializeField] private RectTransform _gridContainer;
        [SerializeField] private float _cellSize = 120f;
        [SerializeField] private Vector2 _gridOrigin = new Vector2(-240f, 180f);
        [SerializeField] private int _localPlayerId;

        [Header("Overlay Sprites")]
        [SerializeField] private Sprite _pencilStrokeSprite;
        [SerializeField] private Sprite _solidOverlaySprite;
        [SerializeField] private Sprite _destroyedSprite;

        [Header("Overlay Colors")]
        [SerializeField] private Color _ephemeralOverlayColor = new Color(1f, 1f, 0.6f, 0.4f);
        [SerializeField] private Color _persistentOverlayColor = new Color(0.4f, 1f, 0.4f, 0.3f);
        [SerializeField] private Color _destroyedOverlayColor = new Color(1f, 0.2f, 0.2f, 0.6f);

        public BattleFieldModel Model { get; private set; }
        public NodeView[] NodeViews { get; private set; }

        private readonly Dictionary<int, GameObject> _scanGroupToBadge = new();
        private readonly Queue<GameObject> _badgePool = new();

        private int _currentOutlinedGroupId = -1;
        private readonly HashSet<int> _hoverHighlightedNodeIds = new();

        private EventBinding<TurnPhaseEvent> _turnPhaseBinding;

        #region Unity Lifecycle
        private void Awake()
        {
            Model = new BattleFieldModel();
            NodeViews = new NodeView[25];

            for (int row = 0; row < 5; row++)
            {
                for (int col = 0; col < 5; col++)
                {
                    int nodeId = row * 5 + col;
                    var go = Instantiate(_nodePrefab, _gridContainer);
                    var view = go.GetComponent<NodeView>();

                    var pos = _gridOrigin + new Vector2(col * _cellSize, -row * _cellSize);
                    (go.transform as RectTransform).anchoredPosition = pos;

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

            foreach (var nid in affectedNodeIds)
                NodeViews[nid].SetOverlayImage(sprite, color);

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
            OverlayType.Ephemeral => _pencilStrokeSprite,
            OverlayType.Persistent => _solidOverlaySprite,
            OverlayType.Destroyed => _destroyedSprite,
            _ => null
        };

        private Color GetOverlayColorByType(OverlayType type) => type switch
        {
            OverlayType.Ephemeral => _ephemeralOverlayColor,
            OverlayType.Persistent => _persistentOverlayColor,
            OverlayType.Destroyed => _destroyedOverlayColor,
            _ => Color.clear
        };
        
        private Vector2 GridToCanvasPos(float row, float col)
        {
            return _gridOrigin + new Vector2(col * _cellSize, -row * _cellSize);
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

            var groupNodes = Model.GetNodesByScanGroup(scanGroupId);
            if (groupNodes.Length == 0) return;

            _currentOutlinedGroupId = scanGroupId;

            var area = Model.GetScanArea(scanGroupId);
            if (area == null) return;

            Sprite sprite = GetOverlaySpriteByType(area.Type);
            Color color = GetOverlayColorByType(area.Type);

            foreach (var node in groupNodes)
            {
                NodeViews[node.NodeId].SetOverlayImage(sprite, color);
                _hoverHighlightedNodeIds.Add(node.NodeId);
            }
        }

        private void OnBadgeExited() => ClearBadgeHighlight();

        private void ClearBadgeHighlight()
        {
            foreach (var nid in _hoverHighlightedNodeIds)
                RefreshNodeOverlay(nid);
            _hoverHighlightedNodeIds.Clear();
            _currentOutlinedGroupId = -1;
        }
        #endregion

        #region 事件调用方法
        private void OnTurnPhaseChanged(TurnPhaseEvent e)
        {
            if (e.Phase != TurnPhase.End) return;

            var ephemeralGroups = new List<int>();
            foreach (var (gid, _) in _scanGroupToBadge)
            {
                var area = Model.GetScanArea(gid);
                if (area != null && area.Type == OverlayType.Ephemeral)
                    ephemeralGroups.Add(gid);
            }

            var affectedNodeIds = Model.ClearEphemeralAreas();

            foreach (var gid in ephemeralGroups)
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
            }

            foreach (var nid in affectedNodeIds)
            {
                RefreshNodeOverlay(nid);
                NodeViews[nid].RefreshVisuals();
            }

            EventBus<OverlayBatchClearedEvent>.Publish(new OverlayBatchClearedEvent
            {
                Type = OverlayType.Ephemeral
            });
        }
        #endregion
    }
}
