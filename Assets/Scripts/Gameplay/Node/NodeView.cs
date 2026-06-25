using UnityEngine;
using UnityEngine.EventSystems;
using Gameplay.Target;

namespace Gameplay.Node
{
    public class NodeView : MonoBehaviour, ITargetView,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        [SerializeField] private int _entityId;
        [SerializeField] private SpriteRenderer _sr;

        private void OnEnable()
        {
            // TODO: TargetSelector.Instance?.RegisterView(_entityId, this)
            TargetSelector.Instance?.RegisterView(_entityId, this);
        }

        private void OnDisable()
        {
            // TODO: TargetSelector.Instance?.UnregisterView(_entityId)
            TargetSelector.Instance?.UnregisterView(_entityId);
        }

        public void OnPointerEnter(PointerEventData e)
        {
            // TODO: TargetSelector.Instance.OnTargetHovered(_entityId)
            TargetSelector.Instance.OnTargetHovered(_entityId);
        }

        public void OnPointerExit(PointerEventData e)
        {
            // TODO: TargetSelector.Instance.OnTargetExited(_entityId)
            TargetSelector.Instance.OnTargetExited(_entityId);
        }

        public void OnPointerClick(PointerEventData e)
        {
            // TODO: TargetSelector.Instance.OnTargetClicked(_entityId)
            TargetSelector.Instance.OnTargetClicked(_entityId);
        }

        public void SetHighlight(HighlightState state)
        {
            // TODO: 根据 state 改 _sr.color（None=white, Valid=green, Focused=yellow）
            switch (state)
            {
                case HighlightState.None:
                    _sr.color = Color.white;
                    break;
                case HighlightState.Valid:
                    _sr.color = Color.green;
                    break;
                case HighlightState.Focused:
                    _sr.color = Color.yellow;
                    break;
                default:
                    _sr.color = Color.white;
                    break;
            }
        }
    }
}
