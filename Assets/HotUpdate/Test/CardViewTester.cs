using Gameplay.Card.Zones;
using Managers;
using UnityEngine;

namespace Test
{
    /// <summary>
    /// CardManager debug 入口。按钮 onClick 绑定各方法，卡牌视图由 HandView 事件化 diff 自动创建。
    /// </summary>
    public class CardViewTester : MonoBehaviour
    {
        public void DrawCard()
        {
            CardManager.Instance?.DrawCard();
        }

        public void GainBullet()
        {
            CardManager.Instance?.GainBullet();
        }

        public void ConsumeFirstCard()
        {
            var manager = CardManager.Instance;
            if (manager == null || manager.HandCount == 0)
            {
                Debug.LogWarning("[CardViewTester] Hand is empty, cannot consume");
                return;
            }

            manager.ConsumeCards(new[] { manager.HandModels[0].CardId });
        }

        public void RefreshPlayable()
        {
            var handView = FindFirstObjectByType<HandView>();
            if (handView == null)
            {
                Debug.LogWarning("[CardViewTester] HandView not found in scene, cannot refresh playable state");
                return;
            }

            handView.RefreshPlayable();
            Debug.Log($"[CardViewTester] Manual playable refresh done (hand {CardManager.Instance?.HandCount ?? 0} cards)");
        }

        public void PlayFirstCard()
        {
            var manager = CardManager.Instance;
            if (manager == null || manager.HandCount == 0)
            {
                Debug.LogWarning("[CardViewTester] Hand is empty, cannot play");
                return;
            }

            manager.PlayCard(manager.HandModels[0].CardId);
        }

        public void RetrieveFirstDiscardCard()
        {
            var battleManager = BattleManager.Instance;
            var manager = CardManager.Instance;
            if (battleManager == null || manager == null || manager.DiscardCount == 0)
            {
                Debug.LogWarning("[CardViewTester] Discard pile is empty or BattleManager missing, cannot retrieve");
                return;
            }

            battleManager.TryRetrieveCard(manager.DiscardModels[0].CardId);
        }
    }
}
