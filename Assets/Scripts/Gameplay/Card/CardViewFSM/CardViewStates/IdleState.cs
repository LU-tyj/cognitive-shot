using UnityEngine.EventSystems;

namespace Gameplay.Card.FSM
{
    public class IdleState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetIdle();
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (Owner.IsPlayable)
                Owner.IsSelected = true;
        }
    }
}