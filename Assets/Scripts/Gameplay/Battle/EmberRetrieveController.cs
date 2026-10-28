using Gameplay.Card.CardUIShowPanel;
using Managers;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Utils.EventBus;

namespace Gameplay.Battle
{
    /// <summary>余烬取回入口：按钮门控、复用选牌弹层和取消。区域转移与扣费仍由 BattleManager 完成。</summary>
    public class EmberRetrieveController : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Button _button;
        [SerializeField] private CardUIShowPanelController _panelPrefab;
        [SerializeField] private Canvas _canvas;
        [SerializeField] private TMP_Text _emberText;

        private CardUIShowPanelController _panel;
        private GameObject _modalRoot;
        private EventBinding<CardZoneChangedEvent> _onZoneChanged;
        private EventBinding<PlayerTurnEndedEvent> _onTurnEnded;
        private bool _isOpen;
        private bool _isRetrieving;
        private bool _cardsDirty;

        public bool IsOpen => _isOpen;

        private void Awake()
        {
            if (_button == null) _button = GetComponent<UnityEngine.UI.Button>();
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
            _onZoneChanged = new EventBinding<CardZoneChangedEvent>(_ => _cardsDirty = true);
            _onTurnEnded = new EventBinding<PlayerTurnEndedEvent>(_ => ClosePanel());
        }

        private void OnEnable()
        {
            if (_button != null) _button.onClick.AddListener(OpenPanel);
            EventBus<CardZoneChangedEvent>.Subscribe(_onZoneChanged);
            EventBus<PlayerTurnEndedEvent>.Subscribe(_onTurnEnded);
            RefreshButton();
        }

        private void OnDisable()
        {
            if (_button != null) _button.onClick.RemoveListener(OpenPanel);
            EventBus<CardZoneChangedEvent>.Unsubscribe(_onZoneChanged);
            EventBus<PlayerTurnEndedEvent>.Unsubscribe(_onTurnEnded);
            ClosePanel();
            if (_button != null) _button.interactable = false;
        }

        private void OnDestroy()
        {
            if (_panel != null) _panel.Closed -= OnPanelClosed;
            if (_modalRoot != null) Destroy(_modalRoot);
        }

        private void Update()
        {
            if (_isOpen && !_isRetrieving)
            {
                if (_panel == null || !_panel.IsOpen || BattleManager.Instance?.CanRetrieveCards != true ||
                    Mouse.current?.rightButton.wasPressedThisFrame == true)
                {
                    ClosePanel();
                }
                else if (_cardsDirty)
                {
                    _cardsDirty = false;
                    _panel.Open(CardManager.Instance.DiscardModels, OnCardSelected);
                }
            }
            RefreshButton();
        }

        /// <summary>默认自动监听配置的按钮，也可供外部调用。打开时不支付余烬。</summary>
        public void OpenPanel()
        {
            if (!isActiveAndEnabled || _isOpen || BattleManager.Instance?.CanRetrieveCards != true) return;
            if (!EnsurePanel()) return;

            _isOpen = true;
            _cardsDirty = false;
            PlaceModalOnTop();
            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            _panel.Open(CardManager.Instance.DiscardModels, OnCardSelected);
            if (!_panel.IsOpen) ClosePanel();
            RefreshButton();
        }

        public void ClosePanel()
        {
            _isOpen = false;
            _cardsDirty = false;
            if (_panel != null) _panel.Close();
            if (_modalRoot != null) _modalRoot.SetActive(false);
            RefreshButton();
        }

        private void OnCardSelected(int cardId)
        {
            if (!_isOpen || _isRetrieving) return;
            var battle = BattleManager.Instance;
            if (battle == null || !battle.CanRetrieveCards)
            {
                ClosePanel();
                return;
            }

            _isRetrieving = true;
            try
            {
                if (battle.TryRetrieveCard(cardId)) ClosePanel();
                else _cardsDirty = true;
            }
            finally { _isRetrieving = false; }
        }

        private void OnPanelClosed()
        {
            _isOpen = false;
            _cardsDirty = false;
            if (_modalRoot != null) _modalRoot.SetActive(false);
            RefreshButton();
        }

        private void RefreshButton()
        {
            var battle = BattleManager.Instance;
            if (_button != null)
                _button.interactable = isActiveAndEnabled && !_isOpen && _panelPrefab != null &&
                    _canvas != null && battle?.CanRetrieveCards == true;
            if (_emberText != null)
                _emberText.text = $"Ember {battle?.Ember ?? 0} / {battle?.RetrieveCost ?? EmberManager.DefaultRetrieveCost}";
        }

        private bool EnsurePanel()
        {
            if (_panel != null) return true;
            if (_panelPrefab == null || _canvas == null)
            {
                Debug.LogError("[EmberRetrieveController] Please configure ShowCardPanel Prefab and Canvas", this);
                return false;
            }

            _modalRoot = new GameObject("EmberRetrieveModal", typeof(RectTransform), typeof(Canvas),
                typeof(UnityEngine.UI.GraphicRaycaster), typeof(UnityEngine.UI.Image));
            var rect = _modalRoot.GetComponent<RectTransform>();
            rect.SetParent(_canvas.rootCanvas.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var overlayCanvas = _modalRoot.GetComponent<Canvas>();
            overlayCanvas.overrideSorting = true;
            var background = _modalRoot.GetComponent<UnityEngine.UI.Image>();
            background.color = new Color(0f, 0f, 0f, 0.65f);
            background.raycastTarget = true;

            _panel = Instantiate(_panelPrefab, rect);
            _panel.Close();
            _panel.Closed += OnPanelClosed;
            _modalRoot.SetActive(false);
            return true;
        }

        private void PlaceModalOnTop()
        {
            // 卡牌悬停有独立排序提升，不能仅依据按钮所在的低层 Canvas。
            Canvas topCanvas = _canvas.rootCanvas;
            foreach (var candidate in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (candidate.transform.IsChildOf(_modalRoot.transform) ||
                    candidate.targetDisplay != _canvas.targetDisplay ||
                    (!candidate.isRootCanvas && !candidate.overrideSorting)) continue;
                int candidateLayer = SortingLayer.GetLayerValueFromID(candidate.sortingLayerID);
                int topLayer = SortingLayer.GetLayerValueFromID(topCanvas.sortingLayerID);
                if (candidateLayer > topLayer ||
                    (candidateLayer == topLayer && candidate.sortingOrder > topCanvas.sortingOrder))
                    topCanvas = candidate;
            }

            _modalRoot.transform.SetParent(topCanvas.rootCanvas.transform, false);
            _modalRoot.layer = topCanvas.gameObject.layer;
            var overlayCanvas = _modalRoot.GetComponent<Canvas>();
            overlayCanvas.sortingLayerID = topCanvas.sortingLayerID;
            overlayCanvas.sortingOrder = Mathf.Min(short.MaxValue, topCanvas.sortingOrder + 1);
        }
    }
}
