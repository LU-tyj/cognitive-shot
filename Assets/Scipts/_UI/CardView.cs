using System;
using _Gameplay.StateMachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Util.Tools;

namespace UI
{
    /// <summary>
    /// 卡牌视图。持有 CardViewFSM 和 CardHandler。
    /// 职责：
    ///   1. 初始化 Handler 和 FSM
    ///   2. 注册所有 Transition 及其条件
    ///   3. 驱动 FSM（Update / FixedUpdate）
    ///   4. 暴露 FSM 各 State 所需的属性和回调
    ///   5. 响应 Unity 输入事件（IPointerEnter/Exit, IBeginDrag/IDrag/IEndDrag）
    /// </summary>
    public class CardView : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        // ── Inspector ────────────────────────────────────────
        [SerializeField] private int baseSortingOrder = 0;
        [SerializeField] private SortingGroup sortingGroup;
        [SerializeField] private BoxCollider col;

        // ── 公开属性（FSM 各 State 读取） ────────────────────
        public int     BaseSortingOrder   => baseSortingOrder;
        public Vector3 OriginalPosition   { get; private set; }
        public Vector3 OriginalRotation   { get; private set; }  // 欧拉角
        public Vector3 PlayTargetPosition { get; private set; }  // 由 BattleManager 调用前设置

        // ── 内部 ─────────────────────────────────────────────
        private CardViewFSM _fsm;
        private CardHandler _handler;

        // ── FSM Transition 条件源（标志位） ──────────────────
        //
        // 【写入规则】标志位按写入者分三组，每组只由对应来源修改：
        //
        //   组① Unity 指针事件（OnPointer* / OnDrag*）
        //      _isPointerOver  — OnPointerEnter 写 true，OnPointerExit 写 false
        //      _isDragging     — OnBeginDrag 写 true，OnEndDrag 写 false
        //      _isSelected     — OnPointerClick 首次点击写 true，二次点击写 false
        //                        表示"已点选，等待二次确认（出牌 / 选中目标）"
        //      _activatedByDrag— OnBeginDrag 写 true，OnEndDrag / 状态回调写 false
        //                        区分激活方式：拖拽激活时 OnPointerClick 不重复触发选中逻辑
        //
        //   组② 外部系统调用（BattleManager / DropZone / EventBus）
        //      _canChoose      — BattleManager 发牌时写入：该卡出牌需要指定目标
        //      _isOverValidSlot— DropZone 写入：当前悬停在合法放置区
        //      _isPlayRequested— RequestPlay() 回调或 SetPlayTarget() 写入：已确认出牌
        //      _isDisabled     — SetDisabled() 写入：卡牌禁用，屏蔽所有输入
        //
        //   组③ FSM State 回调（EnterChoosing / OnChoosingCancelled / OnTargetConfirmed）
        //      _isChoosing     — EnterChoosing() 写 true，退出回调写 false
        //      _chooseCancelled— Update() 检测右键写 true，FSM.Update() 消费后当帧清零
        //                        单帧脉冲，不跨帧持续

        // 组① — 指针事件写入
        private bool _isPointerOver;    // 鼠标当前悬停在此卡上
        private bool _isDragging;       // 正在执行拖拽手势
        private bool _isSelected;       // 已点选，等待二次确认
        private bool _activatedByDrag;  // 本次激活由拖拽触发（非点击）

        // 组② — 外部系统写入
        private bool _canChoose;        // 出牌需要选择目标
        private bool _isOverValidSlot;  // 当前帧悬停在合法 DropZone 上
        private bool _isPlayRequested;  // 已向上层请求出牌，等待回调确认
        private bool _isDisabled;       // 卡牌禁用，屏蔽所有输入

        // 组③ — FSM State 回调写入
        private bool _isChoosing;       // 正处于目标选择模式（箭头显示中）
        private bool _chooseCancelled;  // 单帧脉冲：本帧右键取消了选择

        // —— 事件 ─────────────────────────────────────────────
        public event Action<CardView, Action<bool>> OnPlayRequested;

        private static CardView CurrentCardView; // 防止多卡同时处于 Hover

        #region unity 生命周期
        // ════════════════════════════════════════════════════
        //  生命周期
        // ════════════════════════════════════════════════════

        private void Awake()
        {
            sortingGroup = GetComponent<SortingGroup>();
            col          = GetComponent<BoxCollider>();

            _handler = new CardHandler(transform, Camera.main);
            _fsm     = new CardViewFSM(this, _handler);

            RegisterTransitions();

            _fsm.SetState(_fsm.Idle);
        }

        private void Update()
        {
            // ── Collider 开关（重叠卡牌防穿透）──────────────────
            // 当任意一张卡占用了全局操作锁（Hover / Drag / Choosing），
            // 其他所有卡关闭自身 Collider，使射线无法穿透到底层卡牌。
            // 自己是操作中的那张卡时保持开启（CardHandler.IsOperating 由本卡写入）。
            col.enabled = !CardHandler.IsOperating || _handler.IsThisOperating;

            // ── 右键取消（Choosing 状态）────────────────────────
            // 放在 FSM.Update() 之前，确保本帧标志位已就绪
            if (_isChoosing && Mouse.current.rightButton.wasPressedThisFrame)
                _chooseCancelled = true;

            _fsm.Update();

            // _chooseCancelled 是单帧脉冲，FSM 消费完后立即清除
            _chooseCancelled = false;
        }

