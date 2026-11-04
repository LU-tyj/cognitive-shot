using Cysharp.Threading.Tasks;
using Gameplay.Data;
using Gameplay.Data.Node;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>移动己方核心：from → to。执行期按 ownerPlayerId 在 from 节点取该方核心。</summary>
    public class MoveCoreAction : GameAction
    {
        private readonly int _fromNodeId;
        private readonly int _toNodeId;
        private readonly int _ownerPlayerId;
        private readonly int? _coreId;

        public MoveCoreAction(int fromNodeId, int toNodeId, int ownerPlayerId, int? coreId = null)
        {
            _fromNodeId = fromNodeId;
            _toNodeId = toNodeId;
            _ownerPlayerId = ownerPlayerId;
            _coreId = coreId;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _fromNodeId == _toNodeId) return false;
            var from = ctx.BattleField.GetNode(_fromNodeId);
            var to = ctx.BattleField.GetNode(_toNodeId);
            if (from == null || to == null || from.IsDestroyed || to.IsDestroyed) return false;
            return FindOwnCore(from) != null;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var from = ctx.BattleField.GetNode(_fromNodeId);
            var core = FindOwnCore(from).Value;
            ctx.BattleField.MoveCore(_fromNodeId, _toNodeId, core.CoreId);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"Core#{core.CoreId}: node {_fromNodeId} → {_toNodeId}"));
        }

        private CoreInfo? FindOwnCore(NodeModel node)
        {
            foreach (var core in node.Cores)
                if (core.OwnerPlayerId == _ownerPlayerId && (!_coreId.HasValue || core.CoreId == _coreId.Value))
                    return core;
            return null;
        }
    }
}
