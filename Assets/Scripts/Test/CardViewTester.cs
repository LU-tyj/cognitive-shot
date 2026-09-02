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
                Debug.LogWarning("[CardViewTester] 手牌为空，无法消耗");
                return;
            }

            manager.ConsumeCards(new[] { manager.HandModels[0].CardId });
        }

        public void RefreshPlayable()
        {
            var handView = FindFirstObjectByType<HandView>();
            if (handView == null)
            {
                Debug.LogWarning("[CardViewTester] 场景中未找到 HandView，无法刷新可打状态");
                return;
            }

            handView.RefreshPlayable();
            Debug.Log($"[CardViewTester] 手动刷新可打状态完成（手牌 {CardManager.Instance?.HandCount ?? 0} 张）");
        }

        public void PlayFirstCard()
        {
            var manager = CardManager.Instance;
            if (manager == null || manager.HandCount == 0)
            {
                Debug.LogWarning("[CardViewTester] 手牌为空，无法打出");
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
                Debug.LogWarning("[CardViewTester] 弃牌堆为空或 BattleManager 不存在，无法取回");
                return;
            }

            battleManager.TryRetrieveCard(manager.DiscardModels[0].CardId);
        }
    }
}
