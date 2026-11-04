using System.Collections.Generic;

namespace Gameplay.Target
{
    /// <summary>锚点扩展器：纯函数——锚点 ID → 展开的 ID 集（选择会话消费，不感知几何）。</summary>
    public interface ITargetExpander
    {
        IReadOnlyList<int> Expand(int anchorId);
    }
}
