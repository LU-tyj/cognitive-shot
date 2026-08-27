using System.Collections.Generic;
using Data.Card;

namespace Gameplay.Target
{
    /// <summary>目标约束（纯数据）。解释权归 TargetResolver / CostSystem，TargetSelector 只传递（D34）。
    /// Q4：AdjacentToEntityId 已移除——核心位移改为随机移动（D39），邻接约束无消费方。</summary>
    public sealed class TargetConstraint
    {
        public IReadOnlyList<CardSuit> RequiredSuits { get; }
        public int ExcludeEntityId { get; }

        public static TargetConstraint None { get; } = new TargetConstraint();

        public TargetConstraint(IReadOnlyList<CardSuit> requiredSuits = null, int excludeEntityId = -1)
        {
            RequiredSuits = requiredSuits ?? System.Array.Empty<CardSuit>();
            ExcludeEntityId = excludeEntityId;
        }
    }
}
