using System;
using UnityEngine;
using Utils.EventBus;

namespace Data.Buff
{
    /// <summary>打出卡牌触发器（无条件命中）：打出卡牌后抽牌 / 得卡。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/Trigger/CardPlayed")]
    public sealed class CardPlayedTrigger : BuffTrigger<CardPlayedEvent>
    {
        protected override bool Evaluate(CardPlayedEvent e) => true;
    }
}
