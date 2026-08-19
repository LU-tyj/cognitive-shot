using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

using Gameplay.Card.FSM;
using Gameplay.Target;

namespace Gameplay.Card
{
    /// <summary>
    /// 卡牌交互控制层（UGUI 版）。挂载在 Card 根上。
    /// 职责：输入事实记录者（IPointer* 写组①标志位）+ FSM owner + 状态视觉调用者。
    /// </summary>
    public class CardViewController : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        [SerializeField] private int _baseSortingOrder = 0;
        [SerializeField] private float _hoverLift = 40f;
        [SerializeField] private CardView _view;

        private RectTransform _rect;
        private Canvas _canvas;
        private Graphic[] _graphics;
        private bool _lastRaycastTarget = true;
        private CardViewFSM _fsm;
        private CardModel _model;

        private const int ElevatedSortingOffset = 1000;
        private const float HoverScale = 1.25f;

        private Canvas _sortCanvas;
        private bool _elevatedSorting;

        public bool IsPointerOver { get; set; }
        public bool IsDragging { get; set; }
        public bool IsSelected { get; set; }
        public bool IsDisabled { get; set; }

        public string CardId { get; private set; }
        public SelectionMode SelectionMode { get; set; }

        public Vector2 OriginalPosition { get; set; }
        public float OriginalRotation { get; set; }

        #region Unity生命周期

        private void Awake()
        {
            _rect = GetComponent<RectTransform>();
            // 从父链取根 Canvas，避免拿到卡牌根上的嵌套 Canvas
            _canvas = transform.parent != null ? transform.parent.GetComponentInParent<Canvas>() : null;
            if (_canvas == null)
                _canvas = FindFirstObjectByType<Canvas>();
            _graphics = GetComponentsInChildren<Graphic>(true);

            if (_view == null)
                _view = GetComponent<CardView>();

            SetupSortCanvas();
            SetupHoverHitZone();

            _fsm = new CardViewFSM(this);
        }

        private void SetupSortCanvas()
        {
            _sortCanvas = GetComponent<Canvas>();
            if (_sortCanvas == null)
            {
                Debug.LogError($"[CardViewController] {name} 缺少 Canvas 组件：渲染排序依赖卡牌根节点上的嵌套 Canvas", this);
                return;
            }
            if (GetComponent<GraphicRaycaster>() == null)
            {
                Debug.LogError($"[CardViewController] {name} 的嵌套 Canvas 缺少 GraphicRaycaster：" +
                               "UGUI 的 Graphic 注册到最近的 Canvas，根 Canvas 的 raycaster 不穿透，无 raycaster 时卡牌收不到指针事件", this);
            }
            _sortCanvas.overrideSorting = true;
            _sortCanvas.sortingOrder = _baseSortingOrder;
        }

        private void SetupHoverHitZone()
        {
            Image rootImage = GetComponent<Image>();
            if (rootImage == null)
                return;

            // Hover 放大 1.25 + 上移会把卡牌底边抬离指针，指针原地不动 →
            // Exit → 缩小回来 → 重新 Enter，形成振荡。用负 raycastPadding 把
            // 根 Image 的命中区域向下扩展，使 Hover 后的命中区仍覆盖原卡面。
            float idleBottom = -_rect.sizeDelta.y * 0.5f;
            float hoveredBottomLocal = (idleBottom - _hoverLift) / HoverScale;
            float bottomExpand = hoveredBottomLocal - idleBottom;
            rootImage.raycastPadding = new Vector4(0f, bottomExpand, 0f, 0f);
        }

        private void Start()
        {
            _fsm.Start();
        }

        private void OnEnable()
        {
            if (TargetSelector.Instance != null)
            {
                TargetSelector.Instance.OnConfirmed += OnTargetConfirmed;
                TargetSelector.Instance.OnCancelled += OnTargetCancelled;
            }
        }

        private void OnDisable()
        {
            if (TargetSelector.Instance != null)
            {
                TargetSelector.Instance.OnConfirmed -= OnTargetConfirmed;
                TargetSelector.Instance.OnCancelled -= OnTargetCancelled;
            }
        }

        private void Update()
        {
            // 防穿透：操作锁开启时，非操作卡的 raycastTarget 关闭（载体从 BoxCollider 换为 raycastTarget）
            bool target = _view.IsThisOperating || !CardView.IsOperating;
            if (target != _lastRaycastTarget)
            {
                _lastRaycastTarget = target;
                foreach (var graphic in _graphics)
                    graphic.raycastTarget = target;
            }

            _fsm.Update();
        }

        private void FixedUpdate()
        {
            _fsm.FixedUpdate();
        }

        #endregion

        #region 卡牌池化方法

        public void Initialize(CardModel model)
        {
            _model = model;
            CardId = model.CardId;
            SelectionMode = model.SelectionMode;

            IsDisabled = false;
            IsDragging = false;
            IsPointerOver = false;
            IsSelected = false;

            if (_view != null)
                _view.ApplyCardData(model.Data);

            _fsm.ForceSetState(_fsm.IdleState);
        }

        public void Reset()
        {
            _view.KillAll();
            _view.SetGray(false);
            _view.PlayRarityGlow(false);
            if (_view.IsThisOperating)
                _view.SetOperating(false);

            IsDisabled = false;
            IsDragging = false;
            IsPointerOver = false;
            IsSelected = false;

            _model = null;
        }

