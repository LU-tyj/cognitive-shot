using System;
using Utils.StateMachine;

namespace Gameplay.Card.FSM
{
    public class CardViewFSM
    {
        private readonly CardViewController _viewController;
        private readonly BaseStateMachine _fsm = new ();

        public IState IdleState => _idleState;
        public IState ChoosingState => _choosingState;
        
        private readonly IdleState _idleState;
        private readonly HoverState _hoverState;
        // private readonly DragState _dragState;
        private readonly ChoosingState _choosingState;
        private readonly PlayedState _playedState;
        private readonly DisabledState _disabledState;

        public CardViewFSM(CardViewController viewController)
        {
            _viewController = viewController;

            _idleState     = Create<IdleState>(viewController);
            _hoverState    = Create<HoverState>(viewController);
            // _dragState     = Create<DragState>(viewController);
            _choosingState = Create<ChoosingState>(viewController);
            _playedState   = Create<PlayedState>(viewController);
            _disabledState = Create<DisabledState>(viewController);

            RegisterTransitions();
        }

        private void RegisterTransitions()
        {
            // 手势统一：点击任意可打卡 → Choosing（SelectionMode 分流交给打出后的 CardPlayer）；
            // 拖拽任意可打卡 → Drag。IsPlayable 为会话外可打出轴，IsDisabled 为会话暗化轴。
            At(_idleState, _hoverState, () => _viewController.IsPointerOver && !_viewController.IsDragging && 
                                              !_viewController.IsDisabled && !_viewController.IsPlayed);
            At(_hoverState, _choosingState, () => _viewController.IsSelected && _viewController.IsPlayable && 
                                                  !_viewController.IsDisabled);
            // At(_hoverState, _dragState, () => _viewController.IsDragging && _viewController.IsPlayable && !_viewController.IsDisabled);
            // At(_dragState, _playedState, () => _viewController.IsPlayed);
            // At(_dragState, _idleState, () => !_viewController.IsDragging && !_viewController.IsPlayed);

            // 会话中 IsPlayable=false：选中卡不被锁死在 Hover（指针离开即回 Idle）
            At(_hoverState, _idleState, () => !_viewController.IsPointerOver && !_viewController.IsDragging && 
                                              (!_viewController.IsSelected || !_viewController.IsPlayable));

           
            At(_choosingState, _playedState, () => _viewController.IsPlayed);
            At(_choosingState, _idleState, () => !_viewController.IsSelected && !_viewController.IsPlayed);
            At(_playedState, _idleState, () => !_viewController.IsPlayed);
            Any(_disabledState, () => _viewController.IsDisabled);
            At(_disabledState, _idleState, () => !_viewController.IsDisabled);
        }

        #region 私有辅助方法
        private T Create<T> (CardViewController viewController) where T : CardViewState, new()
        {
            var state = new T();
            state.Init(viewController);
            return state;
        }

        private void At(IState from, IState to, Func<bool> condition)
        {
            _fsm.AddTransition(from, to, new FuncPredicate(condition));
        }

        private void Any(IState to, Func<bool> condition)
        {
            _fsm.AddAnyTransition(to, new FuncPredicate(condition));
        }
        #endregion

        #region CardView 调用方法
        public void Start()
        {
            _fsm.SetState(_idleState);
        }

        public void Update()
        {
            _fsm.Update();
        }

        public void FixedUpdate()
        {
            _fsm.FixedUpdate();
        }

        public void ForceSetState(IState state)
        {
            _fsm.SetState(state);
        }
        
        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            CardViewState currentState = _fsm.CurrentState as CardViewState;
            currentState?.OnPointerClick(eventData);
        }
        #endregion
    }
}
