using UnityEngine;
using UnityEngine.EventSystems;
using System;


namespace _Util.Input
{
    public class CardViewInput : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public event Action PointerEnter;
        public event Action PointerExit;
        public event Action Click;
        public event Action BeginDrag;
        public event Action Drag;
        public event Action EndDrag;

        public void OnPointerEnter(PointerEventData e) => PointerEnter?.Invoke();
        public void OnPointerExit(PointerEventData e) => PointerExit?.Invoke();
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left)
                Click?.Invoke();
        }
        public void OnBeginDrag(PointerEventData e) => BeginDrag?.Invoke();
        public void OnDrag(PointerEventData e) => Drag?.Invoke();
        public void OnEndDrag(PointerEventData e) => EndDrag?.Invoke();
    }
}