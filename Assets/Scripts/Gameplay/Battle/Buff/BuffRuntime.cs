using System.Collections.Generic;
using Data.Buff;
using Data.Effect;

namespace Gameplay.Battle.Buff
{
    /// <summary>buff 运行时单元：数据深拷贝 + 两个响应器逐实例状态。由 BuffDataSo.CreateRuntime 创建，一次性使用。</summary>
    public sealed class BuffRuntime
    {
        public long InstanceId { get; internal set; }
        public int? BoundCoreId { get; }
        public int PlayerId { get; }               // 载体（容器键）
        public int OwnerPlayerId { get; }          // 授予方
        public BuffDataSo Data { get; internal set; }
        public BuffScope Scope { get; internal set; }
        public List<IEffect> Effects { get; }
        public BuffResponder TriggerResponder { get; }
        public BuffResponder TickResponder { get; }   // Remaining = 叠加值

        public BuffRuntime(int playerId, int ownerPlayerId, BuffDataSo data,
            List<IEffect> effects, BuffResponder triggerResponder, BuffResponder tickResponder, int? boundCoreId = null)
        {
            BoundCoreId = boundCoreId;
            PlayerId = playerId;
            OwnerPlayerId = ownerPlayerId;
            Data = data;
            Effects = effects;
            TriggerResponder = triggerResponder;
            TickResponder = tickResponder;
        }
    }

    public enum BuffScope { Battle, Run }
}
