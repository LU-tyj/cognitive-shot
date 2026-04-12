using _Gameplay.StateMachine;

namespace UI
{
    public class BaseCardViewState : IState
    {
        protected readonly CardViewFSM _fsm;
        
        public BaseCardViewState(CardViewFSM fsm) => _fsm = fsm;

        public virtual void OnEnter()
        {
            _fsm.Handler.KillAll();
        }
        
        public virtual void OnUpdate()     { }
        public virtual void OnFixedUpdate() { }
        public virtual void OnExit()       { }
    }
}