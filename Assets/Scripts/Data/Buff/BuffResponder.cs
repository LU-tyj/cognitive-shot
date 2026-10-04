using System;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>触发器基类：事件类型 + 响应次数。Remaining 为逐实例计数（Clone 拷贝初始值，AddBuff 时 Reset）。
    /// 寿命不设独立类：寿命 = Effects 留空的寿命型条目，与触发条目同构同桶——「持续 3 回合」
    /// 即 PlayerTurnEndedTrigger（Count 3）+ 空 Effects。</summary>
    [Serializable]
    public abstract class BuffResponder
    {
        /// <summary>声明的领域事件：BuffManager 注册表按此分桶（OnAdd 触发器返回 null，不注册）。</summary>
        public abstract Type EventType { get; }

        [Tooltip("<0 = 永久；>0 = 响应次数（触发条目 = 可触发次数；寿命型条目 = 寿命计数），耗尽移除")]
        public int Count = -1;

        /// <summary>剩余响应次数（运行时状态）。</summary>
        public int Remaining;

        public virtual void Reset() => Remaining = Count;
        public virtual BuffResponder Clone() => (BuffResponder)MemberwiseClone();
        public virtual void Validate() { }
    }
}
