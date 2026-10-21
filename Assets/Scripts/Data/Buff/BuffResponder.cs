using System;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>响应器：事件 + 消耗次数。TriggerResponder 决定何时执行 Effects，TickResponder 决定寿命。
    /// 耗尽判定 = Count >= 0 && Remaining <= 0（Count < 0 为永久）。Remaining 为逐实例状态，Tick 侧即叠加值。</summary>
    [Serializable]
    public class BuffResponder
    {
        [Tooltip("OnAdd = 挂载时执行一次（仅 TriggerResponder 可用）")]
        public BuffEvent Event;

        [Tooltip("每 N 次事件消耗一次")]
        public int Every = 1;

        [Tooltip("<0 = 永久；>=0 = 可消耗次数（耗尽移除整个 buff）")]
        public int Count = -1;

        [HideInInspector] public int Remaining;
        [NonSerialized] private int _seen;

        public void Reset()
        {
            Remaining = Count;
            _seen = 0;
        }

        public BuffResponder Clone() => (BuffResponder)MemberwiseClone();

        /// <summary>事件到达：Every 门控通过且消耗一次 Remaining 时返回 true。</summary>
        public bool Consume()
        {
            if (++_seen < Every) return false;
            _seen = 0;
            if (Count >= 0) Remaining--;
            return true;
        }
    }
}
