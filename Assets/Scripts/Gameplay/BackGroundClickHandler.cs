using Gameplay.Target;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Gameplay
{
    public class BackGroundClickHandler : MonoBehaviour, IPointerClickHandler
    {
        public void OnPointerClick(PointerEventData eventData)
        {
            TargetSelector.Instance.Cancel();
        }
    }
}