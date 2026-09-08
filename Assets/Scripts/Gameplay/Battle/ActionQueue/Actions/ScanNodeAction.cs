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

        public ScanNodeAction(int[] nodeIds, OverlayType type)
        {
            _nodeIds = nodeIds;
            _type = type;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _nodeIds == null || _nodeIds.Length == 0) return false;
            return _nodeIds.All(id => !ctx.BattleField.GetNode(id).IsDestroyed);
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var nodes = _nodeIds.Select(id => ctx.BattleField.GetNode(id)).ToArray();
            int coreCount = ctx.BattleField.CountCoresInNodes(nodes);
            ctx.BattleField.AddScanArea(nodes, _type, coreCount);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"扫描 {_nodeIds.Length} 节点, 类型 {_type}, 发现核心 {coreCount}"));
        }
    }
}
