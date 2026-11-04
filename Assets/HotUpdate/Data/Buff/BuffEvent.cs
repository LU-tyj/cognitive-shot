namespace Data.Buff
{
    /// <summary>buff 可路由的领域事件。OnAdd 不是领域事件：仅 TriggerResponder 可用，挂载时直接执行。</summary>
    public enum BuffEvent
    {
        OnAdd,
        CardPlayed,
        PlayerTurnStarted,
        PlayerTurnEnded,
        NodeDestroyed,
        DrawFailed,
    }
}
