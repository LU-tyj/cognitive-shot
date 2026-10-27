using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Data.Buff;
using Data.Effect;
using Gameplay.Card;
using Gameplay.Card.Modifiers;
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
        private readonly Dictionary<long, BuffRuntime> _active = new();
        private readonly Dictionary<BuffEvent, List<BuffRuntime>> _byEvent = new();
        private static long _nextInstanceId; // Process-wide: stale actions cannot alias a new Run's source.
        private ActionQueue _queue;
        private readonly BuffEventHandler _handler;
        private bool _disposed;
        public CardModifierManager Modifiers { get; }
        public CardResolver Resolver { get; }
        public BuffEventHandler EventHandler => _handler;

        public BuffManager(BuffEventDataSo eventData = null)
        {
            Modifiers = new CardModifierManager(this);
            Resolver = new CardResolver(Modifiers);
            _handler = new BuffEventHandler(this, eventData);
        }
        public void SetQueue(ActionQueue queue) => _queue = queue;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ClearAll();
            _handler.Dispose();
            _queue = null;
        }
        public BuffContainer GetOrCreateContainer(int playerId)
        {
            if (!_containers.TryGetValue(playerId, out var container))
                _containers.Add(playerId, container = new BuffContainer(playerId));
            return container;
        }
        public void RegisterContainer(BuffContainer container)
        {
            if (_containers.TryGetValue(container.PlayerId, out var existing) && existing != container)
                throw new InvalidOperationException("Reuse the Run container through GetOrCreateContainer");
            _containers[container.PlayerId] = container;
        }
        public bool IsSourceActive(long sourceId) => !_disposed && _active.ContainsKey(sourceId);
        public bool IsNextCardSource(long sourceId) => _active.TryGetValue(sourceId, out var runtime) &&
            runtime.TickResponder is { IsUnlimited: false, Event: BuffEvent.CardPlayed, RequireUsedModifierSource: true };

        public void AddBuff(BuffRuntime runtime, BuffScope scope)
        {
            if (_disposed || runtime == null || runtime.InstanceId != 0 || runtime.Data == null ||
                !_containers.TryGetValue(runtime.PlayerId, out var container)) return;
            if ((runtime.TriggerResponder != null && runtime.TriggerResponder.Every < 1) ||
                (runtime.TickResponder != null && runtime.TickResponder.Every < 1) ||
                runtime.TickResponder?.Event == BuffEvent.OnAdd) return;
            runtime.Scope = scope;
            if (runtime.Data.MaxStack >= 0 && runtime.TickResponder is { IsUnlimited: false })
            {
                var existing = container.Buffs.FirstOrDefault(r => r.Data == runtime.Data && r.Scope == scope &&
                    (r.OwnerPlayerId == runtime.OwnerPlayerId || !DependsOnOwner(runtime)) && SameBindings(r, runtime));
                if (existing != null && existing.TickResponder is { IsUnlimited: false })
                {
                    long next = (long)existing.TickResponder.Remaining + runtime.TickResponder.Remaining;
                    long limit = runtime.Data.MaxStack > 0 ? Math.Max(runtime.Data.MaxStack, existing.TickResponder.Remaining) : int.MaxValue;
                    existing.TickResponder.Remaining = (int)Math.Min(next, limit);
                    PublishChanged(runtime.PlayerId);
                    return;
                }
            }
            runtime.InstanceId = Interlocked.Increment(ref _nextInstanceId);
            _active.Add(runtime.InstanceId, runtime);
            container.Add(runtime);
            Register(runtime, runtime.TriggerResponder);
            Register(runtime, runtime.TickResponder);
            // Mounted first, including when the queue starts synchronously inside FireOnAdd.
            FireOnAdd(runtime);
            if (IsExhausted(runtime)) RemoveBuffCore(runtime, false);
            // Pure immediate definitions have no ongoing responder or modifier registration intent.
            else if (runtime.TriggerResponder?.Event == BuffEvent.OnAdd && runtime.TickResponder == null &&
                     !runtime.Effects.Any(e => e is AddModifierPayload)) RemoveBuffCore(runtime, false);
            PublishChanged(runtime.PlayerId);
        }
        private static bool DependsOnOwner(BuffRuntime runtime) => runtime.Effects.Any(effect => effect != null &&
            (effect is AddBuffPayload || effect is MoveCorePayload ||
             (effect.TargetSpec.TargetType != TargetType.None && effect.TargetSpec.TargetType != TargetType.SelfCarrier)));

        private static bool SameBindings(BuffRuntime a, BuffRuntime b)
        {
            if (a.Effects.Count != b.Effects.Count) return false;
            for (int i = 0; i < a.Effects.Count; i++)
                if (a.Effects[i] is AddModifierPayload x &&
                    (b.Effects[i] is not AddModifierPayload y || !x.HasSameBinding(y))) return false;
            return true;
        }
        private void Register(BuffRuntime runtime, BuffResponder responder)
        {
            if (responder == null || responder.Event == BuffEvent.OnAdd) return;
            if (!_byEvent.TryGetValue(responder.Event, out var bucket)) _byEvent.Add(responder.Event, bucket = new());
            if (!bucket.Contains(runtime)) bucket.Add(runtime);
        }
        private void FireOnAdd(BuffRuntime runtime)
        {
            if (runtime.TriggerResponder?.TryRespond(BuffEvent.OnAdd) != true) return;
            var pending = new List<(IEffect, EffectSourceContext)>();
            CaptureEffects(runtime, pending);
            EnqueueEffects(pending);
        }
        public void RemoveBuff(BuffRuntime runtime) => RemoveBuffCore(runtime, true);
        private bool RemoveBuffCore(BuffRuntime runtime, bool notify)
        {
            if (runtime == null || !_active.Remove(runtime.InstanceId)) return false;
            Modifiers.RemoveBySource(runtime.InstanceId, false);
            foreach (var bucket in _byEvent.Values) bucket.Remove(runtime);
            if (_containers.TryGetValue(runtime.PlayerId, out var container)) container.Remove(runtime);
            if (notify) PublishChanged(runtime.PlayerId);
            return true;
        }
        public void ClearScope(BuffScope scope) => ClearWhere(r => r.Scope == scope);
        public void ClearAll() => ClearWhere(_ => true);
        private void ClearWhere(Func<BuffRuntime, bool> predicate)
        {
            var players = new HashSet<int>();
            foreach (var runtime in _active.Values.Where(predicate).ToArray())
                if (RemoveBuffCore(runtime, false)) players.Add(runtime.PlayerId);
            foreach (var player in players) PublishChanged(player);
        }
        private static void PublishChanged(int playerId) =>
            EventBus<BuffChangedEvent>.Publish(new BuffChangedEvent { PlayerId = playerId });
        public bool HasBuff<T>(int playerId) where T : BuffDataSo =>
            _containers.TryGetValue(playerId, out var container) && container.HasBuff<T>();
        public IReadOnlyList<BuffRuntime> GetBuffs(int playerId) =>
            _containers.TryGetValue(playerId, out var container) ? container.Buffs : Array.Empty<BuffRuntime>();

        // Runs inside the no-callback submission. All CardPlayed responders in the pre-existing bucket
        // are processed once; effects are captured before either responder can unload their source.
        internal Action ConsumeUsedSources(CardPlayedEvent played)
        {
            var pending = Respond(BuffEvent.CardPlayed, played, out var players);
            return () =>
            {
                foreach (var player in players) PublishChanged(player);
                EnqueueEffects(pending);
            };
        }
        internal void Dispatch(BuffEvent evt, CardPlayedEvent? played = null)
        {
            if (_disposed || evt == BuffEvent.OnAdd) return;
            if (evt == BuffEvent.CardPlayed && (!played.HasValue || played.Value.ProcessedBy == this)) return;
            var pending = Respond(evt, played, out var players);
            foreach (var player in players) PublishChanged(player);
            EnqueueEffects(pending);
        }
        private List<(IEffect, EffectSourceContext)> Respond(BuffEvent evt, CardPlayedEvent? played, out HashSet<int> players)
        {
            players = new HashSet<int>();
            var pending = new List<(IEffect, EffectSourceContext)>();
            if (!_byEvent.TryGetValue(evt, out var bucket)) return pending;
            var ordered = bucket.OrderByDescending(r => r.Data.Priority).ThenBy(r => r.InstanceId).ToArray();
            foreach (var runtime in ordered)
            {
                if (!IsSourceActive(runtime.InstanceId)) continue;
                if (runtime.TriggerResponder?.TryRespond(evt, Matches(runtime, runtime.TriggerResponder, played)) == true)
                    CaptureEffects(runtime, pending);
                runtime.TickResponder?.TryRespond(evt, Matches(runtime, runtime.TickResponder, played));
                if (IsExhausted(runtime)) RemoveBuffCore(runtime, false);
                players.Add(runtime.PlayerId);
            }
            return pending;
        }
        private static bool Matches(BuffRuntime runtime, BuffResponder responder, CardPlayedEvent? played)
        {
            if (responder == null || responder.Event != BuffEvent.CardPlayed) return true;
            if (!played.HasValue) return false;
            var e = played.Value;
            return (!responder.OnlyCarrierPlayer || e.PlayerId == runtime.PlayerId) &&
                (!responder.FilterCardType || e.CardType == responder.RequiredCardType) &&
                (!responder.RequireUsedModifierSource || e.UsedModifierSourceIds?.Contains(runtime.InstanceId) == true);
        }
        private static bool IsExhausted(BuffRuntime runtime) =>
            runtime.TriggerResponder?.IsExhausted == true || runtime.TickResponder?.IsExhausted == true;
        private static void CaptureEffects(BuffRuntime runtime, List<(IEffect, EffectSourceContext)> pending)
        {
            for (int i = 0; i < runtime.Effects.Count; i++)
                if (runtime.Effects[i] != null)
                    pending.Add((runtime.Effects[i].Clone(), new EffectSourceContext(runtime.InstanceId,
                        runtime.OwnerPlayerId, runtime.PlayerId, i)));
        }
        private void EnqueueEffects(List<(IEffect Effect, EffectSourceContext Source)> pending)
        {
            var actions = new List<IGameAction>();
            foreach (var item in pending)
            {
                var ga = item.Effect.Build(ResolveTargets(item.Effect.TargetSpec, item.Source), item.Source);
                if (ga != null) actions.Add(ga);
                else Debug.LogWarning("[BuffManager] 效果装配失败（失效登记或无有效目标）");
            }
            if (actions.Count > 0) _queue?.InsertFrontBatch(actions);
        }
        private static IReadOnlyList<int> ResolveTargets(global::Data.Card.TargetSpec spec, EffectSourceContext source)
        {
            switch (spec.TargetType)
            {
                case TargetType.None: return Array.Empty<int>();
                case TargetType.SelfCarrier: return new[] { source.CarrierPlayerId };
                case TargetType.SelfPlayer: return new[] { source.OwnerPlayerId };
                case TargetType.OpponentPlayer: return new[] { 1 - source.OwnerPlayerId };
                default:
                    return spec.SelectionMode == SelectionMode.Random || spec.SelectionMode == SelectionMode.All
                        ? RandomTargetResolver.Resolve(spec, new CardTargetSource(source.OwnerPlayerId, spec, null), RngSystem.BuffTarget)
                        : null;
            }
        }
    }
}
