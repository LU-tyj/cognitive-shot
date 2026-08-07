using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Gameplay.Target;
using Utils.EventBus;

namespace Gameplay.BattleField.Node
{
    public class NodeView : MonoBehaviour, ITargetView,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        [Header("3-Layer Images")]
        [SerializeField] private Image _baseImage;
        [SerializeField] private Image _coreIconImage;
        [SerializeField] private Image _overlayImage;

        [Header("Base Colors")]
        [SerializeField] private Color _undetectedColor = Color.white;
        [SerializeField] private Color _detectedColor = new Color(0.9f, 0.9f, 0.8f);
        [SerializeField] private Color _destroyedColor = new Color(0.5f, 0.2f, 0.2f);

        [Header("Highlight Colors")]
        [SerializeField] private Color _validHighlightColor = Color.green;
        [SerializeField] private Color _focusedHighlightColor = Color.yellow;
        [SerializeField] private Color _groupOutlineColor = Color.yellow;

        [Header("Icon Sprites")]
        [SerializeField] private Sprite _coreSprite;
        [SerializeField] private Sprite _destroyedSprite;

        public NodeModel Model { get; set; }
        private int _viewingPlayerId;
        public void SetViewingPlayerId(int id) => _viewingPlayerId = id;

        private HighlightState _currentHighlightState = HighlightState.None;
        private bool _showGroupOutline;

        public void SetSize(float size)
        {
            var rt = transform as RectTransform;
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size);
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size);
        }

        #region Unity Lifecycle
        private void Start()
        {
            _overlayImage.gameObject.SetActive(false);
            _coreIconImage.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            TargetSelector.Instance?.RegisterView(Model.NodeId, this);
        }

        private void OnDisable()
        {
            TargetSelector.Instance?.UnregisterView(Model.NodeId);
        }
        #endregion

        #region IPointer handlers
        public void OnPointerEnter(PointerEventData e)
        {
            TargetSelector.Instance?.OnTargetHovered(Model.NodeId);
        }

        public void OnPointerExit(PointerEventData e)
        {
            TargetSelector.Instance?.OnTargetExited(Model.NodeId);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            EventBus<NodeClickedEvent>.Publish(new NodeClickedEvent { NodeId = Model.NodeId });
            TargetSelector.Instance?.OnTargetClicked(Model.NodeId);
        }

        public void SetInteractable(bool interactable)
        {
            GetComponent<Image>().raycastTarget = interactable;
        }
        #endregion

        #region ITargetView — priority-based highlight
        public void SetHighlight(HighlightState state)
        {
            _currentHighlightState = state;
            ApplyHighlightColor();
        }

        public void ShowGroupOutline(bool show)
        {
            _showGroupOutline = show;
            ApplyHighlightColor();
        }

        private void ApplyHighlightColor()
        {
            if (_currentHighlightState == HighlightState.Focused)
                _baseImage.color = _focusedHighlightColor;
            else if (_currentHighlightState == HighlightState.Valid)
                _baseImage.color = _validHighlightColor;
            else if (_showGroupOutline)
                _baseImage.color = _groupOutlineColor;
            else
                ApplyBaseColor();
        }

        private void ApplyBaseColor()
        {
            if (Model.IsDestroyed)
                _baseImage.color = _destroyedColor;
            else if (Model.InfoState == InfoState.Detected)
                _baseImage.color = _detectedColor;
            else
                _baseImage.color = _undetectedColor;
        }
        #endregion

        #region Overlay image — simple setter, all logic lives in BattleFieldView
        /// <summary>
        /// Set the 3rd-layer overlay image. Pass null sprite to hide.
        /// All overlay priority logic is handled by BattleFieldView.
        /// </summary>
        public void SetOverlayImage(Sprite sprite, Color color)
        {
            if (sprite == null)
            {
                _overlayImage.gameObject.SetActive(false);
                return;
            }
            _overlayImage.sprite = sprite;
            _overlayImage.color = color;
            _overlayImage.gameObject.SetActive(true);
        }
        #endregion

        #region Visual refresh
        public void RefreshVisuals()
        {
            if (Model.IsDestroyed)
            {
                _coreIconImage.gameObject.SetActive(false);
            }
            else
            {
                bool showCore = false;
                foreach (var core in Model.Cores)
                {
                    if (core.OwnerPlayerId == _viewingPlayerId && core.IsReal)
                    {
                        showCore = true;
                        break;
                    }
                }
                if (showCore)
                {
                    _coreIconImage.sprite = _coreSprite;
                    _coreIconImage.gameObject.SetActive(true);
                }
                else
                {
                    _coreIconImage.gameObject.SetActive(false);
                }
            }

            ApplyHighlightColor();
        }
        #endregion
    }
}
