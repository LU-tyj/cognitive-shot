using System.Collections.Generic;
using Gameplay.Target;
using Managers;

namespace Gameplay.Battle
{
    /// <summary>核心部署会话源：TargetType=AnyNode，仅己方核心占位节点非法（己方核心互不重复；敌方核心位置对玩家不可见，允许同节点）。</summary>
    public sealed class CoreDeploymentSource : ITargetSource
    {
        public int SourcePlayerId { get; }
        public TargetType TargetType => TargetType.AnyNode;
        public int RequiredCount { get; }
        public ITargetExpander Expander => null;
        public IReadOnlyList<ITargetFilter> Filters { get; }

        public CoreDeploymentSource(int sourcePlayerId, int requiredCount)
        {
            SourcePlayerId = sourcePlayerId;
            RequiredCount = requiredCount;
            Filters = new[] { new EmptyNodeFilter() };
        }
    }

    /// <summary>节点无己方核心即合法。只依赖 Model 核心状态与本地玩家 id（与已选集无关），会话期间 ValidIds 不随点选变化。</summary>
    public sealed class EmptyNodeFilter : ITargetFilter
    {
        public bool IsValid(int candidateEntityId, IReadOnlyCollection<int> selectedIds)
        {
            var BM = BattleManager.Instance;
            var node = BM?.BattlefieldModel?.GetNode(candidateEntityId);
            return node != null && !node.HasSelfCore(BM.LocalPlayerId);
        }

        public ITargetFilter Clone() => new EmptyNodeFilter();
    }
}
