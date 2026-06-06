namespace Gameplay.Card.FSM
{
    public class HoverState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetHover();
        }


        public override void OnExit()
        {
            base.OnExit();
            Owner.ClearHover();
        }
    }
}