using Gameplay.Data;
using Data.Enemy;
using Data.Card;
using System.Collections.Generic;
using Gameplay.Battle.Buff;
using Gameplay.Card;
using Gameplay.Card.Zones;
using Gameplay.Target;

namespace Utils.EventBus
{
    public interface IEvent { }

    public struct NodeClickedEvent : IEvent
    {
        public int NodeId;
    }

    public struct NodeDestroyedEvent : IEvent
    {
        public int NodeId;
        public bool HitCore;
        public IReadOnlyList<CoreInfo> DestroyedCores;
        public int? AttackerPlayerId;
    }

    public struct CoreRemovedEvent : IEvent { public int CoreId; public int NodeId; }

    public struct CoresDeployedEvent : IEvent { }

    public struct PlayerTurnStartedEvent : IEvent { public int PlayerId; }

    public struct PlayerTurnEndRequestedEvent : IEvent { }

    public struct PlayerTurnEndedEvent : IEvent { public int PlayerId; }

    public struct CardZoneChangedEvent : IEvent
    {
        public int CardId;
        public CardZone FromZone;
        public CardZone ToZone;
    }

    public struct CardDiscardedEvent : IEvent
    {
        public int CardId;
        public DiscardReason Reason;
    }

    /// <summary>卡牌已打出（发布在效果入队之前）：buff 反应先行于本卡效果。</summary>
    public struct CardPlayedEvent : IEvent
    {
        public int CardId;
        public int PlayerId;
        public CardType CardType;
        public IReadOnlyCollection<long> UsedModifierSourceIds;
        internal BuffManager ProcessedBy;
    }
    public struct CardModifiersChangedEvent : IEvent { public int PlayerId; }
    public struct PlayerHpChangedEvent : IEvent { public int PlayerId; public int CurrentHp; }
    public struct CardPlayStateChangedEvent : IEvent { }

    public struct DrawFailedEvent : IEvent
    {
        public int FailedCount;
    }

    public struct AttackResolvedEvent : IEvent
    {
        public int TargetNodeId;
        public bool HitCore;
        public bool WasDetected;
    }

    public struct EmberChangedEvent : IEvent
    {
        public int Ember;
    }

    public struct TargetCardClickedEvent : IEvent
    {
        public int CardId;
    }

    public struct TargetingSessionStarted : IEvent
    {
        public TargetingSessionContext Context;
    }

    public struct TargetingSessionEnded : IEvent
    {
    }

    /// <summary>敌方意图阶段开始（IntentState 进入时广播）：EnemyController 订阅后揭示并锁定本回合意图。</summary>
    public struct EnemyIntentPhaseEvent : IEvent
    {
    }

    /// <summary>敌方行动阶段开始（EnemyTurnState 进入时广播）：EnemyController 订阅后把装填好的意图入队执行。</summary>
    public struct EnemyTurnPhaseEvent : IEvent
    {
    }

    public struct IntentDisplayData
    {
        public IntentType Type;
        public int[] NodeIds;
    }

    /// <summary>敌方意图揭示：EnemyAIRuntime 在 GetNextIntent 末尾发布，展示层订阅渲染。</summary>
    public struct EnemyIntentShowEvent : IEvent
    {
        public int EnemyId;
        public IntentDisplayData[] Intents;
    }

    /// <summary>载体 buff 集合变更（纯视图事件：标记刷新，不进入 BuffManager.Dispatch 管线）。</summary>
    public struct BuffChangedEvent : IEvent
    {
        public int PlayerId;
    }
}
