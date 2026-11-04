using Cysharp.Threading.Tasks;
using Data.Enemy;
using Gameplay.Battle.Buff;
using Managers;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Enemy.EnemyAI
{
    /// <summary>
    /// 敌方 AI 入口（挂敌人身上，仿 CardView 持有 CardHandler 的模式持有 EnemyAIRuntime）。
    /// 门面只广播阶段事件：意图阶段事件 → GetNextIntent；敌方回合事件 → ExecuteIntent。
    /// </summary>
    public class EnemyController : MonoBehaviour
    {
        [Tooltip("敌方行为配置资产（Create → Data/Enemy/EnemyAI）")]
        [SerializeField] private EnemyAIDataSo _data;

        private EnemyAIRuntime _runtime;
        private BuffContainer _buffContainer;
        private EventBinding<EnemyIntentPhaseEvent> _onIntentPhase;
        private EventBinding<EnemyTurnPhaseEvent> _onTurnPhase;

        private void Awake()
        {
            _onIntentPhase = new EventBinding<EnemyIntentPhaseEvent>(_ => OnIntentPhase());
            _onTurnPhase = new EventBinding<EnemyTurnPhaseEvent>(_ => OnTurnPhase());
            EventBus<EnemyIntentPhaseEvent>.Subscribe(_onIntentPhase);
            EventBus<EnemyTurnPhaseEvent>.Subscribe(_onTurnPhase);
        }

        private void OnDestroy()
        {
            EventBus<EnemyIntentPhaseEvent>.Unsubscribe(_onIntentPhase);
            EventBus<EnemyTurnPhaseEvent>.Unsubscribe(_onTurnPhase);
            _runtime?.Dispose();
            _runtime = null;
        }

        private void OnIntentPhase()
        {
            if (_data == null)
            {
                Debug.LogWarning("[EnemyController] EnemyAIDataSo not configured, skipping this turn's intent");
                return;
            }
            if (_runtime == null && !TryBuildRuntime()) return;
            _runtime.GetNextIntent();
        }

        private void OnTurnPhase()
        {
            _runtime?.ExecuteIntent().Forget();
        }

        private bool TryBuildRuntime()
        {
            var battleManager = BattleManager.Instance;
            if (battleManager == null || battleManager.BattlefieldModel == null ||
                battleManager.ProbabilityManager == null || battleManager.ActionQueue == null)
            {
                Debug.LogWarning("[EnemyController] BattleManager not ready, skipping this turn's intent");
                return false;
            }

            // 敌方容器与运行时一并懒构建：首回合意图展示先于一切出牌，玩家授予敌方 buff 时容器必已注册
            if (_buffContainer == null && battleManager.BuffManager != null)
            {
                _buffContainer = battleManager.BuffManager.GetOrCreateContainer(1 - battleManager.LocalPlayerId);
            }

            _runtime = new EnemyAIRuntime(
                _data,
                1 - battleManager.LocalPlayerId,
                battleManager.ActionQueue,
                battleManager.BattlefieldModel,
                battleManager.ProbabilityManager);
            return true;
        }
    }
}
