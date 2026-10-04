using System;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>数值修改器数据：类型即判别符（StatType），Op 即运算。查询时聚合；
    /// 修改器聚合自活跃 buff，来源由聚合层标注（贡献 buff），无需序列化来源字段。</summary>
    [Serializable]
    public class StatModifier
    {
        public StatType Type;
        public ModOp Op;
        [Tooltip("+24 填 24；+30% 填 0.3；Override 填目标值")]
        public float Value;

        public StatModifier Clone() => (StatModifier)MemberwiseClone();
    }

    public enum StatType
    {
        CardCost,   // MVP：卡牌消耗（「下一张卡消耗为 0」）；随需求扩展（抽牌数 / 伤害 / HP…）
    }

    public enum ModOp
    {
        Add,        // 平加：base + ΣValue
        Multiply,   // 乘算：base × Π(1 + Value)
        Override,   // 覆盖：取最后添加的覆盖值
    }
}
