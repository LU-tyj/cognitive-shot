using System.Threading;
using Cysharp.Threading.Tasks;
using Managers;
using Utils.EventBus;

namespace Gameplay.Battle.Turn.States
{
    public class PlayerTurnState : BattleBaseState
    {
        private EventBinding<PlayerTurnEndRequestedEvent> _binding;

        public PlayerTurnState(BattleManager bm) : base(bm) { }

        public override void OnEnter()
        {
            _binding = new EventBinding<PlayerTurnEndRequestedEvent>(_ => IsComplete = true);
            EventBus<PlayerTurnEndRequestedEvent>.Subscribe(_binding);
            base.OnEnter();
        }

        public override void OnExit()
        {
            BM.OnPlayerTurnExited();
            EventBus<PlayerTurnEndRequestedEvent>.Unsubscribe(_binding);
            base.OnExit();
        }

        protected override UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.StartPlayerTurn();
            return UniTask.CompletedTask;
        }
    }
}
