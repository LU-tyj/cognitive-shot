using System.Collections.Generic;
using System.Linq;
using Data.Card;
using Gameplay.Card.Zones;

namespace Gameplay.Card.Cost
{
    /// <summary>
    /// 代价合法性判定（静态无状态纯函数）：整牌可打 CanPlay / 支付候选 CanCompletePayment。
    /// 规格见 Docs/architecture/card/cost-system-architecture.md。
    /// </summary>
    public static class CostSystem
    {
        // 整牌可打：手牌（排除 excludeCardId）能否凑出 cost 的弃牌组合，且 HpCost ≤ currentHp。
        public static bool CanPlay(CostData cost, IReadOnlyList<CardModel> hand,
                                   int currentHp, int excludeCardId)
        {
            if (cost == null)
                return true;
            if (cost.HpCost > currentHp)
                return false;
            if (cost.DiscardCount == 0)
                return true;
            return ExistsPaymentSet(cost, hand, System.Array.Empty<int>(), excludeCardId);
        }

        // 支付候选：在已选 selectedIds 的基础上，candidateId 是否仍属于某个合法支付集合。
        public static bool CanCompletePayment(CostData cost, IReadOnlyCollection<int> selectedIds,
                                              int candidateId, IReadOnlyList<CardModel> hand,
                                              int excludeEntityId)
        {
            if (cost == null || candidateId == excludeEntityId)
                return false;
            var forcedIds = new HashSet<int>(selectedIds) { candidateId };
            return ExistsPaymentSet(cost, hand, forcedIds, excludeEntityId);
        }

        // 存在恰好填满全部槽位的支付集合 P ⊆ 手牌 − {exclude}，且 forced ⊆ P。
        private static bool ExistsPaymentSet(CostData cost, IReadOnlyList<CardModel> hand,
                                             IReadOnlyCollection<int> forcedIds, int excludeEntityId)
        {
            var forced = new List<CardModel>();
            var pool = new List<CardModel>(hand.Count);
            foreach (var card in hand)
            {
                if (card.CardId == excludeEntityId)
                    continue;
                if (forcedIds.Contains(card.CardId))
                    forced.Add(card);
                else
                    pool.Add(card);
            }
            if (forced.Count != forcedIds.Count || forced.Count > cost.DiscardCount)
                return false;
            return SearchSlots(cost.GetGemOrder(), 0, pool, forced, new HashSet<CardModel>());
        }

        private static bool SearchSlots(List<CardSuit?> slots, int slotIndex,
                                        List<CardModel> pool, List<CardModel> remainingForced,
                                        HashSet<CardModel> usedPool)
        {
            if (slotIndex == slots.Count)
                return remainingForced.Count == 0;

            var slot = slots[slotIndex];
            for (int i = 0; i < remainingForced.Count; i++)
            {
                if (!CanFill(remainingForced[i], slot))
                    continue;
                var card = remainingForced[i];
                remainingForced.RemoveAt(i);
                if (SearchSlots(slots, slotIndex + 1, pool, remainingForced, usedPool))
                    return true;
                remainingForced.Insert(i, card);
            }
            foreach (var card in pool)
            {
                if (usedPool.Contains(card) || !CanFill(card, slot))
                    continue;
                usedPool.Add(card);
                if (SearchSlots(slots, slotIndex + 1, pool, remainingForced, usedPool))
                    return true;
                usedPool.Remove(card);
            }
            return false;
        }

        // Silver 为万能花色（GDD 02-core-rules），满足任意颜色槽。
        private static bool CanFill(CardModel card, CardSuit? slot)
        {
            if (slot == null)
                return true;
            var suit = slot.Value;
            return (card.Suits & suit) != 0 || (card.Suits & CardSuit.Silver) != 0;
        }
    }
}
