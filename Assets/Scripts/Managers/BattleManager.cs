using Gameplay.BattleField;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.Turn;
using UnityEngine;
using Utils.EventBus;


namespace Managers
{
    public class BattleManager : SceneSingleton<BattleManager>
    {
        public ActionQueue ActionQueue { get; private set; }
        public BattleFieldModel BattlefieldModel { get; private set; }

        private TurnManager _turnManager;
        private bool _coresDeployed;

        public bool IsBattleOver =>
            _coresDeployed && BattlefieldModel != null &&
            (CountAliveRealCores(0) == 0 || CountAliveRealCores(1) == 0);

        #region Unity Lifecycle

        protected override void Awake()
        {
            base.Awake();
            ActionQueue = new ActionQueue();
            _turnManager = new TurnManager(this);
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
            EventBus<CoresDeployedEvent>.Publish(new CoresDeployedEvent());
            Debug.Log("[BattleManager] 核心部署完成");
        }

        public void RevealEnemyIntent()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.Intent });
            Debug.Log("[BattleManager] Intent: AI 意图已锁定（AIManager 未实现，占位）");
        }

        public void StartPlayerTurn()
        {
            // 接入点：抽牌 + 手牌上限 / 牌库耗尽检查（CardManager 未实现）
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.PlayerTurn });
            Debug.Log("[BattleManager] PlayerTurn: 抽牌 + 子弹（CardManager 未实现，占位）");
        }

        public void EndPlayerTurn()
        {
            BattlefieldModel?.ClearEphemeralAreas();
            // 接入点：子弹未使用不累积，回合结束清零（CardManager 未实现）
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

    // 临时脚手架：确保 Play 模式自动创建 BattleManager。
    // 正式 BattleScene 预放置 BattleManager 后删除本类。
    public static class BattleManagerBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBattleManagerExists()
        {
            if (Object.FindFirstObjectByType<BattleManager>() == null)
                new GameObject("BattleManager").AddComponent<BattleManager>();
        }
    }
}
