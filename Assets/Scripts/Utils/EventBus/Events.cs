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
    }

    public struct TurnPhaseEvent : IEvent
    {
        public Gameplay.Battle.Turn.TurnPhase Phase;
    }

    public struct CoresDeployedEvent : IEvent { }

    public struct PlayerTurnEndRequestedEvent : IEvent { }

    public struct BattleEndedEvent : IEvent
    {
        public bool PlayerWin;
    }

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
}
