using Cysharp.Threading.Tasks;
using Gameplay.Data;
using Utils.EventBus;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>攻击节点集：按数组顺序逐个摧毁（含核心/假核心），命中信息逐节点发布 AttackResolvedEvent。</summary>
    public class DamageNodeAction : GameAction
    {
        private readonly int[] _nodeIds;

        public DamageNodeAction(int[] nodeIds)
        {
            _nodeIds = nodeIds;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _nodeIds == null || _nodeIds.Length == 0) return false;
            foreach (var id in _nodeIds)
            {
                var node = ctx.BattleField.GetNode(id);
                if (node == null || node.IsDestroyed) return false;
            }
            return true;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            int firstHitCoreNode = -1;
            bool hitCore = false;
            bool wasDetected = false;

            foreach (var id in _nodeIds)
            {
                var node = ctx.BattleField.GetNode(id);
                bool nodeHitCore = node.HasAnyCore;
                bool nodeWasDetected = node.InfoState == InfoState.Detected;
                if (nodeHitCore && firstHitCoreNode < 0) firstHitCoreNode = id;
                hitCore |= nodeHitCore;
                wasDetected |= nodeWasDetected;

                EventBus<AttackResolvedEvent>.Publish(new AttackResolvedEvent
                {
                    TargetNodeId = id,
                    HitCore = nodeHitCore,
                    WasDetected = nodeWasDetected,
                });

                ctx.BattleField.DestroyNode(id);
            }

            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"节点 [{string.Join(",", _nodeIds)}] 已摧毁{(hitCore ? "（命中核心）" : "")}",
                firstHitCoreNode, hitCore, wasDetected));
        }
    }
}
