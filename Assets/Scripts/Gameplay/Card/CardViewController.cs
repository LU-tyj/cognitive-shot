using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

using Gameplay.Card.FSM;
using Gameplay.Target;
using Utils.EventBus;

namespace Gameplay.Card
{
    /// <summary>
    /// 卡牌交互控制层（UGUI 版）。挂载在 Card 根上。
    /// 职责：输入事实记录者（IPointer* 写组①标志位）+ FSM owner + 状态视觉调用者 + ITargetView。
    /// </summary>
    public class CardViewController : MonoBehaviour, ITargetView,
        IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        [SerializeField] private int _baseSortingOrder = 0;
        [SerializeField] private float _hoverLift = 40f;
        [SerializeField] private CardView _view;
        [SerializeField] private CardPlayer _cardPlayer;

        private RectTransform _rect;
        private Canvas _canvas;
        private Graphic[] _graphics;
        private bool _lastRaycastTarget = true;
        private CardViewFSM _fsm;
        private CardModel _model;
        private InteractState _interactState = InteractState.Normal;
        private TargetingSessionContext _sessionContext;

        private const int ElevatedSortingOffset = 1000;
        private const float HoverScale = 1.25f;

        private Canvas _sortCanvas;
        private bool _elevatedSorting;

        public bool IsPointerOver { get; set; }
        public bool IsDragging { get; set; }
        public bool IsSelected { get; set; }
        public bool IsDisabled { get; set; }
        public bool IsPlayable { get; private set; }
        public bool IsPlayed { get; private set; }
        public InteractState InteractState => _interactState;

        public int CardId { get; private set; }
        public CardModel Model => _model;

        public Vector2 OriginalPosition { get; set; }
        public float OriginalRotation { get; set; }

        /// <summary>当前 Choosing 卡（PlayZoneMask 点击提交/取消的访问点）。</summary>
        public static CardViewController CurrentChoosingCard { get; private set; }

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
            if (_cardPlayer == null)
                _cardPlayer = FindFirstObjectByType<CardPlayer>();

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

        private void Update()
        {
            // 防穿透（操作锁关闭非操作卡射线）仅会话外生效：会话中 Dimmed 须保持
            // raycastTarget 吞点击、Highlighted 须可点选，翻转会在悬停他卡时误关合法目标
            if (_interactState == InteractState.Normal && !IsPlayed)
            {
                bool target = _view.IsThisOperating || !CardView.IsOperating;
                if (target != _lastRaycastTarget)
                    ApplyRaycastTargets(target);
            }

            _fsm.Update();
        }

        private void ApplyRaycastTargets(bool on)
        {
            _lastRaycastTarget = on;
            foreach (var graphic in _graphics)
                graphic.raycastTarget = on;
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

            IsDisabled = false;
            IsDragging = false;
            IsPointerOver = false;
            IsSelected = false;
            IsPlayable = true;
            IsPlayed = false;
            _interactState = InteractState.Normal;
            _sessionContext = null;

            if (_view != null)
                _view.ApplyCardData(model.Data);

            _fsm.ForceSetState(_fsm.IdleState);
        }

