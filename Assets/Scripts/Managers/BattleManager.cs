using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Gameplay.Battle;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.Buff;
using Gameplay.Battle.Turn;
using Gameplay.Data;
using Gameplay.Enemy.EnemyAI;
using Gameplay.Player;
using Gameplay.Card.Runtime;
using Gameplay.Battle.Turn.States;
using Gameplay.Target;
using UnityEngine;
using Utils.EventBus;


namespace Managers
{
    public class BattleManager : SceneSingleton<BattleManager>
    {
        [SerializeField, Min(1)] private int _retrieveCost = EmberManager.DefaultRetrieveCost;

        public ActionQueue ActionQueue { get; private set; }
        public BattleFieldModel BattlefieldModel { get; private set; }
        public ProbabilityManager ProbabilityManager { get; private set; }
        public BuffManager BuffManager { get; private set; }
        public int LocalPlayerId { get; private set; }
        public int PlayerRemainingCores => CountAliveRealCores(LocalPlayerId);
        public int EnemyRemainingCores => CountAliveRealCores(1 - LocalPlayerId);

        public bool CanPlayerAct => _turnManager?.CurrentState is PlayerTurnState && !IsBattleOver &&
            RunManager.Instance != null && !RunManager.Instance.IsRunOver;

        public int Ember => _emberManager != null ? _emberManager.Ember : 0;
        public int RetrieveCost
        {
            get => _retrieveCost;
            set
            {
                _retrieveCost = Mathf.Max(1, value);
                if (_emberManager != null) _emberManager.RetrieveCost = _retrieveCost;
            }
        }

        public bool CanRetrieveCards => CanPlayerAct &&
            ActionQueue != null && !ActionQueue.IsRunning && !ActionQueue.IsCollectingSubmission &&
            CardPlayer.Instance?.IsBusy != true && _emberManager?.CanRetrieve == true &&
            CardManager.Instance != null && CardManager.Instance.DiscardCount > 0 &&
            CardManager.Instance.HandCount < CardManager.Instance.MaxHandSize;

        private int CoreCountPerSide => Prototype.PrototypeMatchSettings.CoresPerSide;
        private int _nextCoreId = 1;

        private TurnManager _turnManager;
        private EmberManager _emberManager;
        private GameContext _context;
        private PlayerController _playerController;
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
            _emberManager = new EmberManager(RetrieveCost);
        }

        private void OnValidate() => RetrieveCost = _retrieveCost;

        protected override void OnDestroy()
        {
            CardPlayer.Instance?.CancelPendingPlay();
            BuffManager?.SetQueue(null);                    // 队列随战斗销毁：断开引用防悬垂
            BuffManager?.ClearScope(BuffScope.Battle);      // 清场兜底：EndBattle 未走通时 Battle 域不残留（Run 域归 RunManager）
            ActionQueue?.Clear();
            _emberManager?.Dispose();
            ProbabilityManager?.Dispose();
            base.OnDestroy();
        }

        private System.Collections.IEnumerator Start()
        {
            if (Prototype.PrototypeMatchSettings.SetupPending) yield break;
            while (CardManager.Instance != null && !CardManager.Instance.IsInitializationComplete)
                yield return null;
            if (CardManager.Instance != null && !CardManager.Instance.IsReady)
            {
                Debug.LogError("[BattleManager] Card initialization failed; battle cannot start.");
                yield break;
            }

            var controller = FindFirstObjectByType<BattleFieldController>();
            if (controller == null)
            {
                Debug.LogError("[BattleManager] BattleFieldController not found in scene; battle cannot start");
                yield break;
            }

            controller.Initialize();
            BattlefieldModel = controller.Model;
            _context.BattleField = controller.Model;
            LocalPlayerId = controller.LocalPlayerId;
            // BuffManager 为 Run 级（RunManager 持有），战斗只取引用并注入队列（Awake 构造早于 Start，跨场景存活不受影响）
            var runManager = RunManager.Instance;
            if (runManager == null)
                Debug.LogError("[BattleManager] RunManager not found in scene; buff system unavailable");
            else
            {
                BuffManager = runManager.BuffManager;
                _context.Buffs = BuffManager;
                BuffManager.SetQueue(ActionQueue);
            }
            // 玩家容器由 PlayerController 自初始化：容器键 = LocalPlayerId，须在 Id 就绪后创建注册（Awake 时未知）
            _playerController = FindFirstObjectByType<PlayerController>();
            if (_playerController == null)
                Debug.LogError("[BattleManager] PlayerController not found in scene; player buff container not registered");
            else
                _playerController.Initialize(LocalPlayerId);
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
            InitCore(CoreCountPerSide);
            ProbabilityManager?.Dispose();
            ProbabilityManager = new ProbabilityManager(BattlefieldModel, CoreCountPerSide);
            Debug.Log("[BattleManager] CombatInit: enemy cores placed, waiting for player deployment");
        }

        public void OnCoresDeployed()
        {
            _coresDeployed = true;
            _emberManager?.Reset(); // 发布事件前同步清零：BM 重置自己持有的战斗级数据属组合根职责
            EventBus<CoresDeployedEvent>.Publish(new CoresDeployedEvent());
            Debug.Log("[BattleManager] Core deployment complete");
        }

        /// <summary>
        /// 余烬取回：行动门控 → EmberManager 校验并扣费 → CardManager 区域转移，失败不扣费。
        /// </summary>
        public bool TryRetrieveCard(int cardId)
        {
            return CanRetrieveCards && _emberManager.TryRetrieve(cardId);
        }

