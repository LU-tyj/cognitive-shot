namespace Gameplay.Card.FSM
{
    public class IdleState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetIdle();
        }
    }
}