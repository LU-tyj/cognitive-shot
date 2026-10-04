using System;
using UnityEngine;
using Utils.EventBus;

namespace Data.Buff
{
    /// <summary>玩家回合结束触发器：每 Every 次命中一次（计数为逐实例累计状态，Clone 复制）。
    /// Count = 1 + 空 Effects 即「持续 1 回合」的寿命型条目。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/Trigger/PlayerTurnEnded")]
    public sealed class PlayerTurnEndedTrigger : BuffTrigger<PlayerTurnEndedEvent>
    {
        [Tooltip("每 N 次回合结束命中一次")]
        public int Every = 1;

        private int _seen;

        protected override bool Evaluate(PlayerTurnEndedEvent e)
        {
            _seen++;
            if (_seen < Every) return false;
            _seen = 0;
            return true;
        }
    }
}