        private void FixedUpdate()
        {
            _fsm.FixedUpdate();
        }

        // ════════════════════════════════════════════════════
        //  Transition 注册
        //  所有状态跳转条件集中在这里，一目了然
        // ════════════════════════════════════════════════════

        private void RegisterTransitions()
        {
            var sm = _fsm;

            // ── Idle ↔ Hover ──────────────────────────────────────────────────
            // 鼠标进入且未禁用 → Hover
            sm.At(sm.Idle, sm.Hover,
                new FuncPredicate(() => _isPointerOver && !_isDragging && !_isDisabled));

            // 鼠标离开、没有拖拽、没有点选 → 回 Idle
            // !_isSelected 防止点选后鼠标移走导致选中丢失
            sm.At(sm.Hover, sm.Idle,
                new FuncPredicate(() => !_isPointerOver && !_isDragging && !_isSelected));

            // ── Hover → Drag / Choosing ───────────────────────────────────────
            // 激活条件：已点选（_isSelected）或正在拖拽（_isDragging）
            // _canChoose 决定走哪条分支，两条互斥

            // 普通出牌（无需选目标）→ Drag
            sm.At(sm.Hover, sm.Drag,
                new FuncPredicate(() => !_canChoose && (_isDragging || _isSelected)));

            // 需要选目标的出牌 → Choosing
            sm.At(sm.Hover, sm.Choosing,
                new FuncPredicate(() => _canChoose && (_isDragging || _isSelected)));

            // ── Drag → Idle ───────────────────────────────────────────────────
            // 松手且未点选、未确认出牌 → 弹回手牌位置
            sm.At(sm.Drag, sm.Idle,
                new FuncPredicate(() => !_isDragging && !_isSelected && !_isPlayRequested));

            // ── Choosing → Idle ───────────────────────────────────────────────
            // _isChoosing 由 OnChoosingCancelled / OnTargetConfirmed 清零后触发
            sm.At(sm.Choosing, sm.Idle,
                new FuncPredicate(() => !_isChoosing));

            // ── Any → Disabled ────────────────────────────────────────────────
            sm.Any(sm.Disabled,
                new FuncPredicate(() => _isDisabled));

            // ── Disabled → Idle ───────────────────────────────────────────────
            sm.At(sm.Disabled, sm.Idle,
                new FuncPredicate(() => !_isDisabled));
        }
        #endregion

        #region unity 输入事件
        // ════════════════════════════════════════════════════
        //  Unity 输入事件
        //  原则：只写组①标志位，不读组②③，不直接操作 FSM。
        //  Transition 条件在 RegisterTransitions() 里统一声明。
        // ════════════════════════════════════════════════════

        public void OnPointerEnter(PointerEventData e)
        {
            // 双重防护：
            // 第一层 — Collider 在 Update() 里根据 CardHandler.IsOperating 动态关闭，
            //           从物理层面阻止射线打到底层卡牌（根本解决）。
            // 第二层 — CurrentCardView 静态锁作为软件层兜底，
            //           处理 Collider 关闭生效前的极短窗口期（同帧边界情况）。
            if (_isDisabled) return;
            if (CurrentCardView != null) return;

            CurrentCardView = this;
            _isPointerOver  = true;
        }

        public void OnPointerExit(PointerEventData e)
        {
            // 只有当前持有锁的卡才能释放，防止其他卡的 Exit 事件误清除
            if (CurrentCardView != this) return;

            CurrentCardView = null;
            _isPointerOver  = false;
        }

        public void OnPointerClick(PointerEventData e)
        {
            // 只处理左键；右键取消在 Update() 里通过 InputSystem 统一检测
            if (e.button != PointerEventData.InputButton.Left) return;

            // 拖拽手势结束时 Unity 会额外触发一次 Click，用 _activatedByDrag 过滤掉
            // 避免"拖拽松手 → 误触发点选逻辑"
            if (_activatedByDrag) return;

            // Choosing 状态下此卡的 Collider 仍然开启（需要接受目标点击），
            // 但点到卡牌自身视为无效操作，直接忽略
            if (_isChoosing) return;

            if (!_isSelected)
            {
                // 第一次点击：激活卡牌，等待二次确认
                _isSelected = true;
            }
            else
            {
                // 第二次点击：若悬停在合法区域则出牌，否则取消选中
                _isSelected = false;
                if (_isOverValidSlot)
                    RequestPlay();
                _isOverValidSlot = false;
            }
        }

        public void OnBeginDrag(PointerEventData e)
        {
            _isDragging      = true;
            _activatedByDrag = true; // 标记本次激活来自拖拽，OnPointerClick 将跳过点选逻辑
        }

        public void OnDrag(PointerEventData e)
        {
            // 位移由 DragState / ChoosingState 的 OnUpdate() 驱动，此处无需处理
        }

