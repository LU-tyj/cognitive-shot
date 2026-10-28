using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Card.CardUIShowPanel
{
    /// <summary>
    /// 卡牌展示面板视图：池化 + 网格展示。不读游戏状态、不订阅事件、不处理输入，
    /// 所有行为由 CardUIShowPanelController 驱动。
    /// </summary>
    public class CardUIShowPanelView : MonoBehaviour
    {
        [SerializeField] private ScrollRect _scrollRect;
        [SerializeField] private RectTransform _content;
        [SerializeField] private GridLayoutGroup _grid;
        [SerializeField] private CardUIView _cardPrefab;

        private CardUIViewPool _pool;
        private readonly List<CardUIView> _activeViews = new();

        private void Awake()
        {
            if (_scrollRect == null) Debug.LogError("[CardUIShowPanelView] _scrollRect not configured", this);
            if (_content == null) Debug.LogError("[CardUIShowPanelView] _content not configured", this);
            if (_grid == null) Debug.LogError("[CardUIShowPanelView] _grid not configured", this);
            if (_cardPrefab == null)
            {
                Debug.LogError("[CardUIShowPanelView] _cardPrefab not configured, cannot create card slots", this);
                return;
            }

            _pool = new CardUIViewPool(_cardPrefab, initialCapacity: 0, _content);
        }

        /// <summary>
        /// 按传入列表重建网格：回收多余格 → 复用/新取逐格绑定 → 同帧重建布局 → 滚动归顶。
        /// </summary>
        public void ShowCards(IReadOnlyList<CardModel> cards, Action<int> onCardSelected = null)
        {
            if (_pool == null) return;
            if (cards == null)
            {
                Debug.LogError("[CardUIShowPanelView] ShowCards received null");
                return;
            }

            while (_activeViews.Count > cards.Count)
            {
                var last = _activeViews[^1];
                _activeViews.RemoveAt(_activeViews.Count - 1);
                _pool.Release(last);
            }

            for (int i = 0; i < cards.Count; i++)
            {
                CardUIView view;
                if (i < _activeViews.Count)
                {
                    view = _activeViews[i];
                    view.ApplyCardData(cards[i]);
                }
                else
                {
                    view = _pool.Get(cards[i]);
                    if (view == null) continue;
                    _activeViews.Add(view);
                }
                view.SetSelectionHandler(onCardSelected);
            }

            // GridLayoutGroup + ContentSizeFitter 同帧生效，ScrollRect 立即获得新滚动范围
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            if (_scrollRect != null)
                _scrollRect.verticalNormalizedPosition = 1f;
        }

        /// <summary>全部卡牌格归还池。</summary>
        public void Clear()
        {
            if (_pool == null) return;
            foreach (var view in _activeViews)
                _pool.Release(view);
            _activeViews.Clear();
        }
    }
}
