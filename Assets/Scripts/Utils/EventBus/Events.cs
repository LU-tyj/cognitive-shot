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
}
