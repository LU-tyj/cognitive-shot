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

        private void Awake()
        {
            _model = new CardUIShowPanelModel();
            _model.CardsChanged += OnCardsChanged;
        }

        private void OnDestroy()
        {
            _model.CardsChanged -= OnCardsChanged;
        }

        private void OnCardsChanged()
        {
            if (_view == null)
            {
                Debug.LogError("[CardUIShowPanelController] 未配置 _view，无法刷新卡牌格", this);
                return;
            }

            _view.ShowCards(_model.Cards);
        }

        /// <summary>打开面板：激活视觉根 → 写入快照 → （CardsChanged）→ 视图重建。</summary>
        public void Open(IReadOnlyList<CardModel> cards)
        {
            if (_visualRoot == null)
            {
                Debug.LogError("[CardUIShowPanelController] 未配置 _visualRoot", this);
                return;
            }

            _visualRoot.SetActive(true);
            _model.SetCards(cards);
        }

        /// <summary>关闭面板：回收卡牌格 → 隐藏视觉根。由外部按钮调用。</summary>
        public void Close()
        {
            if (_view != null)
                _view.Clear();
            if (_visualRoot != null)
                _visualRoot.SetActive(false);
        }
    }
}