        public void OnEndDrag(PointerEventData e)
        {
            _isDragging = false;

            if (_isChoosing)
            {
                // Choosing 状态：拖拽松手不触发出牌逻辑，
                // 目标确认由 TargetView 回调 OnTargetConfirmed() 处理
                // _activatedByDrag 留给 OnChoosingCancelled / OnTargetConfirmed 清理
                return;
            }

            // 普通 Drag 状态：松手时若在合法槽上则出牌
            if (_isOverValidSlot)
                RequestPlay();

            _activatedByDrag = false;
            _isOverValidSlot = false;
        }
        #endregion

        private void RequestPlay()
        {
            OnPlayRequested?.Invoke(this, success =>
            {
                _isPlayRequested = success;
            });
        }

        #region 外部调用接口
        // ════════════════════════════════════════════════════
        //  外部调用接口
        // ════════════════════════════════════════════════════

        /// <summary>HandView 调用：更新手牌区位置和旋转。</summary>
        public void MoveToHandPosition(Vector3 position, Quaternion rotation, float duration)
        {
            OriginalPosition = position;
            OriginalRotation = rotation.eulerAngles;
            _handler.MoveTo(position, duration);
            _handler.RotateTo(rotation.eulerAngles, duration);
        }

        /// <summary>HandView 调用：更新渲染顺序。</summary>
        public void SetOrderInLayer(int order)
        {
            baseSortingOrder = order;
            SetSortingOrder(order);
        }

        /// <summary>HandView 调用：记录原始位置（Spline 上的位置）。</summary>
        public void SetOriginalPosition(Vector3 position)
        {
            OriginalPosition = position;
        }

        /// <summary>BattleManager 调用：该卡牌打出时需要选择目标。</summary>
        public void SetCanChoose(bool canChoose)
        {
            _canChoose = canChoose;
        }

        /// <summary>BattleManager 调用：设置出牌动画目标点，然后 FSM 进入 Played。</summary>
        public void SetPlayTarget(Vector3 targetWorldPosition)
        {
            PlayTargetPosition = targetWorldPosition;
            _isPlayRequested   = true;
        }

        /// <summary>DropZone 调用：通知当前是否悬停在合法槽位上。</summary>
        public void SetOverValidSlot(bool isOver)
        {
            _isOverValidSlot = isOver;
        }

        /// <summary>EventBus 或 BattleManager 调用：切换禁用状态。</summary>
        public void SetDisabled(bool disabled)
        {
            _isDisabled = disabled;
        }
        #endregion

        #region FSM State 回调
        // ════════════════════════════════════════════════════
        //  FSM State 回调（由 State 内部调用）
        // ════════════════════════════════════════════════════

        /// <summary>
        /// ChoosingState.OnEnter() 调用。
        /// 激活箭头、锁定标志位，使 Transition 条件 !_isChoosing 为 false。
        /// </summary>
        public void EnterChoosing()
        {
            _isChoosing = true;
            // Collider 在选择期间保持开启，使目标可被 PhysicsRaycaster 检测
            BezierArrows.Instance.Show(transform);
        }

        /// <summary>
        /// ChoosingState 内部每帧调用，返回本帧是否应退出 Choosing。
        /// State 读取后用于驱动自身逻辑（如高亮目标）；
        /// 实际状态跳转仍由 Transition 条件 !_isChoosing 触发。
        /// </summary>
        public bool IsChoosingCancelled => _chooseCancelled;

        /// <summary>
        /// ChoosingState 调用：右键取消选择，回到 Idle。
        /// </summary>
        public void OnChoosingCancelled()
        {
            _isChoosing      = false;
            _isSelected      = false;
            _isDragging      = false;
            _activatedByDrag = false;
            BezierArrows.Instance.Hide();
        }

        /// <summary>
        /// TargetView（目标物） 或 ChoosingState 调用：成功选中目标，触发出牌。
        /// </summary>
        public void OnTargetConfirmed(Vector3 targetWorldPosition)
        {
            _isChoosing      = false;
            _isSelected      = false;
            _isDragging      = false;
            _activatedByDrag = false;
            BezierArrows.Instance.Hide();
            SetPlayTarget(targetWorldPosition);
        }

        /// <summary>PlayedState 动画完成后调用。</summary>
        public void OnPlayAnimationComplete()
        {
            // 通知上层卡牌表现已完成
            // 例：EventBus.Publish(new CardPlayAnimDoneEvent(this));
        }
        #endregion

        // ════════════════════════════════════════════════════
        //  视觉控制（由 State 调用）
        // ════════════════════════════════════════════════════

        public void SetSortingOrder(int order)
        {
            sortingGroup.sortingOrder = order;
        }

        /// <summary>
        /// HoverState / DragState / ChoosingState 的 OnEnter 传 true，OnExit 传 false。
        /// 内部转发给 CardHandler，同时更新全局锁和实例标记。
        /// </summary>
        public void SetOperating(bool value) => _handler.SetOperating(value);

        public void SetGrayScale(bool gray)
        {
            // 例：_spriteRenderer.material = gray ? _grayMaterial : _normalMaterial;
        }
    }
}