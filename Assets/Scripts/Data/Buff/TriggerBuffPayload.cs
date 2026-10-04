using System;
using System.Collections.Generic;
using System.Linq;
using Data.Effect;
using Gameplay.Battle.Buff;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>触发型 buff：条目列表（每条目 = 一个响应组）。寿命不设独立类：
    /// 寿命 = Effects 留空的寿命型条目，Count 耗尽移除整个 buff。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/Trigger")]
    public class TriggerBuffPayload : BuffPayload
    {
        public List<BuffTriggerEntry> Entries = new();

        public override BuffRuntime CreateRuntime(int playerId, int ownerPlayerId)
        {
            var runtime = new BuffRuntime(playerId, ownerPlayerId, null);
            foreach (var entry in Entries)
                if (entry != null)
                    runtime.Entries.Add(entry.Clone());
            return runtime;
        }
    }

    /// <summary>一个响应组 = 触发器 + 效果列表 + 优先级；Effects 留空 = 寿命型条目（只计时不产效果）。
    /// 数据与运行时同型：Clone 出的条目直接承载触发器 Remaining 计数，无独立 EntryRuntime。</summary>
    [Serializable]
    public class BuffTriggerEntry
    {
        [SerializeReference, SubclassSelector] public BuffTrigger Trigger;   // 多态：条件自带参数 + 可触发次数（Count/Remaining 继承自 BuffResponder）
        [Tooltip("留空 = 寿命型条目：只计时不产效果，Count 耗尽移除整个 buff")]
        [SerializeReference, SubclassSelector] public List<IEffect> Effects = new();
        [Tooltip("同事件命中时，大者先执行")] public int Priority;

        public BuffTriggerEntry Clone() => new BuffTriggerEntry
        {
            Trigger = Trigger?.Clone() as BuffTrigger,
            Effects = Effects.Where(e => e != null).Select(e => e.Clone()).ToList(),
            Priority = Priority,
        };
    }
}
