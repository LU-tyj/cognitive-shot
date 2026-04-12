using _Gameplay.StateMachine;
using DG.Tweening;
using UnityEngine;

namespace UI
{
    public class IdleState : IState
    {
        private readonly CardViewFSM _fsm;
        public IdleState(CardViewFSM fsm) => _fsm = fsm;

        public void OnEnter()
        {
            _fsm.Handler.KillAll();
            _fsm.Handler.ScaleTo(Vector3.one, 0.2f, Ease.OutBack);
            _fsm.Handler.MoveTo(_fsm.View.OriginalPosition, 0.2f, Ease.OutQuart);
            _fsm.Handler.RotateTo(_fsm.View.OriginalRotation, 0.2f, Ease.OutQuart);
            _fsm.View.SetSortingOrder(_fsm.View.BaseSortingOrder);
        }

        public void OnUpdate()      { }
        public void OnFixedUpdate() { }
        public void OnExit()        { }
    }
}