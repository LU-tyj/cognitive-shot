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
            BM.ExecuteEnemyTurn();
            // 模拟 AI 行动耗时；AIManager 接入后改为等待其行动序列完成
            await UniTask.Delay(2000, cancellationToken: ct);
            // 接入点：敌方临时效果清除（AIManager 未实现，占位）
            IsComplete = true;
        }
    }
}
