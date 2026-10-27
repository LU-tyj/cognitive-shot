using System;
using System.Collections.Generic;
using System.Reflection;
using Data.Buff;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Battle.Buff
{
    /// <summary>buff 事件订阅工厂：读取 BuffEventData 配对表资产，逐行反射订阅并转发 Dispatch。
    /// 一次 Publish = 一次 Dispatch，buff 实例不订阅任何事件；Dispose 退订（防 Run 重开幽灵订阅）。</summary>
    public sealed class BuffEventHandler : IDisposable
    {
        private const string DataPath = "BuffEvents/BuffEventData";

        private readonly Dictionary<BuffEvent, BuffEventSubscription> _subscriptions = new();

        public BuffEventHandler(BuffManager manager, BuffEventDataSo eventData = null)
        {
            var data = eventData != null ? eventData : Resources.Load<BuffEventDataSo>(DataPath);
            if (data == null)
            {
                Debug.LogWarning($"[BuffEventHandler] 未配置配对表且未找到 {DataPath}，使用五个标准领域事件映射");
                _subscriptions[BuffEvent.CardPlayed] = BuffEventSubscription.Create(typeof(CardPlayedEvent), BuffEvent.CardPlayed, manager);
                _subscriptions[BuffEvent.PlayerTurnStarted] = BuffEventSubscription.Create(typeof(PlayerTurnStartedEvent), BuffEvent.PlayerTurnStarted, manager);
                _subscriptions[BuffEvent.PlayerTurnEnded] = BuffEventSubscription.Create(typeof(PlayerTurnEndedEvent), BuffEvent.PlayerTurnEnded, manager);
                _subscriptions[BuffEvent.NodeDestroyed] = BuffEventSubscription.Create(typeof(NodeDestroyedEvent), BuffEvent.NodeDestroyed, manager);
                _subscriptions[BuffEvent.DrawFailed] = BuffEventSubscription.Create(typeof(DrawFailedEvent), BuffEvent.DrawFailed, manager);
                return;
            }
            foreach (var mapping in data.Mappings)
            {
                if (mapping == null || string.IsNullOrEmpty(mapping.TypeName)) continue;
                var type = Type.GetType(mapping.TypeName);
                if (type == null || !type.IsValueType || !typeof(IEvent).IsAssignableFrom(type))
                {
                    Debug.LogWarning($"[BuffEventHandler] 事件类型不可用：{mapping.Event} → {mapping.TypeName}");
                    continue;
                }
                if (_subscriptions.TryGetValue(mapping.Event, out var previous))
                {
                    Debug.LogWarning($"[BuffEventHandler] 重复的 {mapping.Event} 配对，仅保留最后一行");
                    previous.Unsubscribe();   // 被覆盖的订阅必须退订，否则成幽灵订阅（双重 Dispatch + Dispose 漏网）
                }
                _subscriptions[mapping.Event] = BuffEventSubscription.Create(type, mapping.Event, manager);
            }
        }

        public IEvent ToEvent(BuffEvent evt)
            => _subscriptions.TryGetValue(evt, out var s) ? s.CreateSample() : null;

        public void Publish(BuffEvent evt)
        {
            if (_subscriptions.TryGetValue(evt, out var s)) s.Publish();
        }

        public void Dispose()
        {
            foreach (var subscription in _subscriptions.Values) subscription.Unsubscribe();
            _subscriptions.Clear();
        }
    }

    /// <summary>一行配对的运行时订阅：退订 / 样例 / 强类型发布，均经泛型胶水（每类型仅构造一次）。</summary>
    internal sealed class BuffEventSubscription
    {
        private readonly Action _unsubscribe;
        private readonly Func<IEvent> _sample;
        private readonly Action _publish;

        private BuffEventSubscription(Action unsubscribe, Func<IEvent> sample, Action publish)
        {
            _unsubscribe = unsubscribe;
            _sample = sample;
            _publish = publish;
        }

        private static readonly MethodInfo CreateMethod = typeof(BuffEventSubscription)
            .GetMethod(nameof(CreateGeneric), BindingFlags.Static | BindingFlags.NonPublic);

        public static BuffEventSubscription Create(Type eventType, BuffEvent evt, BuffManager manager)
            => (BuffEventSubscription)CreateMethod.MakeGenericMethod(eventType)
                .Invoke(null, new object[] { evt, manager });

        private static BuffEventSubscription CreateGeneric<T>(BuffEvent evt, BuffManager manager) where T : struct, IEvent
        {
            var binding = new EventBinding<T>(payload =>
            {
                if (payload is CardPlayedEvent played) manager.Dispatch(evt, played);
                else if (evt != BuffEvent.CardPlayed) manager.Dispatch(evt);
            });
            EventBus<T>.Subscribe(binding);
            return new BuffEventSubscription(
                () => EventBus<T>.Unsubscribe(binding),
                () => new T(),
                () => EventBus<T>.Publish(new T()));
        }

        public IEvent CreateSample() => _sample();
        public void Publish() => _publish();
        public void Unsubscribe() => _unsubscribe();
    }
}
