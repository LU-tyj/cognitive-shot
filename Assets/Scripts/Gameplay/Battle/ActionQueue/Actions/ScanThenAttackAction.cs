using System;
using Cysharp.Threading.Tasks;
using Data.Card;
using Gameplay.Card;
using Gameplay.Card.Runtime;
using Gameplay.Data;
using Gameplay.Target;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>瞄准：commit payment once, reveal the scan, then ask for the attack target.</summary>
    public sealed class ScanThenAttackAction : GameAction
    {
        private readonly int _scanNodeId;
        private readonly int _ownerPlayerId;
        private bool _cancelled;
        private TargetSelector _selector;
        public ScanThenAttackAction(int scanNodeId, int ownerPlayerId)
        { _scanNodeId = scanNodeId; _ownerPlayerId = ownerPlayerId; }
        public override bool Validate(GameContext ctx) => new ScanNodeAction(new[] { _scanNodeId }, OverlayType.Ephemeral).Validate(ctx);
        public override async UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            await new ScanNodeAction(new[] { _scanNodeId }, OverlayType.Ephemeral).ExecuteAsync(ctx);
            // Give the board a frame to show the revealed result before accepting the second selection.
            await UniTask.NextFrame();
            _selector = TargetSelector.Instance;
            if (_cancelled || _selector == null)
                return new GameActionResult(GameActionResult.Kind.Success, "Scan done; attack skipped");
            var spec = new TargetSpec(TargetType.AnyNode, SelectionMode.Targeted, 1);
            try
            {
                var result = await _selector.BeginTargetingAsync(new TargetingSessionRequest
                {
                    Source = new CardTargetSource(_ownerPlayerId, spec, null),
                    Reason = TargetingReason.Effect,
                    HasCost = true
                });
                if (_cancelled || result.TargetIds.Count != 1)
                    return new GameActionResult(GameActionResult.Kind.Success, "Scan done; attack skipped");
                var damage = new DamageNodeAction(new[] { result.TargetIds[0] }, _ownerPlayerId);
                return damage.Validate(ctx) ? await damage.ExecuteAsync(ctx)
                    : new GameActionResult(GameActionResult.Kind.Success, "Scan done; attack target invalid");
            }
            catch (OperationCanceledException)
            { return new GameActionResult(GameActionResult.Kind.Success, "Scan done; player cancelled the attack (paid costs are not refunded)"); }
            finally { _selector = null; }
        }
        public override void Cancel(GameContext ctx)
        { _cancelled = true; _selector?.Cancel(); }
    }
}
