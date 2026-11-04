using Gameplay.Battle.Buff;
using Managers;
using UnityEngine;

namespace Gameplay.Player
{
    /// <summary>
    /// 玩家实体锚点（挂 PlayerGO，对标 EnemyController 持有 EnemyAIRuntime 的模式）：
    /// 持有战斗交互状态（BuffContainer）+ 未来 Run 级属性（GDD §7.1）；
    /// 不持有卡牌资源（CardManager 唯一所有者）。
    /// 初始化由 BattleManager 触发——编排者只触发，实体自初始化。
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        private BuffContainer _buffContainer;

        /// <summary>
        /// BattleManager.Start 调用（LocalPlayerId 就绪后）。
        /// 容器键 = LocalPlayerId，Awake 阶段未知——创建与注册必须在 Initialize 内完成。
        /// </summary>
        public void Initialize(int localPlayerId)
        {

            // BuffManager 为 Run 级（RunManager 持有）：玩家容器跨战斗存活，与玩家 Run 生命周期对齐
            if (RunManager.Instance == null)
                Debug.LogError("[PlayerController] RunManager not found in scene; player buff container not registered");
            else
            {
                RunManager.Instance.InitializePlayer(localPlayerId);
                _buffContainer = RunManager.Instance.BuffManager.GetOrCreateContainer(localPlayerId);
            }
        }
    }
}