        public void RevealEnemyIntent()
        {
            EventBus<EnemyIntentPhaseEvent>.Publish(new EnemyIntentPhaseEvent());
            Debug.Log("[BattleManager] Intent: intent phase broadcast, enemy revealed and locked this turn's intent");
        }

        public void StartPlayerTurn()
        {
            EventBus<PlayerTurnStartedEvent>.Publish(new PlayerTurnStartedEvent { PlayerId = LocalPlayerId });
            Debug.Log("[BattleManager] PlayerTurn: draw + bullet (CardManager handles via event subscription)");
        }

        /// <summary>纯广播。非 PlayerTurn 时该事件无监听者，天然无操作。</summary>
        public void EndPlayerTurn()
        {
            if (ActionQueue.IsRunning || ActionQueue.IsCollectingSubmission) return;
            CardPlayer.Instance?.CancelPendingPlay();
            EventBus<PlayerTurnEndRequestedEvent>.Publish(new PlayerTurnEndRequestedEvent());
            Debug.Log("[BattleManager] Player turn end request broadcast");
        }

        /// <summary>玩家回合出口（PlayerTurnState.OnExit 调用）：清理回合级 Ephemeral + 广播回合结束事实。</summary>
        public void OnPlayerTurnExited()
        {
            CardPlayer.Instance?.CancelPendingPlay();
            BattlefieldModel?.ClearEphemeralAreas();
            EventBus<PlayerTurnEndedEvent>.Publish(new PlayerTurnEndedEvent { PlayerId = LocalPlayerId });
        }

        /// <summary>
        /// 广播敌方行动阶段事件并等待队列排空。EnemyController 的事件处理器同步完成 GA 入队
        /// （ExecuteIntent 的入队循环先于任何 await），故队列排空即等价于敌方行动序列完成。
        /// </summary>
        public async UniTask ExecuteEnemyTurn(CancellationToken ct)
        {
            EventBus<EnemyTurnPhaseEvent>.Publish(new EnemyTurnPhaseEvent());
            await UniTask.WaitWhile(() => ActionQueue.IsRunning, cancellationToken: ct);
        }

        public void EndBattle()
        {
            CardPlayer.Instance?.CancelPendingPlay();
            ActionQueue.Clear();
            bool playerWin = CountAliveRealCores(1) == 0;
            BuffManager?.ClearScope(BuffScope.Battle);   // 两侧容器 Battle 域清空，容器与 Run 域 buff 保留
            Debug.Log($"[BattleManager] BattleEnd: {(playerWin ? "Victory" : "Defeat")}");
        }

        #endregion

        #region 核心部署（CombatInit）

        private void InitCore(int count)
        {
            PlaceEnemyCores(count);
            RunPlayerDeploymentAsync(count).Forget();
        }

        private void PlaceEnemyCores(int count)
        {
            int enemyId = 1 - LocalPlayerId;
            foreach (var nodeId in PickDistinctEmptyNodes(count))
                BattlefieldModel.PlaceCore(nodeId, new CoreInfo
                    { OwnerPlayerId = enemyId, CoreId = _nextCoreId++, IsReal = true });
        }

        private async UniTask RunPlayerDeploymentAsync(int count)
        {
            int placed = 0;
            try
            {
                TargetResult result;
                if (TargetSelector.Instance == null)
                    throw new OperationCanceledException();   // 会话不可用 → 走随机兜底
                result = await TargetSelector.Instance.BeginTargetingAsync(new TargetingSessionRequest
                {
                    Source = new CoreDeploymentSource(LocalPlayerId, count),
                    Reason = TargetingReason.Deploy,
                    HasCost = false,
                    ArrowOrigin = null,
                });
                foreach (var target in result.Targets)
                {
                    BattlefieldModel.PlaceCore(target.EntityId, new CoreInfo
                        { OwnerPlayerId = LocalPlayerId, CoreId = _nextCoreId++, IsReal = true });
                    placed++;
                }
            }
            catch (OperationCanceledException) { }   // 右键取消 → 随机补足

            if (placed < count)
                foreach (var nodeId in PickDistinctEmptyNodes(count - placed))
                    BattlefieldModel.PlaceCore(nodeId, new CoreInfo
                        { OwnerPlayerId = LocalPlayerId, CoreId = _nextCoreId++, IsReal = true });

            OnCoresDeployed();
        }

        /// <summary>Fisher-Yates 洗牌空节点索引后取前 count 个。纯随机，不可重放。</summary>
        private List<int> PickDistinctEmptyNodes(int count)
        {
            var pool = new List<int>();
            foreach (var node in BattlefieldModel.NodeModels)
                if (!node.IsDestroyed && !node.HasAnyCore)
                    pool.Add(node.NodeId);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = RandomInt(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            return pool.GetRange(0, count);
        }

        private static int RandomInt(int min, int max)
            => RandomManager.Instance != null
                ? RandomManager.Instance.GetPureInt(min, max)
                : UnityEngine.Random.Range(min, max);

        #endregion

        

        #region 私有辅助方法
        /// <summary>队列结算点的胜负判定委托：复用 IsBattleOver（含部署守卫，部署前不判定战斗结束）。</summary>
        private bool IsBattleOverCheck(GameContext ctx) => IsBattleOver;
        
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
