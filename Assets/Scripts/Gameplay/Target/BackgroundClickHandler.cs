using UnityEngine;
using UnityEngine.EventSystems;

namespace Gameplay.Target
{
    public class BackgroundClickHandler : MonoBehaviour, IPointerClickHandler
    {
        public void OnPointerClick(PointerEventData eventData)
        {
            // TODO: TargetSelector.Instance?.Cancel()
        }
    }
}
