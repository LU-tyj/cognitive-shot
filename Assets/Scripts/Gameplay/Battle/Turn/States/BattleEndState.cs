using System.Threading;
using Cysharp.Threading.Tasks;
using Managers;

namespace Gameplay.Battle.Turn.States
{
    public class BattleEndState : BattleBaseState
    {
        public BattleEndState(BattleManager bm) : base(bm) { }

        protected override async UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.EndBattle();
            // 结算演出占位
            await UniTask.Delay(2000, cancellationToken: ct);
            // 终止状态：不设 IsComplete，FSM 不再流转
        }
    }
}
