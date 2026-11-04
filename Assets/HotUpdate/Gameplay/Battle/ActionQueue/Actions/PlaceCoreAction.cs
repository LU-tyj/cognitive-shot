using Cysharp.Threading.Tasks;
using Data.Buff;
using Data.Card;
using Gameplay.Battle.Buff;
using Gameplay.Data;
using Managers;

namespace Gameplay.Battle.ActionQueue.Actions
{
    public sealed class PlaceCoreAction : GameAction
    {
        private readonly int[] _nodes;
        private readonly int _owner;
        private readonly bool _real;
        private readonly CardSuit _color;
        private readonly BuffDataSo[] _buffs;
        public PlaceCoreAction(int[] nodes, int owner, bool real, CardSuit color, BuffDataSo[] buffs)
        { _nodes = nodes; _owner = owner; _real = real; _color = color; _buffs = buffs; }
        private static BuffManager Buffs(GameContext ctx) => ctx.Buffs ?? BattleManager.Instance?.BuffManager;
        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _nodes == null || _nodes.Length == 0 || _buffs == null) return false;
            if (_buffs.Length > 0 && Buffs(ctx) == null) return false;
            foreach (var buff in _buffs) if (buff == null) return false;
            foreach (var id in _nodes)
                if (id < 0 || id >= ctx.BattleField.NodeModels.Length || ctx.BattleField.GetNode(id).IsDestroyed) return false;
            return true;
        }
        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var manager = Buffs(ctx);
            manager?.GetOrCreateContainer(_owner);
            foreach (var nodeId in _nodes)
            {
                int coreId = ctx.BattleField.AllocateCoreId();
                ctx.BattleField.PlaceCore(nodeId, new CoreInfo
                    { CoreId = coreId, OwnerPlayerId = _owner, IsReal = _real, Color = _color });
                foreach (var buff in _buffs)
                    manager.AddBuff(buff.CreateRuntime(_owner, _owner, coreId), BuffScope.Battle);
            }
            return UniTask.FromResult(new GameActionResult(GameActionResult.Kind.Success, "Core and bound buffs placed"));
        }
    }
}
