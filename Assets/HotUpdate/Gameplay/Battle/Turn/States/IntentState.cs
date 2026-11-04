using System.Threading;
using Cysharp.Threading.Tasks;
using Managers;

namespace Gameplay.Battle.Turn.States
{
    public class IntentState : BattleBaseState
    {
        public IntentState(BattleManager bm) : base(bm) { }

        protected override async UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.RevealEnemyIntent();
            await UniTask.Delay(1500, cancellationToken: ct);
            IsComplete = true;
        }
    }
}
