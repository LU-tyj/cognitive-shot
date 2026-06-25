using System;
using Utils.StateMachine;

namespace Gameplay.Card.FSM
{
    public class CardViewFSM
    {
        private readonly CardView _view;
        private readonly BaseStateMachine _fsm = new ();

        public IState IdleState => _idleState;
        public IState ChoosingState => _choosingState;

        private readonly IdleState _idleState;
        private readonly HoverState _hoverState;
        private readonly DragState _dragState;
        private readonly ChoosingState _choosingState;
        private readonly DisabledState _disabledState;

        public CardViewFSM(CardView view)
        {
            _view = view;

            _idleState     = Create<IdleState>(view);
            _hoverState    = Create<HoverState>(view);
            _dragState     = Create<DragState>(view);
            _choosingState = Create<ChoosingState>(view);
            _disabledState = Create<DisabledState>(view);

            RegisterTransitions();
        }

        private void RegisterTransitions()
        {
            At(_idleState, _hoverState, () => _view.IsPointerOver && !_view.IsDragging && !_view.IsDisabled);

            // Hover → Choosing: 仅 Targeted 模式的卡牌点击时进入交互式目标选择
            At(_hoverState, _choosingState, () => _view.IsSelected && _view.SelectionMode == SelectionMode.Targeted);

            // Hover → Drag: None / Random / All 模式走现有拖拽路径
            At(_hoverState, _dragState, () => _view.IsDragging || (_view.IsSelected && _view.SelectionMode != SelectionMode.Targeted));

            At(_hoverState, _idleState, () => !_view.IsPointerOver && !_view.IsDragging && !_view.IsSelected);
            At(_dragState, _idleState, () => !_view.IsDragging && !_view.IsSelected);
            At(_choosingState, _idleState, () => !_view.IsSelected);
            Any(_disabledState, () => _view.IsDisabled);
            At(_disabledState, _idleState, () => !_view.IsDisabled);
        }

        #region 私有辅助方法
        private T Create<T> (CardView view) where T : CardViewState, new()
        {
            var state = new T();
            state.Init(view);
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