        public void Reset()
        {
            _view.KillAll();
            _view.SetGray(false);
            _view.PlayRarityGlow(false);
            _view.SetPlayableHighlight(false);
            _view.SetValidOutline(false);
            _view.SetTargetSelected(false);
            if (_view.IsThisOperating)
                _view.SetOperating(false);
            if (CurrentChoosingCard == this)
                CurrentChoosingCard = null;

            IsDisabled = false;
            IsDragging = false;
            IsPointerOver = false;
            IsSelected = false;
            IsPlayable = true;
            IsPlayed = false;
            _interactState = InteractState.Normal;
            _sessionContext = null;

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

        /// <summary>可打出轴（唯一写入者 HandView）：IsPlayable + 绿色描边。</summary>
        public void SetPlayable(bool playable)
        {
            IsPlayable = playable;
            _view?.SetPlayableHighlight(playable);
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
            // 不设隔断守卫：IsPointerOver 保持新鲜，取消/Dimmed 退出后 Hover 无缝恢复
            IsPointerOver = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            IsPointerOver = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            // 输入隔断：Dimmed（IsDisabled）/ Played 冻结；会话中、不可打不进入拖拽
            if (IsDisabled || IsPlayed)
                return;
            if (_interactState != InteractState.Normal || !IsPlayable)
                return;
            IsDragging = true;
        }

        public void OnDrag(PointerEventData eventData)
        {

        }

        public void OnEndDrag(PointerEventData eventData)
        {
            IsDragging = false;
            if (IsDisabled || IsPlayed)
                return;
            if (_interactState != InteractState.Normal || !IsPlayable)
                return;
            if (PlayZoneMask.Instance != null && PlayZoneMask.Instance.ContainsScreenPoint(eventData.position))
                Play();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            // 输入隔断：Dimmed（IsDisabled）吞点击、Played 冻结
            if (IsDisabled || IsPlayed)
                return;

            bool left = eventData.button == PointerEventData.InputButton.Left;

            if (_interactState != InteractState.Normal)
            {
                // 会话中（Highlighted）：点击 = 选中切换，经事件上报（合法性由视图交互态保证）
                if (!left)
                    return; // 右键吞掉：会话取消走 Mask/背景点击
                IsSelected = !IsSelected;
                _view?.SetTargetSelected(IsSelected);
                EventBus<TargetCardClickedEvent>.Publish(new TargetCardClickedEvent { CardId = CardId });
                return;
            }

            if (!IsPlayable)
            {
                if (!left)
                    IsSelected = false; // 右键始终可取消
                return;
            }

            if (left)
                IsSelected = !IsSelected; // 点选 → Choosing；再点 → 取消
            else
                IsSelected = false;       // 右键取消 Choosing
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
            CurrentChoosingCard = this;
            _view.ScaleTo(Vector3.one * HoverScale, 0.15f);
            ElevateSorting();
            _view.SetOperating(true);
        }

        public void ClearChoosing()
        {
            if (CurrentChoosingCard == this)
                CurrentChoosingCard = null;
            _view.SetOperating(false);
        }

        public void SetPlayed()
        {
            // 不持操作锁：等待期间锁会让 Update 防穿透翻转误关其他卡射线（会话卡须可点选）
            _view.ScaleTo(Vector3.one * HoverScale, 0.15f);
            _view.MoveTo(OriginalPosition + Vector2.up * _hoverLift, 0.15f);
            ElevateSorting();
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

        #endregion

        #region 打出与取消（CardPlayer 回调面）

        /// <summary>提交打出（Choosing 点击合法区域 / Drag 松手合法区域）→ FSM 进入 PlayedState。</summary>
        public void Play()
        {
            IsPlayed = true;
        }

        /// <summary>Choosing 取消（Mask 右键 / 卡右键 / 再点卡）→ FSM 回 Idle。</summary>
        public void CancelChoosing()
        {
            IsSelected = false;
        }

        /// <summary>CardPlayer 会话取消时调用：Played → Idle；清 IsSelected 防 Hover→Choosing 重入。</summary>
        public void NotifyCancelled()
        {
            IsPlayed = false;
            IsSelected = false;
        }

        public void NotifyPlayRequested()
        {
            _cardPlayer?.OnPlayRequested(CardId);
        }

        public void BindCardPlayer(CardPlayer cardPlayer)
        {
            _cardPlayer = cardPlayer;
        }

        /// <summary>打出成功动画。onComplete 由 CardPlayer 传入——动画须在 CardManager.PlayCard（触发手牌视图回收）之前播放。</summary>
        public void PlayUseAnimation(System.Action onComplete)
        {
            _view.PlayUseAnimation(onComplete);
        }

        #endregion

        #region ITargetView

        /// <summary>
        /// 交互态分发（唯一调用方为 HandView）：Dimmed → Disabled 暗化吞点击；
        /// Highlighted → Valid 描边可点选；Normal → 会话外常态。发起卡（IsPlayed）豁免。
        /// </summary>
        public void SetInteractState(InteractState state)
        {
            if (IsPlayed)
                return; // 发起卡豁免（HandView 已跳过，此处双保险）

            _interactState = state;
            switch (state)
            {
                case InteractState.Dimmed:
                    ApplyRaycastTargets(true); // 保持射线以吞点击（点击分支 IsDisabled 守卫吞掉）
                    EnterDisabled();
                    ClearSessionSelection();
                    _view?.SetTargetSelected(false);
                    _view?.SetValidOutline(false);
                    break;
                case InteractState.Highlighted:
                    ApplyRaycastTargets(true); // 保持射线以点选上报
                    ExitDisabled();
                    _view?.SetValidOutline(true);
                    break;
                default:
                    ExitDisabled();
                    ClearSessionSelection();
                    _view?.SetValidOutline(false);
                    _view?.SetTargetSelected(false);
                    break;
            }
        }

        public void SetTargetingContext(TargetingSessionContext context)
        {
            _sessionContext = context;
            if (context == null)
                _view?.SetTargetSelected(false);
        }

        /// <summary>IsDisabled=true 的唯一写入入口（Dimmed 经此进入 FSM DisabledState）。</summary>
        public void EnterDisabled()
        {
            if (IsPlayed)
                return;
            IsDisabled = true;
        }

        public void ExitDisabled()
        {
            IsDisabled = false;
        }

        /// <summary>会话结束清理：防 IsSelected 残留 + IsPlayable 恢复后 Hover→Choosing 重入。</summary>
        public void ClearSessionSelection()
        {
            IsSelected = false;
        }

        #endregion
    }
}
