using System;
using Gameplay.Battle.Buff;

namespace Data.Buff
{
    /// <summary>Buff 数据多态基类：类型即判别符，字段即参数（与 EffectPayload 同地位）。</summary>
    [Serializable]
    public abstract class BuffPayload
    {
        /// <summary>数据 → 运行时实例的唯一边界；运行时状态逐实例复制，资产保持只读。
        /// playerId = 载体（己方 = LocalPlayerId，敌方 = 1 − LocalPlayerId），ownerPlayerId = 授予方。</summary>
        public abstract BuffRuntime CreateRuntime(int playerId, int ownerPlayerId);
    }
}
