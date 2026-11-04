using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Card.CardUIShowPanel
{
    /// <summary>
    /// 卡牌展示面板控制器：Open/Close 入口（由外部按钮调用），订阅 Model 事件驱动 View，
    /// 只切换视觉根（挂载节点自身保持激活，否则关闭后无法再次 Open）。
    /// 不判断数据来源：接收什么展示什么。
    /// </summary>
    public class CardUIShowPanelController : MonoBehaviour
    {
        [SerializeField] private CardUIShowPanelView _view;
        [SerializeField] private GameObject _visualRoot;   // BagBackground

        private CardUIShowPanelModel _model;
        private Action<int> _onCardSelected;
        private int _sessionVersion;
        private bool _isOpen;

        public bool IsOpen => _isOpen && _visualRoot != null && _visualRoot.activeInHierarchy;
        public event Action Closed;

        private void Awake()
        {
            _model = new CardUIShowPanelModel();
            _model.CardsChanged += OnCardsChanged;
        }

        private void OnDestroy()
        {
            Close();
            if (_model != null) _model.CardsChanged -= OnCardsChanged;
        }

        private void OnDisable()
        {
            if (_isOpen) Close();
        }

        private void OnCardsChanged()
        {
            if (_view == null)
            {
                Debug.LogError("[CardUIShowPanelController] _view not configured, cannot refresh card slots", this);
                return;
            }

            int version = _sessionVersion;
            Action<int> handler = _onCardSelected;
            _view.ShowCards(_model.Cards, handler == null ? null : id =>
            {
                if (IsOpen && version == _sessionVersion) handler(id);
            });
        }

        /// <summary>打开面板：激活视觉根 → 写入快照 → （CardsChanged）→ 视图重建。</summary>
        public void Open(IReadOnlyList<CardModel> cards) => Open(cards, null);

        /// <summary>选牌模式：点击只报告实例 id，具体规则由调用方处理。未传回调即只读浏览。</summary>
        public void Open(IReadOnlyList<CardModel> cards, Action<int> onCardSelected)
        {
            if (_visualRoot == null)
            {
                Debug.LogError("[CardUIShowPanelController] _visualRoot not configured", this);
                return;
            }
            if (cards == null)
            {
                Debug.LogError("[CardUIShowPanelController] Card list cannot be null", this);
                return;
            }

            _sessionVersion++;
            _onCardSelected = onCardSelected;
            _isOpen = true;
            _visualRoot.SetActive(true);
            _model.SetCards(cards);
        }

        /// <summary>关闭面板：回收卡牌格 → 隐藏视觉根。由外部按钮调用。</summary>
        public void Close()
        {
            bool wasOpen = _isOpen;
            _isOpen = false;
            _sessionVersion++;
            _onCardSelected = null;
            if (_view != null)
                _view.Clear();
            if (_visualRoot != null)
                _visualRoot.SetActive(false);
            if (wasOpen) Closed?.Invoke();
        }
    }
}
