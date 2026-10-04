using System;
using System.Collections.Generic;
using Data.Buff;
using Data.Card;
using Data.Effect;
using Gameplay.Card;
using Gameplay.Card.Runtime;
using Gameplay.Target;
using Managers;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Battle.Buff
{
    // 类 ActionQueue 与其所在命名空间同名，置于命名空间内才能先于外层命名空间的匹配被查到
    using Gameplay.Battle.ActionQueue;
    /// <summary>Buff 管理器（纯 C#，BattleManager 持有）：容器注册表 + 事件桶 + Scope + 数值聚合。
    /// 单实例 + Scope 标签（不按宿主/生命周期拆多 Manager）保证「一个事件 = 一个批次 = 全局排序」；
    /// 触发语义只追加效果（响应事件 → 入队 GA），不修改或取消触发行动本身。</summary>
    public sealed class BuffManager
    {
        private readonly Dictionary<int, BuffContainer> _containers = new();   // 载体注册表：查询/清理（容器自持 buff 列表）
        private readonly Dictionary<Type, List<BuffRegistration>> _byEvent = new();   // 事件桶：分发
        private readonly ActionQueue _queue;
        private readonly BuffEventRouter _router;   // 订阅点独立类：管理器不持有逐事件绑定
        private long _nextSequence;

        public BuffManager(ActionQueue queue)
        {
            _queue = queue;
            _router = new BuffEventRouter(this);
        }

        /// <summary>订阅退订：场景卸载时随 ClearAll 一并调用（BattleManager.OnDestroy）。</summary>
        public void Dispose() => _router.Dispose();

        /// <summary>载体注册：玩家侧容器由 BattleManager、敌方侧容器由 EnemyController 注册。</summary>
        public void RegisterContainer(BuffContainer container)
            => _containers[container.PlayerId] = container;

        /// <summary>纯注册：管理器对实例来源无感知（资产克隆 / 升级修改 / 程序构建均可）。
        /// OnAdd 条目触发后结束，不入事件桶；无修改器的纯 OnAdd buff 不留注册，仅 Modifiers 的被动 buff 无登记也须保留。</summary>
        public void AddBuff(BuffRuntime runtime, BuffScope scope)
        {
            if (!_containers.TryGetValue(runtime.PlayerId, out var container))
            {
                Debug.LogWarning($"[BuffManager] 载体 {runtime.PlayerId} 未注册，丢弃 buff");
                return;
            }
            runtime.Scope = scope;
            container.Add(runtime);
            bool registered = false;
            foreach (var entry in runtime.Entries)
            {
                if (entry == null || entry.Trigger == null) continue;   // 资产误配防御：空条目/空触发器不注册
                if (entry.Trigger.Moment == TriggerMoment.OnAdd)
                {
                    FireOnAdd(runtime, entry);   // 挂载即触发一次，随后条目结束
                    continue;
                }
                entry.Trigger.Reset();
                if (!_byEvent.TryGetValue(entry.Trigger.EventType, out var bucket))
                {
                    bucket = new List<BuffRegistration>();
                    _byEvent[entry.Trigger.EventType] = bucket;
                }
                bucket.Add(new BuffRegistration
                {
                    Runtime = runtime,
                    Entry = entry,
                    Sequence = _nextSequence++,
                });
                registered = true;
            }
            if (!registered && runtime.Modifiers.Count == 0)   // 纯 OnAdd buff：一次性效果，不留注册
            {
                container.Remove(runtime);
                return;
            }
            PublishChanged(runtime.PlayerId);
        }

        /// <summary>OnAdd 触发：按条目配置顺序构建入队（AddBuffAction 执行中 → depth+1 反应批）。</summary>
        private void FireOnAdd(BuffRuntime runtime, BuffTriggerEntry entry)
        {
            var gas = new List<IGameAction>();
            foreach (var effect in entry.Effects)
            {
                if (effect == null) continue;
                var ga = effect.Build(ResolveTargets(effect.TargetSpec, runtime.PlayerId, runtime.OwnerPlayerId));
                if (ga == null) { Debug.LogWarning("[BuffManager] OnAdd 效果装配失败，跳过"); continue; }
                gas.Add(ga);
            }
            if (gas.Count > 0) _queue.InsertFrontBatch(gas);
        }

        public void RemoveBuff(BuffRuntime runtime)
        {
            if (_containers.TryGetValue(runtime.PlayerId, out var container))
                container.Remove(runtime);
            foreach (var regs in _byEvent.Values)
                regs.RemoveAll(r => r.Runtime == runtime);   // 该 runtime 的全部登记（触发条目 / 寿命型条目同构）一并移除
            PublishChanged(runtime.PlayerId);
        }

        /// <summary>战斗结束：BattleManager.EndBattle 调用，清 Battle 域（两侧容器，容器本身保留）。</summary>
        public void ClearScope(BuffScope scope)
        {
            foreach (var container in _containers.Values)
                if (container.RemoveWhere(r => r.Scope == scope) > 0)
                    PublishChanged(container.PlayerId);
            foreach (var regs in _byEvent.Values)
                regs.RemoveAll(r => r.Runtime.Scope == scope);
        }

        /// <summary>场景卸载：容器全清 + 事件桶清空，逐容器 PublishChanged（BattleManager.OnDestroy）。</summary>
        public void ClearAll()
        {
            _byEvent.Clear();
            foreach (var container in _containers.Values)
            {
                container.RemoveWhere(_ => true);
                PublishChanged(container.PlayerId);
            }
        }

        private void PublishChanged(int playerId)
            => EventBus<BuffChangedEvent>.Publish(new BuffChangedEvent { PlayerId = playerId });

        /// <summary>状态查询（便捷转发）：眩晕等"条件判定型"buff 的消费入口；EnemyAI 亦可直接经敌方容器调用。</summary>
        public bool HasBuff<T>(int playerId) where T : BuffDataSo
            => _containers.TryGetValue(playerId, out var container) && container.HasBuff<T>();

        /// <summary>载体 buff 列表（标记视图刷新数据源）。</summary>
        public IReadOnlyList<BuffRuntime> GetBuffs(int playerId)
            => _containers.TryGetValue(playerId, out var container)
                ? container.Buffs
                : Array.Empty<BuffRuntime>();

        /// <summary>数值查询：聚合载体全部活跃 buff 的 StatModifier，产出修正后数值。
        /// 修改器生命周期 = buff 生命周期：buff 移除后查询自然不再计入，暂时性加成无需手动回收路径。
        /// 消费方约定：任何受数值修改影响的判定（代价、抽牌数、伤害等）必须经此查询，不能直读原始字段。</summary>
        public float GetModifiedValue(int playerId, StatType type, float baseValue)
        {
            float value = baseValue;
            var overrides = new List<StatModifier>();
            foreach (var modifier in GetModifiers(playerId, type))
            {
                switch (modifier.Op)
                {
                    case ModOp.Add:      value += modifier.Value; break;
                    case ModOp.Multiply: value *= 1f + modifier.Value; break;
                    case ModOp.Override: overrides.Add(modifier); break;
                }
            }
            if (overrides.Count > 0) value = overrides[^1].Value;   // 多个覆盖值取最后添加者
            return value;
        }

        public IReadOnlyList<StatModifier> GetModifiers(int playerId, StatType type)
        {
            var result = new List<StatModifier>();
            if (_containers.TryGetValue(playerId, out var container))
                foreach (var runtime in container.Buffs)
                    foreach (var modifier in runtime.Modifiers)
                        if (modifier.Type == type)
                            result.Add(modifier);
            return result;
        }

        /// <summary>事件分发入口（BuffEventRouter 转发）：按具体事件类型查桶。
        /// ① 收集 ② 排序 ③ 构建 + 扣次数 ④ 批量入队 + 耗尽移除——寿命型条目（Effects 留空）与触发条目同路径。</summary>
        internal void Dispatch<T>(T e) where T : IEvent
        {
            if (!_byEvent.TryGetValue(typeof(T), out var registrations)) return;

            // ① 收集：逐条 Evaluate（寿命型条目与触发条目同桶判定）
            var hits = new List<BuffRegistration>();
            foreach (var reg in registrations)
                if (reg.Entry.Trigger.Evaluate(e))
                    hits.Add(reg);

            // ② 排序：Priority 降序 → 注册序号升序（两步完全确定，无第三键）
            if (hits.Count > 0)
                hits.Sort((a, b) =>
                    a.Entry.Priority != b.Entry.Priority
                        ? b.Entry.Priority.CompareTo(a.Entry.Priority)
                        : a.Sequence.CompareTo(b.Sequence));

            // ③ 构建 + 扣次数 + 收集耗尽者（效果目标经 effect.TargetSpec 解析；寿命型条目不产 GA）
            var gas = new List<IGameAction>();
            var exhausted = new List<BuffRuntime>();
            foreach (var reg in hits)
            {
                var trigger = reg.Entry.Trigger;
                if (trigger.Remaining == 0) continue;                   // 同事件内已耗尽防御
                if (trigger.Remaining > 0 && --trigger.Remaining == 0)
                    exhausted.Add(reg.Runtime);

                foreach (var effect in reg.Entry.Effects)
                {
                    if (effect == null) continue;
                    var ga = effect.Build(ResolveTargets(effect.TargetSpec, reg.Runtime.PlayerId, reg.Runtime.OwnerPlayerId));
                    if (ga == null) { Debug.LogWarning("[BuffManager] 效果装配失败，跳过"); continue; }
                    gas.Add(ga);
                }
            }

            // ④ 批量入队（整批保序、统一 depth、单点上限检查）后移除耗尽者：
            //    耗尽当轮的触发已入队不丢失——同一事件既是触发源又是寿命条目时（如回合结束）亦然
            if (gas.Count > 0)
                _queue.InsertFrontBatch(gas);

            foreach (var runtime in exhausted)
                RemoveBuff(runtime);   // 构建后移除：本事件内不再二次命中
        }

        /// <summary>效果目标解析：触发器不携带目标，目标维度在效果侧（与出牌效果同构）。
        /// 确定性目标（None / SelfCarrier）直接解析；随机 / 全量经 RandomTargetResolver；
        /// Targeted 队列执行中无交互，不可用（返回 null → 装配失败跳过）。</summary>
        private IReadOnlyList<int> ResolveTargets(TargetSpec spec, int playerId, int ownerPlayerId)
        {
            switch (spec.TargetType)
            {
                case TargetType.None:
                    return Array.Empty<int>();
                case TargetType.SelfCarrier:
                    return new[] { playerId };
                default:
                    switch (spec.SelectionMode)
                    {
                        case SelectionMode.Random:
                        case SelectionMode.All:
                            return RandomTargetResolver.Resolve(
                                spec,
                                new CardTargetSource(ownerPlayerId, spec, /* expander */ null),
                                RngSystem.BuffTarget);
                        default:
                            return null;   // Targeted：队列执行中不可用，跳过
                    }
            }
        }
    }

    internal sealed class BuffRegistration
    {
        public BuffRuntime Runtime;
        public BuffTriggerEntry Entry;   // 总非空：触发条目与寿命型条目同构
        public long Sequence;    // 全局单调递增，排序决胜键
    }
}
