namespace Gameplay.Target
{
    public enum TargetType
    {
        None,
        EnemyNode,
        FriendlyNode,
        AnyNode,
        EnemyCore,
        SelfCore,
        AnyCore,
        CardInHand,
        CardOnField,
    }
    
    public enum HighlightState
    {
        None,
        Valid,
        Focused,
    }
}
