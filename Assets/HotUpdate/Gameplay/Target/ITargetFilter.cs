using System.Collections.Generic;

namespace Gameplay.Target
{
    /// <summary>目标约束过滤器（纯函数）。由数据装配方构造；TargetResolver 对候选逐一调用。
    /// selectedIds = 会话已选集合（动态约束重判用，静态过滤器可忽略）。</summary>
    public interface ITargetFilter
    {
        bool IsValid(int candidateEntityId, IReadOnlyCollection<int> selectedIds);
        ITargetFilter Clone();
    }
}
