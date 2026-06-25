namespace Gameplay.Target
{
    public interface ITarget
    {
        int EntityId { get; }
        int OwnerPlayerId { get; }
        bool IsImmune { get; }
        bool IsStealth { get; }
    }
}
