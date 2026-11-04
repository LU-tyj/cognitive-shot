using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Gameplay.Target;
using Utils.EventBus;
using DG.Tweening;

namespace Gameplay.Data.Node
{
    public class NodeView : MonoBehaviour, ITargetView, IPointerClickHandler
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
        [SerializeField] private Color _selectedColor = new Color(1f, 0.65f, 0.2f);
        [SerializeField] private Color _focusedHighlightColor = Color.yellow;
        [SerializeField] private Color _groupOutlineColor = Color.yellow;
        [SerializeField] private Color _dimmedColor = new Color(0.55f, 0.55f, 0.6f);

        [Header("Icon Sprites")]
        [SerializeField] private Sprite _coreSprite;
        [SerializeField] private Sprite _destroyedSprite;

        public NodeModel Model { get; set; }
        private int _viewingPlayerId;
        public void SetViewingPlayerId(int id) => _viewingPlayerId = id;

        private InteractState _interactState = InteractState.Normal;
        private TargetingSessionContext _context;
        private bool _focused;
        private bool _showGroupOutline;
        private Color? _intentTint;
        
        private Tween _shakeTween;

        public void SetSize(float size)
        {
            var rt = transform as RectTransform;
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size);
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size);
        }

        private void Start()
        {
            _overlayImage.gameObject.SetActive(false);
            _coreIconImage.gameObject.SetActive(false);

            if (_shakeTween != null)
            {
                _shakeTween.Kill();
                _shakeTween = null;
            }
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            if (_shakeTween != null)
            {
                _shakeTween.Kill();
                _shakeTween = null;
            } 
            _shakeTween = DOTween.Shake(
                () =>  transform.position,
                x => transform.position = x,
                duration: 0.2f,
                strength: 15f,
                vibrato: 15,
                randomness: 90f
                );
            
            // 点击一律发布事件：会话内由 BattleFieldTargetingAdapter 转发至 TargetSelector（合法性经 ValidIds 校验）
            EventBus<NodeClickedEvent>.Publish(new NodeClickedEvent { NodeId = Model.NodeId });
        }

        #region ITargetView
        public void SetInteractState(InteractState state)
        {
            _interactState = state;
            ApplyHighlightColor();
        }

        public void SetTargetingContext(TargetingSessionContext context)
        {
            _context = context;
            if (context == null)
                _focused = false;
            ApplyHighlightColor();
        }
        #endregion

        /// <summary>悬停视觉（战场侧悬停由 BattleFieldView 轮询驱动，不经指针事件）。</summary>
        public void SetFocused(bool focused)
        {
            if (_focused == focused) return;
            _focused = focused;
            ApplyHighlightColor();
        }

        public void ShowGroupOutline(bool show)
        {
            _showGroupOutline = show;
            ApplyHighlightColor();
        }

        /// <summary>敌人意图着色（揭示时短暂变色 / 悬浮意图显示时重显）。null 恢复常规着色。</summary>
        public void SetIntentTint(Color? tint)
        {
            _intentTint = tint;
            ApplyHighlightColor();
        }

        private void ApplyHighlightColor()
        {
            if (_interactState == InteractState.Dimmed)
                _baseImage.color = _dimmedColor;
            // 已选中：优先级高于 Focused，悬浮不覆盖选中色
            else if (_context != null && _context.SelectedIds.Contains(Model.NodeId))
                _baseImage.color = _selectedColor;
            // 敌人意图着色：让位于目标选择会话的交互态，高于 Focused 等瞬态预览
            else if (_intentTint.HasValue)
                _baseImage.color = _intentTint.Value;
            else if (_focused)
                _baseImage.color = _focusedHighlightColor;
            else if (_interactState == InteractState.Highlighted)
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
    }
}
