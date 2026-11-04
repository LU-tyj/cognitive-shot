using UnityEngine.EventSystems;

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

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (Owner.IsPlayable)
                Owner.IsSelected = true;
        }
    }
}