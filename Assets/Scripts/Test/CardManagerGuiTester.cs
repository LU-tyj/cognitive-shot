using Data.Card;
using Gameplay.Card.Zones;
using Managers;
using UnityEngine;

namespace Test
{
    /// <summary>
    /// CardManager 的 IMGUI 调试面板：挂在任意 GameObject 上即可，无需按钮接线。
    /// 开始时向牌库注入 Inject Count 张 Deck Card（相同卡）。
    /// </summary>
    public class CardManagerGuiTester : MonoBehaviour
    {
        [SerializeField] private CardDataSo _deckCard;
        [SerializeField] private int _injectCount = 15;

        private Rect _panelRect = new Rect(630, 10, 260, 300);

        private void Start()
        {
            if (_deckCard == null)
            {
                Debug.LogError("[CardManagerGuiTester] Deck Card 未配置，无法注入牌库", this);
                return;
            }
            if (CardManager.Instance == null)
            {
                Debug.LogError("[CardManagerGuiTester] 场景中未找到 CardManager，无法注入牌库", this);
                return;
            }

            InjectCards();
        }

        private void OnGUI()
        {
            _panelRect = GUILayout.Window(2, _panelRect, DrawCardPanel, "卡牌管理");
        }

        private void DrawCardPanel(int windowId)
        {
            var manager = CardManager.Instance;
            var battleManager = BattleManager.Instance;

            GUILayout.BeginVertical();

            // ── 状态 ──
            GUILayout.Label("── 状态 ──");
            if (manager == null)
            {
                GUILayout.Label("CardManager 未找到（持久场景未加载？）");
            }
            else
            {
                GUILayout.Label($"牌库 {manager.DeckCount} | 手牌 {manager.HandCount}/{manager.MaxHandSize}");
                GUILayout.Label($"弃牌 {manager.DiscardCount} | 已打出 {manager.PlayedCount}");
                if (battleManager == null)
                    GUILayout.Label("余烬 —（BattleManager 未加载，余烬不可用）");
                else
                    GUILayout.Label($"余烬 {battleManager.Ember}（取回需 {battleManager.RetrieveCost}）");
            }

            GUILayout.Space(8);

            if (manager != null)
            {
                // ── 牌库 ──
                GUILayout.Label("── 牌库 ──");
                var oldBg = GUI.backgroundColor;
                GUI.backgroundColor = Color.cyan;
                if (GUILayout.Button($"注入 {_injectCount} 张", GUILayout.Height(24)))
                    InjectCards();
                GUI.backgroundColor = oldBg;
                if (GUILayout.Button("InitBattle（回洗+抽 5）", GUILayout.Height(24)))
                    manager.InitBattle();
                if (GUILayout.Button("抽牌", GUILayout.Height(24)))
                    manager.DrawCard();
                if (GUILayout.Button("得子弹", GUILayout.Height(24)))
                    manager.GainBullet();

                GUILayout.Space(6);

                // ── 手牌 / 弃牌堆 ──
                GUILayout.Label("── 手牌 / 弃牌堆 ──");
                GUI.backgroundColor = Color.green;
                if (GUILayout.Button("消耗手牌第一张", GUILayout.Height(24)))
                    ConsumeFirstCard();
                if (GUILayout.Button("打出手牌第一张", GUILayout.Height(24)))
                    PlayFirstCard();
                GUI.backgroundColor = oldBg;
                if (GUILayout.Button("刷新可打状态", GUILayout.Height(24)))
                    RefreshPlayable();
                GUI.backgroundColor = Color.magenta;
                if (GUILayout.Button("取回弃牌堆第一张", GUILayout.Height(24)))
                    RetrieveFirstDiscardCard();
                GUI.backgroundColor = oldBg;
            }

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private void InjectCards()
        {
            var manager = CardManager.Instance;
            if (manager == null || _deckCard == null) return;

            for (int i = 0; i < _injectCount; i++)
                manager.AddCardToDeck(_deckCard);
            Debug.Log($"[CardManagerGuiTester] 已向牌库注入 {_injectCount} 张 {_deckCard.CardName}（牌库 {manager.DeckCount} 张）");
        }

        private void ConsumeFirstCard()
        {
            var manager = CardManager.Instance;
            if (manager == null || manager.HandCount == 0)
            {
                Debug.LogWarning("[CardManagerGuiTester] 手牌为空，无法消耗");
                return;
            }

            manager.ConsumeCards(new[] { manager.HandModels[0].CardId });
        }

        private void RefreshPlayable()
        {
            var handView = FindFirstObjectByType<HandView>();
            if (handView == null)
            {
                Debug.LogWarning("[CardManagerGuiTester] 场景中未找到 HandView，无法刷新可打状态");
                return;
            }

            handView.RefreshPlayable();
            Debug.Log($"[CardManagerGuiTester] 手动刷新可打状态完成（手牌 {CardManager.Instance?.HandCount ?? 0} 张）");
        }

        private void PlayFirstCard()
        {
            var manager = CardManager.Instance;
            if (manager == null || manager.HandCount == 0)
            {
                Debug.LogWarning("[CardManagerGuiTester] 手牌为空，无法打出");
                return;
            }

            manager.PlayCard(manager.HandModels[0].CardId);
        }

        private void RetrieveFirstDiscardCard()
        {
            var battleManager = BattleManager.Instance;
            var manager = CardManager.Instance;
            if (battleManager == null || manager == null || manager.DiscardCount == 0)
            {
                Debug.LogWarning("[CardManagerGuiTester] 弃牌堆为空或 BattleManager 不存在，无法取回");
                return;
            }

            battleManager.TryRetrieveCard(manager.DiscardModels[0].CardId);
        }
    }
}
