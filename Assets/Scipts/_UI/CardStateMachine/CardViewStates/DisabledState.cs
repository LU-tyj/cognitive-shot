using _Gameplay.StateMachine;
using DG.Tweening;
using UnityEngine;

namespace UI
{
    public class DisabledState : BaseCardViewState
    {
        public DisabledState(CardViewFSM fsm) : base(fsm)
        {
        }

        public override void OnEnter()
        {
            base.OnEnter();
            
            _fsm.Handler.ScaleTo(Vector3.one, 0.2f, Ease.OutQuart);
            _fsm.Handler.MoveTo(_fsm.View.OriginalPosition, 0.2f, Ease.OutQuart);
            _fsm.Handler.RotateTo(_fsm.View.OriginalRotation, 0.2f, Ease.OutQuart);
            _fsm.View.SetGrayScale(true);
            _fsm.View.SetSortingOrder(_fsm.View.BaseSortingOrder);
        }

        public override void OnUpdate()      { }
        public  override void OnFixedUpdate() { }

        public override void OnExit()
        {
            _fsm.View.SetGrayScale(false);
        }
    }
}