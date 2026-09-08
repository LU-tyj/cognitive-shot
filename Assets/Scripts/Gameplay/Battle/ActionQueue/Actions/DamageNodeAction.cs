using Cysharp.Threading.Tasks;
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>攻击节点：命中即摧毁（含核心/假核心）。</summary>
    public class DamageNodeAction : GameAction
    {
        private readonly int _nodeId;

        public DamageNodeAction(int nodeId)
        {
            _nodeId = nodeId;
        }

        public override bool Validate(GameContext ctx)
        {
            return ctx.BattleField != null && !ctx.BattleField.GetNode(_nodeId).IsDestroyed;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var node = ctx.BattleField.GetNode(_nodeId);
            bool wasDetected = node.InfoState == InfoState.Detected;
            bool hitCore = node.HasAnyCore;
            ctx.BattleField.DestroyNode(_nodeId);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"节点 {_nodeId} 已摧毁{(hitCore ? "（命中核心）" : "")}",
                _nodeId, hitCore, wasDetected));
        }
    }
}
