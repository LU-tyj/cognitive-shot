using System.Threading;
using Cysharp.Threading.Tasks;
using Managers;
using Utils.EventBus;

namespace Gameplay.Battle.Turn.States
{
    public class CombatInitState : BattleBaseState
    {
        private EventBinding<CoresDeployedEvent> _binding;

        public CombatInitState(BattleManager bm) : base(bm) { }

        public override void OnEnter()
        {
            _binding = new EventBinding<CoresDeployedEvent>(_ => IsComplete = true);
            EventBus<CoresDeployedEvent>.Subscribe(_binding);
            base.OnEnter();
        }

        public override void OnExit()
        {
            EventBus<CoresDeployedEvent>.Unsubscribe(_binding);
            base.OnExit();
        }

        protected override UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.InitBattle();
            return UniTask.CompletedTask;
        }
    }
}
