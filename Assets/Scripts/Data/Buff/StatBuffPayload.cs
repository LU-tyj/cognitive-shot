using System;
using System.Collections.Generic;
using Gameplay.Battle.Buff;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>被动/属性型 buff 数据 = 触发型 + 数值修改器列表。
    /// 继承（而非平级）使「触发 + 修改器」可组合：「下一张卡消耗为 0」= 寿命型条目
    /// + StatModifier(CardCost, Override, 0)——条目耗尽移除整个 buff，修改器随之回收；
    /// 纯被动 buff = Modifiers 非空 + 无条目；带时限的被动 = 再加寿命型条目。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/Stat")]
    public sealed class StatBuffPayload : TriggerBuffPayload
    {
        [Tooltip("数值修改器：查询时经 BuffManager.GetModifiedValue 聚合，buff 移除即撤销")]
        public List<StatModifier> Modifiers = new();

        public override BuffRuntime CreateRuntime(int playerId, int ownerPlayerId)
        {
            var runtime = base.CreateRuntime(playerId, ownerPlayerId);   // 先克隆条目
            foreach (var modifier in Modifiers)
                if (modifier != null)
                    runtime.Modifiers.Add(modifier.Clone());
            return runtime;
        }
    }
}
