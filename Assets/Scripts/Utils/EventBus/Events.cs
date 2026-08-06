namespace Utils.EventBus
{
    public interface IEvent { }

    public struct TestEvent : IEvent { }

    public struct PlayerEvent : IEvent
    {
        public int health;
        public int mana;
    }

    public struct NodeClickedEvent : IEvent
    {
        public int NodeId;
    }

    public struct NodeDestroyedEvent : IEvent
    {
        public int NodeId;
        public bool HitCore;
    }

    public struct OverlayAddedEvent : IEvent
    {
        public int ScanGroupId;
        public Gameplay.BattleField.OverlayType Type;
        public int CoreCount;
        public int[] NodeIds;
    }

    public struct OverlayBatchClearedEvent : IEvent
    {
        public Gameplay.BattleField.OverlayType Type;
    }

    public struct TurnPhaseEvent : IEvent
    {
        public TurnPhase Phase;
    }

    public enum TurnPhase
    {
        Intent,
        Draw,
        Play,
        EnemyTurn,
        End
    }
}
