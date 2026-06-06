namespace Gameplay.Card.FSM
{
    public class DragState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetDrag();
        }

        public override void OnExit()
        {
            base.OnExit();
            Owner.ClearDrag();
        }

        public override void OnUpdate()
        {
            base.OnUpdate();
            Owner.FollowMouse();
        }
    }
}