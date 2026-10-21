using System;
using System.Collections.Generic;
using System.Linq;
using Data.Buff;

namespace Gameplay.Battle.Buff
{
    /// <summary>载体容器（纯 C#）：自持 buff 列表 + 查询接口。装载/卸载由 BuffManager 调（internal），
    /// 生命周期与触发全在管理器——容器是"载体知道自己有什么"的查询入口，不是第二个管理器。</summary>
    public sealed class BuffContainer
    {
        public int PlayerId { get; }               // 载体键：己方 = LocalPlayerId，敌方 = 1 − LocalPlayerId
        private readonly List<BuffRuntime> _buffs = new();

        public IReadOnlyList<BuffRuntime> Buffs => _buffs;

        public BuffContainer(int playerId) { PlayerId = playerId; }

        /// <summary>条件判定型 buff 查询（眩晕等）：EnemyAI 经敌方容器、CostSystem 经玩家容器调用。</summary>
        public bool HasBuff<T>() where T : BuffDataSo
            => _buffs.Any(r => r.Data is T);

        /// <summary>叠加合并查找：同资产同 Scope 的已有实例。</summary>
        internal BuffRuntime FindByData(BuffDataSo data, BuffScope scope)
            => _buffs.FirstOrDefault(r => r.Data == data && r.Scope == scope);

        internal void Add(BuffRuntime runtime) => _buffs.Add(runtime);
        internal bool Remove(BuffRuntime runtime) => _buffs.Remove(runtime);
        internal int RemoveWhere(Func<BuffRuntime, bool> predicate) => _buffs.RemoveAll(r => predicate(r));
    }
}
