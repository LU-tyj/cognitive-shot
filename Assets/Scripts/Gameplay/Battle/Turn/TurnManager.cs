using Gameplay.Battle.Turn.States;
using Managers;

namespace Gameplay.Battle.Turn
{
    public enum TurnPhase
    {
        CombatInit,
        Intent,
        PlayerTurn,
        EnemyTurn,
        BattleEnd
    }
    
    public class TurnManager
    {
        private readonly TurnFSM _fsm;
        private bool _battleRunning;

        public BattleBaseState CurrentState => _fsm.CurrentState as BattleBaseState;

        public TurnManager(BattleManager bm)
        {
            _fsm = new TurnFSM(bm);
        }

        public void StartBattle()
        {
            _battleRunning = true;
            _fsm.StartBattle();
        }

        public void Update()
        {
            if (_battleRunning) _fsm.Update();
        }
    }
}
