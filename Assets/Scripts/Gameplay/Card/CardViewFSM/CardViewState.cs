using UnityEngine;
using UnityEngine.EventSystems;
using Utils.StateMachine;

namespace Gameplay.Card.FSM
{
    public class CardViewState : IState
    {
        protected CardViewController Owner { get; set; }

        public void Init(CardViewController owner)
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

        public virtual void OnPointerClick(PointerEventData eventData)
        {
            
        }
    }
}