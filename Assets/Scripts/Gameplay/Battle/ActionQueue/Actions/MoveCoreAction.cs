using Cysharp.Threading.Tasks;
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>移动核心：from → to。</summary>
    public class MoveCoreAction : GameAction
    {
        private readonly int _fromNodeId;
        private readonly int _toNodeId;
        private readonly int _coreId;

        public MoveCoreAction(int fromNodeId, int toNodeId, int coreId)
        {
            _fromNodeId = fromNodeId;
            _toNodeId = toNodeId;
            _coreId = coreId;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _fromNodeId == _toNodeId) return false;
            var from = ctx.BattleField.GetNode(_fromNodeId);
            var to = ctx.BattleField.GetNode(_toNodeId);
            return !from.IsDestroyed && !to.IsDestroyed && from.FindCore(_coreId);
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            ctx.BattleField.MoveCore(_fromNodeId, _toNodeId, _coreId);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"Core#{_coreId}: 节点 {_fromNodeId} → {_toNodeId}"));
        }
    }
}
