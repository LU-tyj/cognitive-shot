using Data.Card;
using Gameplay.Card.CardUIShowPanel;
using Managers;
using UnityEngine;

namespace Test
{
    /// <summary>
    /// 卡牌展示面板测试入口：Button.onClick 只能绑定无参方法，
    /// 由本类包装 CardUIShowPanelController.Open(list) / Close() 供按钮接线。
    /// </summary>
    public class CardUIShowPanelTester : MonoBehaviour
    {
        [SerializeField] private CardUIShowPanelController _panelController;
        [SerializeField] private CardDataSo _injectCard;
        [SerializeField] private int _injectCount = 15;

        private CardUIShowPanelController Controller
        {
            get
            {
                if (_panelController == null)
                    _panelController = FindFirstObjectByType<CardUIShowPanelController>();
                return _panelController;
            }
        }

        /// <summary>测试场景无按钮入口：等待牌库异步初始化，再自动打开面板。</summary>
        private System.Collections.IEnumerator Start()
        {
            while (CardManager.Instance != null && !CardManager.Instance.IsInitializationComplete)
                yield return null;
            if (CardManager.Instance != null && CardManager.Instance.IsReady) OpenPanel();
        }

        /// <summary>按钮：打开面板（数据源 = CardManager 全量非瞬态卡牌）。</summary>
        public void OpenPanel()
        {
            var controller = Controller;
            var manager = CardManager.Instance;
            if (controller == null)
            {
                Debug.LogError("[CardUIShowPanelTester] CardUIShowPanelController not found in scene, cannot open panel", this);
                return;
            }
            if (manager == null)
            {
                Debug.LogError("[CardUIShowPanelTester] CardManager not found in scene, cannot open panel", this);
                return;
            }

            controller.Open(manager.GetAllOwnedCards());
        }

        /// <summary>按钮：关闭面板。</summary>
        public void ClosePanel()
        {
            var controller = Controller;
            if (controller == null)
            {
                Debug.LogError("[CardUIShowPanelTester] CardUIShowPanelController not found in scene, cannot close panel", this);
                return;
            }

            controller.Close();
        }

        /// <summary>按钮：注入测试卡（入牌库堆底，面板展示列表包含牌库）。</summary>
        public void InjectCards()
        {
            var manager = CardManager.Instance;
            if (manager == null || _injectCard == null)
            {
                Debug.LogError("[CardUIShowPanelTester] CardManager or inject card not configured, cannot inject", this);
                return;
            }
            if (_injectCard.IsTransient)
                Debug.LogWarning("[CardUIShowPanelTester] Injected card is transient; the panel filters it out, use a non-transient card instead", this);

            for (int i = 0; i < _injectCount; i++)
                manager.AddCardToDeck(_injectCard);
            Debug.Log($"[CardUIShowPanelTester] Injected {_injectCount}x {_injectCard.CardName} (deck {manager.DeckCount} cards)");
        }
    }
}
