namespace Gameplay.Target
{
    public interface ITargetSource
    {
        int SourcePlayerId { get; }
        TargetType TargetType { get; }
        int RequiredCount { get; }
        AreaShape AreaShape { get; }
        TargetConstraint Constraint { get; }
    }
}
