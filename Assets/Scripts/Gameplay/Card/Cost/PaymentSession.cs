using System.Collections.Generic;
using Gameplay.Card.Zones;
using Managers;

namespace Gameplay.Card.Cost
{
    /// <summary>一次出牌的代价支付状态（短生命周期，CardPlayer 每次出牌新建）。
    /// Reserve 仅记录；Commit 前取消无副作用——支付牌从未离开手牌。</summary>
    public class PaymentSession
    {
        public CostData Cost { get; }
        public List<int> ReservedIds { get; } = new();

        public PaymentSession(CostData cost)
        {
            Cost = cost;
        }

        public void Reserve(IReadOnlyList<int> cardIds)
        {
            ReservedIds.Clear();
            ReservedIds.AddRange(cardIds);
        }

        /// <summary>候选不变式保证组合合法，此处仅兜底校验数量。</summary>
        public bool Validate()
        {
            return ReservedIds.Count == Cost.DiscardCount;
        }

        public bool Commit()
        {
            return CardManager.Instance != null &&
                   CardManager.Instance.ConsumeCards(ReservedIds);
        }

        public void Cancel() { }
    }
}
