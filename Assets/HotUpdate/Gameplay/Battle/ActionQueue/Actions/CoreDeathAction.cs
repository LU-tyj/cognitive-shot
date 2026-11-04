using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Data.Effect;
using Gameplay.Data;
using Managers;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>Captured death position survives source cleanup. Candidates are evaluated only on execution.</summary>
    public sealed class CoreDeathAction : GameAction
    {
        private readonly int _nodeId;
        private readonly CoreDeathEffectKind _kind;
        private readonly int _owner;
        public CoreDeathAction(int nodeId, CoreDeathEffectKind kind, int owner)
        { _nodeId = nodeId; _kind = kind; _owner = owner; }
        public override bool Validate(GameContext ctx) => ctx.BattleField != null &&
            _nodeId >= 0 && _nodeId < ctx.BattleField.NodeModels.Length;
        public override async UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var center = ctx.BattleField.GetNode(_nodeId);
            var candidates = new List<int>(4);
            // Fixed order: north, east, south, west; exclude center, bounds and destroyed nodes.
            int[] dr = { -1, 0, 1, 0 }, dc = { 0, 1, 0, -1 };
            for (int i = 0; i < 4; i++)
                foreach (var node in ctx.BattleField.NodeModels)
                    if (node.Row == center.Row + dr[i] && node.Col == center.Col + dc[i] && !node.IsDestroyed)
                        candidates.Add(node.NodeId);
            if (candidates.Count == 0)
                return new GameActionResult(GameActionResult.Kind.Skipped, "No valid adjacent nodes at death location");
            if (_kind == CoreDeathEffectKind.BombardRandomAdjacent)
            {
                if (RandomManager.Instance == null)
                    return new GameActionResult(GameActionResult.Kind.Skipped, "Gameplay random source unavailable");
                int index = RandomManager.Instance.GetNextInt(RngSystem.BuffTarget, 0, candidates.Count);
                return await new DamageNodeAction(new[] { candidates[index] }, _owner).ExecuteAsync(ctx);
            }
            // 探查 reports each neighbor separately rather than an aggregated scan count.
            foreach (int id in candidates)
                await new ScanNodeAction(new[] { id }, OverlayType.Ephemeral, presenceOnly: true).ExecuteAsync(ctx);
            return new GameActionResult(GameActionResult.Kind.Success, "Four adjacent nodes scanned one by one");
        }
    }
}
