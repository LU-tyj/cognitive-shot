using Gameplay.Battle.Turn.States;
using Managers;
using Utils.StateMachine;

namespace Gameplay.Battle.Turn
{
    public class TurnFSM : BaseStateMachine
    {
        private readonly CombatInitState _combatInit;
        private readonly IntentState _intent;
        private readonly PlayerTurnState _playerTurn;
        private readonly EnemyTurnState _enemyTurn;
        private readonly BattleEndState _battleEnd;

        public TurnFSM(BattleManager bm)
        {
            _combatInit = new CombatInitState(bm);
            _intent = new IntentState(bm);
            _playerTurn = new PlayerTurnState(bm);
            _enemyTurn = new EnemyTurnState(bm);
            _battleEnd = new BattleEndState(bm);

            // 主线循环
            At(_combatInit, _intent, new FuncPredicate(() => _combatInit.IsComplete));
            At(_intent, _playerTurn, new FuncPredicate(() => _intent.IsComplete));
            At(_playerTurn, _enemyTurn, new FuncPredicate(() => _playerTurn.IsComplete));
            At(_enemyTurn, _intent, new FuncPredicate(() => _enemyTurn.IsComplete));

            // A core can die before its captured death reactions finish. Let the
            // queue reach its settlement boundary before EndBattle clears it.
            Any(_battleEnd, new FuncPredicate(() => bm.IsBattleOver &&
                !bm.ActionQueue.IsRunning && !bm.ActionQueue.IsCollectingSubmission));
        }

        public void StartBattle() => SetState(_combatInit);
    }
}
