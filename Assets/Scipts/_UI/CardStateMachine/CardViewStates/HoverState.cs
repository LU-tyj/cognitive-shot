using UnityEngine;

namespace UI
{
    public class HoverState : BaseCardViewState
    {
        public HoverState(CardViewFSM fsm) : base(fsm)
        {
        }

        public override void OnEnter()
        {
            base.OnEnter();
            _fsm.Handler.SetOperating(true);
            _fsm.Handler.ScaleTo(new Vector3(1.25f, 1.25f, 1f), 0.15f);
            Vector3 hoverPos = _fsm.View.OriginalPosition + Vector3.up * 0.4f;
            _fsm.Handler.MoveTo(hoverPos, 0.15f);
            _fsm.View.SetSortingOrder(99);
        }

        public override void OnUpdate()      { }
        public override void OnFixedUpdate() { }

        public override void OnExit()
        {
            _fsm.Handler.SetOperating(false);
        }
    }
}