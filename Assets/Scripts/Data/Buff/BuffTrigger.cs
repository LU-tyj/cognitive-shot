using System;
using Utils.EventBus;

namespace Data.Buff
{
    /// <summary>触发器基类：触发时机 + 条件判定。判定必须无副作用（只更新自身计数状态），目标选择不在此处。</summary>
    [Serializable]
    public abstract class BuffTrigger : BuffResponder
    {
        /// <summary>触发时机：OnEvent = 事件驱动（默认）；OnAdd = 挂载即触发一次（不入事件桶）。</summary>
        public virtual TriggerMoment Moment => TriggerMoment.OnEvent;

        /// <summary>条件判定：命中返回 true（可更新自身累计状态，如 NodeDestroyedTrigger 的计数）。</summary>
        public abstract bool Evaluate(IEvent e);
    }

    public enum TriggerMoment { OnEvent, OnAdd }

    /// <summary>泛型触发器基类：事件类型自动推导（无需手写 EventType），Evaluate 强类型（无需装箱判定）。
    /// EventType 必须是具体事件类型——它是 _byEvent 事件桶的键，若返回 typeof(IEvent)，
    /// 所有触发器落入同一桶，按具体类型查找永不命中。</summary>
    [Serializable]
    public abstract class BuffTrigger<TEvent> : BuffTrigger where TEvent : struct, IEvent
    {
        public sealed override Type EventType => typeof(TEvent);
        public sealed override bool Evaluate(IEvent e) => e is TEvent typed && Evaluate(typed);
        protected abstract bool Evaluate(TEvent e);
    }
}
