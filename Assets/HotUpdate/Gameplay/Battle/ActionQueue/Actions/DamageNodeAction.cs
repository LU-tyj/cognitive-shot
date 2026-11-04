using Cysharp.Threading.Tasks;
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>攻击节点集：按数组顺序逐个摧毁（含核心/假核心）。命中事件由 BattleFieldModel.DestroyNode 发布。</summary>
    public class DamageNodeAction : GameAction
    {
        private readonly int[] _nodeIds;
        private readonly int? _attackerPlayerId;

        public DamageNodeAction(int[] nodeIds, int? attackerPlayerId = null)
        {
            _nodeIds = nodeIds;
            _attackerPlayerId = attackerPlayerId;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _nodeIds == null || _nodeIds.Length == 0) return false;
            foreach (var id in _nodeIds)
            {
                if (id < 0 || id >= ctx.BattleField.NodeModels.Length) continue;
                var node = ctx.BattleField.GetNode(id);
                if (node != null && !node.IsDestroyed) return true;
            }
            return false;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            int firstHitCoreNode = -1;
            bool hitCore = false;
            bool wasDetected = false;

            foreach (var id in _nodeIds)
            {
                if (id < 0 || id >= ctx.BattleField.NodeModels.Length) continue;
                var node = ctx.BattleField.GetNode(id);
                // A payment reaction or an earlier target can invalidate one target.
                // Preserve the remaining targets and their original action order.
                if (node == null || node.IsDestroyed) continue;
                bool nodeHitCore = node.HasAnyCore;
                bool nodeWasDetected = node.InfoState == InfoState.Detected;
                if (nodeHitCore && firstHitCoreNode < 0) firstHitCoreNode = id;
                hitCore |= nodeHitCore;
                wasDetected |= nodeWasDetected;

                ctx.BattleField.DestroyNode(id, _attackerPlayerId);
            }

            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"Nodes [{string.Join(",", _nodeIds)}] destroyed{(hitCore ? " (core hit)" : "")}",
                firstHitCoreNode, hitCore, wasDetected));
        }
    }
}
