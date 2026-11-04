using System.Linq;
using Cysharp.Threading.Tasks;
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>扫描指定节点集，添加叠层并返回核心总数。</summary>
    public class ScanNodeAction : GameAction
    {
        private readonly int[] _nodeIds;
        private readonly OverlayType _type;
        private readonly bool _presenceOnly;

        public ScanNodeAction(int[] nodeIds, OverlayType type, bool presenceOnly = false)
        {
            _nodeIds = nodeIds;
            _type = type;
            _presenceOnly = presenceOnly;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _nodeIds == null || _nodeIds.Length == 0) return false;
            return _nodeIds.Any(id => id >= 0 && id < ctx.BattleField.NodeModels.Length &&
                !ctx.BattleField.GetNode(id).IsDestroyed);
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var nodes = _nodeIds.Where(id => id >= 0 && id < ctx.BattleField.NodeModels.Length)
                .Select(id => ctx.BattleField.GetNode(id)).Where(node => !node.IsDestroyed).ToArray();
            if (nodes.Length == 0)
                return UniTask.FromResult(new GameActionResult(GameActionResult.Kind.Skipped, "No valid scan nodes"));
            int coreCount = ctx.BattleField.CountCoresInNodes(nodes);
            ctx.BattleField.AddScanArea(nodes, _type, coreCount, _presenceOnly);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"Scanned {_nodeIds.Length} nodes, type {_type}, cores found {(_presenceOnly ? (coreCount > 0 ? 1 : 0) : coreCount)}"));
        }
    }
}
