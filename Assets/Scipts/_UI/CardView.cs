using System;
using _Gameplay.StateMachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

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
        public int       BaseSortingOrder  => baseSortingOrder;
        public Vector3   OriginalPosition  { get; private set; }
        public Vector3   OriginalRotation  { get; private set; }   // 欧拉角
        public Vector3   PlayTargetPosition { get; private set; }  // 由 BattleManager 调用前设置

        // ── 内部 ─────────────────────────────────────────────
        private CardViewFSM _fsm;
        private CardHandler _handler;

        // 输入标志位，作为 FSM Transition 的条件源
        private bool _isPointerOver;
        private bool _isSelected;
        private bool _isDragging;
        private bool _canChoose; // 决定是否可以选择对象
        private bool _isChoosing; // 当可以选择时，使用箭头进行选择
        private bool _isOverValidSlot;   // 由 DropZone 回调写入
        private bool _isPlayRequested;   // 由 OnEndDrag 写入
        private bool _isDisabled;        // 由 EventBus / BattleManager 写入
        private bool _enterByDrag; // true = 拖动进入，false = 点击进入
        
        // —— Unity Action ——————————————————————————————————————
        public event Action<CardView, Action<bool>> OnPlayRequested;

        private static CardView CurrentCardView = null; // 用于全局访问当前操作的卡牌

        // ════════════════════════════════════════════════════
        //  生命周期
        // ════════════════════════════════════════════════════

        private void Awake()
        {
            sortingGroup = GetComponent<SortingGroup>();
            col = GetComponent<BoxCollider>();
            
            _handler = new CardHandler(transform, Camera.main);
            _fsm     = new CardViewFSM(this, _handler);

            RegisterTransitions();

            _fsm.SetState(_fsm.Idle);
        }

        private void Update()
        {
            _fsm.Update();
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

            // Idle → Hover：鼠标进入且未禁用
            sm.At(sm.Idle, sm.Hover,
                new FuncPredicate(() => _isPointerOver && !_isDragging && !_isDisabled));

            // Hover → Idle：鼠标离开
            sm.At(sm.Hover, sm.Idle,
                new FuncPredicate(() => !_isPointerOver && !_isDragging));

            // Hover → Drag：开始拖拽
            sm.At(sm.Hover, sm.Drag,
                new FuncPredicate(() => _isDragging || _isSelected)); 
            
            // Drag → Idle：松手时不在合法 Slot 上（弹回）
            sm.At(sm.Drag, sm.Idle,
                new FuncPredicate(() => !_isDragging && !_isSelected && !_isPlayRequested));

            // Any → Disabled：BattleManager 通知禁用
            sm.Any(sm.Disabled,
                new FuncPredicate(() => _isDisabled));

            // Disabled → Idle：重新启用
            sm.At(sm.Disabled, sm.Idle,
                new FuncPredicate(() => !_isDisabled));
        }

        // ════════════════════════════════════════════════════
        //  Unity 输入事件 → 写标志位，不直接操作 FSM
        // ════════════════════════════════════════════════════

        public void OnPointerEnter(PointerEventData e)
        {
            
            if (_isDisabled) return;
            if (CurrentCardView != null) return;

            CurrentCardView = this;
            _isPointerOver = true;
        }

        public void OnPointerExit(PointerEventData e)
        {
            if (CurrentCardView != this) return; 
            
            CurrentCardView = null;
            _isPointerOver = false;
        }


        // OnPointerClick（第一次点击）
        public void OnPointerClick(PointerEventData e)
        {
            if (!_isSelected && !_enterByDrag)
            {
                _isSelected   = true;
            }
            else
            {
                _isSelected      = false;
                if (_isOverValidSlot)
                {
                    RequestPlay();
                }
                _isOverValidSlot = false;
            }
        }

        // OnBeginDrag
        public void OnBeginDrag(PointerEventData e)
        {
            _isDragging  = true;
            _enterByDrag  = true;
        }
        
        public void OnDrag(PointerEventData e)
        {
            // 位移由 DragState.OnUpdate 处理，这里只需保持标志位
        }

        public void OnEndDrag(PointerEventData e)
        {
            _isDragging = false;

            if (_isOverValidSlot)
            {
                RequestPlay();
            }
            
            _enterByDrag = false;
            _isOverValidSlot = false;
        }

        private void RequestPlay()
        {
            OnPlayRequested?.Invoke(this, success =>
            {
                _isPlayRequested = success;
            });
        }

        // ════════════════════════════════════════════════════
        //  外部调用接口
        // ════════════════════════════════════════════════════

        /// <summary>HandView 调用：更新手牌区位置和旋转。</summary>
        public void MoveToHandPosition(Vector3 position, Quaternion rotation, float duration)
        {
            // Drag 状态时忽略手牌重排，等回到 Idle 后 OriginalPosition 已更新会自动归位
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

        // ════════════════════════════════════════════════════
        //  FSM State 回调（由 State 内部调用，不对外暴露逻辑）
        // ════════════════════════════════════════════════════

        /// <summary>PlayedState 动画完成后调用。</summary>
        public void OnPlayAnimationComplete()
        {
            // 通知上层（EventBus 或直接引用）卡牌表现已完成
            // 具体是销毁 GO 还是转为场上随从 View，由业务层决定
            // 例：EventBus.Publish(new CardPlayAnimDoneEvent(this));
        }

        // ════════════════════════════════════════════════════
        //  视觉控制（由 State 调用）
        // ════════════════════════════════════════════════════

        public void SetSortingOrder(int order)
        {
            // 根据项目实际渲染方式修改，常见两种：
            // Canvas 模式：GetComponent<Canvas>().sortingOrder = order;
            // SpriteRenderer 模式：GetComponent<SpriteRenderer>().sortingOrder = order;
            sortingGroup.sortingOrder = order;
        }

        public void SetGrayScale(bool gray)
        {
            // 常见实现：挂一个 GrayScaleMaterial 切换，或用 SpriteRenderer.color
            // 例：_spriteRenderer.material = gray ? _grayMaterial : _normalMaterial;
        }
    }
}