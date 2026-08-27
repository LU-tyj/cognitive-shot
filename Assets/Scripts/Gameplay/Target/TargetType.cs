namespace Gameplay.Target
{
    public enum TargetType
    {
        None,
        AnyNode,
        SelfCore,
        AnyCore,
        CardInHand,
    }

    /// <summary>视图内部渲染词汇（D38 降级）：悬停/选中细节由视图读会话上下文自行推导，
    /// 不再由外部通过 SetHighlight 驱动。</summary>
    public enum HighlightState
    {
        None,
        Valid,
        Focused,
        Selected,
    }
}
