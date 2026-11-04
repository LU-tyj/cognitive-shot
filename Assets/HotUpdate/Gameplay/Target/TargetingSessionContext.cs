using System.Collections.Generic;

namespace Gameplay.Target
{
    /// <summary>选择会话视图上下文（target-system-architecture.md §5.2）。</summary>
    public sealed class TargetingSessionContext
    {
        public TargetingReason Reason { get; }
        public ITargetSource Source { get; }
        public HashSet<int> ValidIds { get; } = new();
        public List<int> SelectedIds { get; } = new();
        public int FocusedId { get; set; } = -1;

        public TargetingSessionContext(TargetingReason reason, ITargetSource source)
        {
            Reason = reason;
            Source = source;
        }
    }
}
