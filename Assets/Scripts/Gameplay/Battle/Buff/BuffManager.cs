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
    using Gameplay.Battle.ActionQueue;

    public sealed class BuffManager
    {
        private readonly Dictionary<int, BuffContainer> _containers = new();
        private readonly Dictionary<BuffEvent, List<BuffRegistration>> _byEvent = new();
        private ActionQueue _queue;
        private readonly BuffEventHandler _handler;
        private long _nextSequence;

        public BuffManager()
        {
            _handler = new BuffEventHandler(this);
        }

        public BuffEventHandler EventHandler => _handler;

        public void SetQueue(ActionQueue queue) => _queue = queue;
        
        public void Dispose() => _handler.Dispose();

        public void RegisterContainer(BuffContainer container)
            => _containers[container.PlayerId] = container;

        public void AddBuff(BuffRuntime runtime, BuffScope scope)
        {
            if (!_containers.TryGetValue(runtime.PlayerId, out var container))
            {
                Debug.LogWarning($"[BuffManager] 载体 {runtime.PlayerId} 未注册，丢弃 buff");
                return;
            }
            runtime.Scope = scope;

            if (runtime.TriggerResponder is { } trigger && trigger.Event == BuffEvent.OnAdd)
                FireOnAdd(runtime);

            if (runtime.Data.MaxStack >= 0 && runtime.TickResponder is { Count: >= 0 })
            {
                var existing = container.FindByData(runtime.Data, scope);
                if (existing != null)
                {
                    var next = existing.TickResponder.Remaining + runtime.TickResponder.Remaining;
                    if (runtime.Data.MaxStack > 0 && next > runtime.Data.MaxStack)
                        next = Math.Max(runtime.Data.MaxStack, existing.TickResponder.Remaining);
                    existing.TickResponder.Remaining = next;
                    PublishChanged(runtime.PlayerId);
                    return;
                }
            }

            container.Add(runtime);
            bool registered = false;
            registered |= Register(runtime, runtime.TriggerResponder);
            registered |= Register(runtime, runtime.TickResponder);
            if (!registered) container.Remove(runtime);
            PublishChanged(runtime.PlayerId);
        }

        private bool Register(BuffRuntime runtime, BuffResponder responder)
        {
            if (responder == null || responder.Event == BuffEvent.OnAdd) return false;
            if (!_byEvent.TryGetValue(responder.Event, out var bucket))
            {
                bucket = new List<BuffRegistration>();
                _byEvent[responder.Event] = bucket;
            }
            if (bucket.Exists(r => r.Runtime == runtime)) return false; 
            bucket.Add(new BuffRegistration { Runtime = runtime, Sequence = _nextSequence++ });
            return true;
        }

        private void FireOnAdd(BuffRuntime runtime)
        {
            var gas = new List<IGameAction>();
            foreach (var effect in runtime.Effects)
            {
                if (effect == null) continue;
                var ga = effect.Build(ResolveTargets(effect.TargetSpec, runtime.PlayerId, runtime.OwnerPlayerId));
                if (ga == null) { Debug.LogWarning("[BuffManager] OnAdd 效果装配失败，跳过"); continue; }
                gas.Add(ga);
            }
            if (gas.Count > 0) _queue?.InsertFrontBatch(gas);
        }

        public void RemoveBuff(BuffRuntime runtime)
        {
            if (_containers.TryGetValue(runtime.PlayerId, out var container))
                container.Remove(runtime);
            foreach (var registrations in _byEvent.Values)
                registrations.RemoveAll(r => r.Runtime == runtime);
            PublishChanged(runtime.PlayerId);
        }

        public void ClearScope(BuffScope scope)
        {
            foreach (var container in _containers.Values)
                if (container.RemoveWhere(r => r.Scope == scope) > 0)
                    PublishChanged(container.PlayerId);
            foreach (var registrations in _byEvent.Values)
                registrations.RemoveAll(r => r.Runtime.Scope == scope);
        }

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

        public bool HasBuff<T>(int playerId) where T : BuffDataSo
            => _containers.TryGetValue(playerId, out var container) && container.HasBuff<T>();

        public IReadOnlyList<BuffRuntime> GetBuffs(int playerId)
            => _containers.TryGetValue(playerId, out var container)
                ? container.Buffs
                : Array.Empty<BuffRuntime>();

        internal void Dispatch(BuffEvent evt)
        {
            if (!_byEvent.TryGetValue(evt, out var bucket)) return;

            var hits = new List<BuffRegistration>();
            var exhausted = new HashSet<BuffRuntime>();
            foreach (var reg in bucket)
            {
                var trigger = reg.Runtime.TriggerResponder;
                if (trigger == null || trigger.Event != evt || !trigger.Consume()) continue;
                hits.Add(reg);   // 耗尽当轮仍触发
                if (trigger.Count >= 0 && trigger.Remaining <= 0) exhausted.Add(reg.Runtime);
            }

            if (hits.Count > 0)
                hits.Sort((a, b) => a.Runtime.Data.Priority != b.Runtime.Data.Priority
                    ? b.Runtime.Data.Priority.CompareTo(a.Runtime.Data.Priority)
                    : a.Sequence.CompareTo(b.Sequence));

            var gas = new List<IGameAction>();
            foreach (var reg in hits)
                foreach (var effect in reg.Runtime.Effects)
                {
                    if (effect == null) continue;
                    var ga = effect.Build(ResolveTargets(effect.TargetSpec, reg.Runtime.PlayerId, reg.Runtime.OwnerPlayerId));
                    if (ga == null) { Debug.LogWarning("[BuffManager] 效果装配失败，跳过"); continue; }
                    gas.Add(ga);
                }

            foreach (var reg in bucket)
            {
                var tick = reg.Runtime.TickResponder;
                if (tick == null || tick.Event != evt || !tick.Consume()) continue;
                if (tick.Count >= 0 && tick.Remaining <= 0) exhausted.Add(reg.Runtime);
            }

            if (gas.Count > 0) _queue?.InsertFrontBatch(gas);
            foreach (var runtime in exhausted) RemoveBuff(runtime);
        }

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
        public long Sequence;   // 全局单调递增，排序决胜键
    }
}
