using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gameplay.Data;
using Managers;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>Fixed node-id enumeration, without replacement. Empty candidates consume no RNG.</summary>
    public sealed class RandomNodeAction : GameAction
    {
        private readonly bool _scan;
        private readonly int _count;
        private readonly int _ownerPlayerId;
        public RandomNodeAction(bool scan, int count, int ownerPlayerId)
        { _scan = scan; _count = count; _ownerPlayerId = ownerPlayerId; }
        public override bool Validate(GameContext ctx) => ctx.BattleField != null && _count > 0 && RandomManager.Instance != null;
        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var pool = new List<int>();
            foreach (var node in ctx.BattleField.NodeModels)
                if (!node.IsDestroyed) pool.Add(node.NodeId);
            pool.Sort();
            var targets = new List<int>();
            for (int i = 0; i < _count && pool.Count > 0; i++)
            {
                int index = RandomManager.Instance.GetNextInt(RngSystem.CardTarget, 0, pool.Count);
                targets.Add(pool[index]);
                pool.RemoveAt(index);
            }
            if (targets.Count == 0)
                return UniTask.FromResult(new GameActionResult(GameActionResult.Kind.Success, "No valid random nodes"));
            IGameAction action = _scan
                ? new ScanNodeAction(targets.ToArray(), OverlayType.Ephemeral)
                : new DamageNodeAction(targets.ToArray(), _ownerPlayerId);
            return action.ExecuteAsync(ctx);
        }
    }
}
