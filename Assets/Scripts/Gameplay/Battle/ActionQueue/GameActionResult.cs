namespace Gameplay.Battle.ActionQueue
{
    /// <summary>GA 执行结果：队列日志 / 批界结算记录 / 上层读取。</summary>
    public readonly struct GameActionResult
    {
        public enum Kind { Success, Skipped, Failed }

        public Kind ResultKind { get; }
        public string Description { get; }
        public int TargetNodeId { get; }
        public bool HitCore { get; }
        public bool WasDetected { get; }

        public GameActionResult(Kind resultKind, string description,
            int targetNodeId = -1, bool hitCore = false, bool wasDetected = false)
        {
            ResultKind = resultKind;
            Description = description;
            TargetNodeId = targetNodeId;
            HitCore = hitCore;
            WasDetected = wasDetected;
        }
    }
}
