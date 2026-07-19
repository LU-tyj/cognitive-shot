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
        private readonly DragState _dragState;
        private readonly ChoosingState _choosingState;
        private readonly DisabledState _disabledState;

        public CardViewFSM(CardViewController viewController)
        {
            _viewController = viewController;

            _idleState     = Create<IdleState>(viewController);
            _hoverState    = Create<HoverState>(viewController);
            _dragState     = Create<DragState>(viewController);
            _choosingState = Create<ChoosingState>(viewController);
            _disabledState = Create<DisabledState>(viewController);

            RegisterTransitions();
        }

        private void RegisterTransitions()
        {
            At(_idleState, _hoverState, () => _viewController.IsPointerOver && !_viewController.IsDragging && !_viewController.IsDisabled);

            // Hover → Choosing: 仅 Targeted 模式的卡牌点击时进入交互式目标选择
            At(_hoverState, _choosingState, () => _viewController.IsSelected && _viewController.SelectionMode == SelectionMode.Targeted);

            // Hover → Drag: None / Random / All 模式走现有拖拽路径
            At(_hoverState, _dragState, () => _viewController.IsDragging || (_viewController.IsSelected && _viewController.SelectionMode != SelectionMode.Targeted));

            At(_hoverState, _idleState, () => !_viewController.IsPointerOver && !_viewController.IsDragging && !_viewController.IsSelected);
            At(_dragState, _idleState, () => !_viewController.IsDragging && !_viewController.IsSelected);
            At(_choosingState, _idleState, () => !_viewController.IsSelected);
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
        #endregion
    }
}