        #endregion

        #region HandView 开放接口

        public void SetOrderInLayer(int i)
        {
            _baseSortingOrder = i;
            if (_sortCanvas == null)
                return;
            _sortCanvas.sortingOrder = _elevatedSorting ? i + ElevatedSortingOffset : i;
        }

        public void MoveToHandPosition(Vector2 anchoredPos, float zAngle, float duration)
        {
            OriginalPosition = anchoredPos;
            OriginalRotation = zAngle;
            _view.MoveTo(anchoredPos, duration);
            _view.RotateTo(zAngle, duration);
        }

        private void ElevateSorting()
        {
            _elevatedSorting = true;
            if (_sortCanvas != null)
                _sortCanvas.sortingOrder = _baseSortingOrder + ElevatedSortingOffset;
        }

        private void RestoreSorting()
        {
            _elevatedSorting = false;
            if (_sortCanvas != null)
                _sortCanvas.sortingOrder = _baseSortingOrder;
        }

        #endregion

        #region 鼠标接口实现

        public void OnPointerEnter(PointerEventData eventData)
        {
            IsPointerOver = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            IsPointerOver = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            IsDragging = true;
        }

        public void OnDrag(PointerEventData eventData)
        {

        }

        public void OnEndDrag(PointerEventData eventData)
        {
            IsDragging = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                IsSelected = !IsSelected;
            else if (eventData.button == PointerEventData.InputButton.Right)
                IsSelected = false;
        }

        #endregion

        #region 状态调用方法

        public void SetIdle()
        {
            _view.ScaleTo(Vector3.one, 0.2f);
            _view.MoveTo(OriginalPosition, 0.2f);
            _view.RotateTo(OriginalRotation, 0.2f);
            RestoreSorting();
        }

        public void SetHover()
        {
            _view.ScaleTo(Vector3.one * HoverScale, 0.15f);
            _view.MoveTo(OriginalPosition + Vector2.up * _hoverLift, 0.15f);
            ElevateSorting();
            _view.SetOperating(true);
        }

        public void ClearHover()
        {
            _view.SetOperating(false);
        }

        public void SetDrag()
        {
            _view.ScaleTo(Vector3.one * 1.1f, 0.1f);
            _view.RotateTo(0f, 0.1f);
            ElevateSorting();
            _view.SetOperating(true);
        }

        public void ClearDrag()
        {
            _view.KillAll();
            _view.SetOperating(false);
        }

        public void FollowMouse()
        {
            if (_canvas == null || _rect == null)
                return;

            Vector2 mousePos = Mouse.current.position.ReadValue();
            Camera cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;

            RectTransform parentRect = _rect.parent as RectTransform;
            if (parentRect == null)
                return;

            // anchoredPosition 的原点是父节点锚点参考点而非画布中心：鼠标先换算到父节点局部空间，
            // 再减去锚点参考点偏移，使卡牌 pivot 精确落在鼠标处，与 CardRoot 的位置/锚点解耦
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRect, mousePos, cam, out Vector2 parentLocal))
                return;

            Vector2 anchorRef = new Vector2(
                Mathf.Lerp(parentRect.rect.xMin, parentRect.rect.xMax,
                    _rect.anchorMin.x + (_rect.anchorMax.x - _rect.anchorMin.x) * _rect.pivot.x),
                Mathf.Lerp(parentRect.rect.yMin, parentRect.rect.yMax,
                    _rect.anchorMin.y + (_rect.anchorMax.y - _rect.anchorMin.y) * _rect.pivot.y));
            _rect.anchoredPosition = parentLocal - anchorRef;
        }

        public void SetChoosing()
        {
            _view.ScaleTo(Vector3.one * 1.3f, 0.15f);
            ElevateSorting();
            _view.SetOperating(true);
        }

        public void ClearChoosing()
        {
            _view.SetOperating(false);
        }

        public void SetDisabled()
        {
            _view.ScaleTo(Vector3.one, 0.2f);
            _view.MoveTo(OriginalPosition, 0.2f);
            _view.RotateTo(OriginalRotation, 0.2f);
            RestoreSorting();
            _view.SetGray(true);
        }

        public void ClearDisabled()
        {
            _view.SetGray(false);
        }

        public void KillAll() => _view.KillAll();

        private void OnTargetConfirmed(TargetResult _) => NotifyUsed();
        private void OnTargetCancelled() => NotifyCancelled();

        private void NotifyUsed()
        {
            _fsm.ForceSetState(_fsm.IdleState);
            PlayUseAnimation();
        }

        private void NotifyCancelled()
        {
            _fsm.ForceSetState(_fsm.IdleState);
        }

        private void PlayUseAnimation()
        {
            _view.PlayUseAnimation(() =>
                Debug.Log($"[CardView] Use animation finished: {name}"));
            // 后续：动画结束回调 → EventBus.Publish(CardUseAnimationFinished)（CardPlayer 骨架接入）
        }

        #endregion

        #region 静态辅助

        public static bool IsPointerInPlayZone()
        {
            var ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
            return Physics.Raycast(ray, out _, float.MaxValue, LayerMask.GetMask("PlayZone"));
        }

        #endregion
    }
}
