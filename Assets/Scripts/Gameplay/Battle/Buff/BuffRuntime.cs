using System.Collections.Generic;
using Data.Buff;

namespace Gameplay.Battle.Buff
{
    public sealed class BuffRuntime
    {
        public int PlayerId { get; }               // 载体（容器键）
        public int OwnerPlayerId { get; }          // 授予方（添加时由装配方解析）
        public BuffDataSo Data { get; internal set; }   // 只读资产引用（名称/描述/图标——UI 标记数据源；叠加/合并身份键）。
                                                        // payload 不持有资产引用，BuffDataSo.CreateRuntime 回填（internal set）
        public BuffScope Scope { get; internal set; }   // AddBuff 时标注（Battle / Run）
        public List<BuffTriggerEntry> Entries { get; } = new();   // 逐条目深拷贝（触发器计数为每实例状态；寿命型条目 = Effects 留空）
        public List<StatModifier> Modifiers { get; } = new();     // 数值修改器副本（查询时聚合）

        public BuffRuntime(int playerId, int ownerPlayerId, BuffDataSo data)
        {
            PlayerId = playerId;
            OwnerPlayerId = ownerPlayerId;
            Data = data;
        }
    }

    public enum BuffScope { Battle, Run }
}
