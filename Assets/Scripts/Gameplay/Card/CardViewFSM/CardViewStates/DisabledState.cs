namespace Gameplay.Card.FSM
{
    public class DisabledState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetDisabled();
        }

        public override void OnExit()
        {
            base.OnExit();
            Owner.ClearDisabled();
        }
    }
}