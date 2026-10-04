using System;
using UnityEngine;
using Utils.EventBus;

namespace Data.Buff
{
    /// <summary>挂载即触发：AddBuff 时立即构建效果入队一次，随后条目结束（不注册、不参与 Dispatch）。
    /// 战斗外添加路径（升级直调 AddBuff）无队列执行上下文，OnAdd 条目仅用于战斗内添加的 buff。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/OnAdd")]
    public sealed class OnAddTrigger : BuffTrigger
    {
        public override TriggerMoment Moment => TriggerMoment.OnAdd;
        public override Type EventType => null;             // 不订阅
        public override bool Evaluate(IEvent e) => false;   // 永不命中
    }
}
