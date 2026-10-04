using System;
using UnityEngine;
using Utils.EventBus;

namespace Data.Buff
{
    /// <summary>玩家回合开始触发器（无条件命中）：回合开始类效果。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/Trigger/PlayerTurnStarted")]
    public sealed class PlayerTurnStartedTrigger : BuffTrigger<PlayerTurnStartedEvent>
    {
        protected override bool Evaluate(PlayerTurnStartedEvent e) => true;
    }
}
