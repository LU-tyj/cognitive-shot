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

        /// <summary>测试场景无按钮入口：进入 Play 自动打开面板（所有 Awake 已执行，牌库已就绪）。</summary>
        private void Start()
        {
            OpenPanel();
        }

        /// <summary>按钮：打开面板（数据源 = CardManager 全量非瞬态卡牌）。</summary>
        public void OpenPanel()
        {
            var controller = Controller;
            var manager = CardManager.Instance;
            if (controller == null)
            {
                Debug.LogError("[CardUIShowPanelTester] 场景中未找到 CardUIShowPanelController，无法打开面板", this);
                return;
            }
            if (manager == null)
            {
                Debug.LogError("[CardUIShowPanelTester] 场景中未找到 CardManager，无法打开面板", this);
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
                Debug.LogError("[CardUIShowPanelTester] 场景中未找到 CardUIShowPanelController，无法关闭面板", this);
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
                Debug.LogError("[CardUIShowPanelTester] CardManager 或注入卡未配置，无法注入", this);
                return;
            }
            if (_injectCard.IsTransient)
                Debug.LogWarning("[CardUIShowPanelTester] 注入卡为瞬态卡，面板展示会被过滤，建议改用非瞬态卡", this);

            for (int i = 0; i < _injectCount; i++)
                manager.AddCardToDeck(_injectCard);
            Debug.Log($"[CardUIShowPanelTester] 已注入 {_injectCount} 张 {_injectCard.CardName}（牌库 {manager.DeckCount} 张）");
        }
    }
}
