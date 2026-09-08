using Gameplay.Battle;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.Turn;
using Gameplay.Data;
using UnityEngine;
using Utils.EventBus;


namespace Managers
{
    public class BattleManager : SceneSingleton<BattleManager>
    {
        public ActionQueue ActionQueue { get; private set; }
        public BattleFieldModel BattlefieldModel { get; private set; }
        public int LocalPlayerId { get; private set; }

        public int Ember => _emberManager != null ? _emberManager.Ember : 0;

        private TurnManager _turnManager;
        private EmberManager _emberManager;
        private GameContext _context;
        private bool _coresDeployed;

        public bool IsBattleOver =>
            _coresDeployed && BattlefieldModel != null &&
            (CountAliveRealCores(0) == 0 || CountAliveRealCores(1) == 0);

        #region Unity Lifecycle

        protected override void Awake()
        {
            base.Awake();
            _context = new GameContext();
            ActionQueue = new ActionQueue(_context, IsBattleOverCheck);
            _turnManager = new TurnManager(this);
            _emberManager = new EmberManager();
        }

        protected override void OnDestroy()
        {
            ActionQueue?.Clear();
            _emberManager?.Dispose();
            base.OnDestroy();
        }

        private void Start()
        {
            var controller = FindFirstObjectByType<BattleFieldController>();
            if (controller == null)
            {
                Debug.LogError("[BattleManager] 场景中未找到 BattleFieldController，战斗无法启动");
                return;
            }

            BattlefieldModel = controller.Model;
            _context.BattleField = controller.Model;
            LocalPlayerId = controller.LocalPlayerId;
            _turnManager.StartBattle();
        }

        private void Update()
        {
            _turnManager.Update();
        }

        #endregion

        #region State 调用方法

        public void InitBattle()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.CombatInit });
            Debug.Log("[BattleManager] CombatInit: 请部署双方核心后点击「部署完成」");
        }

        public void OnCoresDeployed()
        {
            _coresDeployed = true;
            _emberManager?.Reset(); // 发布事件前同步清零：BM 重置自己持有的战斗级数据属组合根职责
            EventBus<CoresDeployedEvent>.Publish(new CoresDeployedEvent());
            Debug.Log("[BattleManager] 核心部署完成");
        }

        /// <summary>
        /// 余烬取回：EmberManager 校验（余烬 ≥4 + 己方回合）→ CardManager 区域转移，失败无副作用。
        /// </summary>
        public bool TryRetrieveCard(int cardId)
        {
            return _emberManager != null && _emberManager.TryRetrieve(cardId);
        }

        public void RevealEnemyIntent()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.Intent });
            Debug.Log("[BattleManager] Intent: AI 意图已锁定（AIManager 未实现，占位）");
        }

        public void StartPlayerTurn()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.PlayerTurn });
            Debug.Log("[BattleManager] PlayerTurn: 抽牌 + 子弹（CardManager 订阅事件处理）");
        }

        public void EndPlayerTurn()
        {
            BattlefieldModel?.ClearEphemeralAreas();
            EventBus<PlayerTurnEndRequestedEvent>.Publish(new PlayerTurnEndRequestedEvent());
            Debug.Log("[BattleManager] 玩家回合结束");
        }

        public void ExecuteEnemyTurn()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.EnemyTurn });
            Debug.Log("[BattleManager] EnemyTurn: AI 行动序列（AIManager 未实现，占位）");
        }

        public void EndBattle()
        {
            bool playerWin = CountAliveRealCores(1) == 0;
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.BattleEnd });
            EventBus<BattleEndedEvent>.Publish(new BattleEndedEvent { PlayerWin = playerWin });
            Debug.Log($"[BattleManager] BattleEnd: {(playerWin ? "胜利" : "失败")}");
        }

        #endregion

        /// <summary>队列结算点的胜负判定委托：复用 IsBattleOver（含部署守卫，部署前不判定战斗结束）。</summary>
        private bool IsBattleOverCheck(GameContext ctx) => IsBattleOver;

        #region 私有辅助方法

        private int CountAliveRealCores(int ownerPlayerId)
        {
            if (BattlefieldModel == null) return 0;
            int count = 0;
            foreach (var node in BattlefieldModel.NodeModels)
            {
                if (node.IsDestroyed) continue;
                foreach (var core in node.Cores)
                    if (core.OwnerPlayerId == ownerPlayerId && core.IsReal)
                        count++;
            }

            return count;
        }

        #endregion

    }
}
