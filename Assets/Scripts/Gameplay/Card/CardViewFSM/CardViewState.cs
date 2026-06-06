using Utils.StateMachine;

namespace Gameplay.Card.FSM
{
    public class CardViewState : IState
    {
        protected CardView Owner { get; set; }

        public void Init(CardView owner)
        {
            Owner = owner;
        }
        
        public virtual void OnEnter()
        {
            Owner.KillAll();
        }

        public virtual void OnExit()
        {
            
        }

        public virtual void OnUpdate()
        {
            
        }

        public virtual void OnFixedUpdate()
        {
           
        }
    }
}