using System;
using Utils.EventBus;

namespace Gameplay.Battle.Buff
{
    /// <summary>buff 系统的中央订阅点（纯 C#）：每可路由事件类型一个 EventBinding，转发 BuffManager.Dispatch。
    /// 管理器只管注册表 / 分发 / 清理 / 查询，订阅样板与逐事件绑定归路由器；
    /// 新增事件类型 = 路由器加一行绑定，管理器零改动；Dispose 退订（场景卸载防重复订阅）。
    /// 一次 Publish = 一次 Dispatch = 全部命中，批界由结构保证——buff 实例不订阅任何事件。</summary>
    public sealed class BuffEventRouter : IDisposable
    {
        private readonly EventBinding<CardPlayedEvent> _onCardPlayed;
        private readonly EventBinding<PlayerTurnStartedEvent> _onPlayerTurnStarted;
        private readonly EventBinding<PlayerTurnEndedEvent> _onPlayerTurnEnded;
        private readonly EventBinding<NodeDestroyedEvent> _onNodeDestroyed;
        private readonly EventBinding<DrawFailedEvent> _onDrawFailed;

        public BuffEventRouter(BuffManager manager)
        {
            _onCardPlayed = Bind<CardPlayedEvent>(manager.Dispatch);
            _onPlayerTurnStarted = Bind<PlayerTurnStartedEvent>(manager.Dispatch);
            _onPlayerTurnEnded = Bind<PlayerTurnEndedEvent>(manager.Dispatch);
            _onNodeDestroyed = Bind<NodeDestroyedEvent>(manager.Dispatch);
            _onDrawFailed = Bind<DrawFailedEvent>(manager.Dispatch);
        }

        private static EventBinding<T> Bind<T>(Action<T> handler) where T : IEvent
        {
            var binding = new EventBinding<T>(handler);
            EventBus<T>.Subscribe(binding);
            return binding;
        }

        public void Dispose()
        {
            EventBus<CardPlayedEvent>.Unsubscribe(_onCardPlayed);
            EventBus<PlayerTurnStartedEvent>.Unsubscribe(_onPlayerTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Unsubscribe(_onPlayerTurnEnded);
            EventBus<NodeDestroyedEvent>.Unsubscribe(_onNodeDestroyed);
            EventBus<DrawFailedEvent>.Unsubscribe(_onDrawFailed);
        }
    }
}
