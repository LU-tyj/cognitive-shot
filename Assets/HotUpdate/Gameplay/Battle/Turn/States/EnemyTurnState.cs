using System.Threading;
using Cysharp.Threading.Tasks;
using Managers;

namespace Gameplay.Battle.Turn.States
{
    public class EnemyTurnState : BattleBaseState
    {
        public EnemyTurnState(BattleManager bm) : base(bm) { }

        protected override async UniTask ExecuteAsync(CancellationToken ct)
        {
            // 广播敌方行动阶段事件后等待行动队列排空（等价于等待敌方行动序列完成）
            await BM.ExecuteEnemyTurn(ct);
            IsComplete = true;
        }
    }
}
