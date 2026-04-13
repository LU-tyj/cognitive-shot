using UnityEngine;

namespace UI
{
    public class ChoosingState : BaseCardViewState
    {
        public ChoosingState(CardViewFSM fsm) : base(fsm)
        {
        }

        public override void OnEnter()
        {
            base.OnEnter();
            
            _fsm.Handler.ScaleTo(new Vector3(1.15f, 1.15f, 1f), 0.2f);
            _fsm.Handler.MoveTo(_fsm.View.OriginalPosition + Vector3.up * 0.2f, 0.2f);
            _fsm.Handler.RotateTo(Vector3.zero, 0.2f);
            _fsm.View.SetSortingOrder(99);
        }
    }
}