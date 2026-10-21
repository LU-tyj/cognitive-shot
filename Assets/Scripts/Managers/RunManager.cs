using Gameplay.Battle.Buff;
using UnityEngine;

namespace Managers
{
    /// <summary>
    /// Run 级组合根（SceneSingleton）：持有跨战斗存活的 Run 域管理器（BuffManager，未来：Run 状态 / 玩家属性）。
    /// 当前单场景阶段与战斗同场景；Multi-Scene 落地后移入 Run 持久场景，战斗场景按场 additive 加载。
    /// </summary>
    public class RunManager : SceneSingleton<RunManager>
    {
        public BuffManager BuffManager { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            BuffManager = new BuffManager();
        }

        protected override void OnDestroy()
        {
            BuffManager?.ClearAll();   // Run 结束：容器与事件桶全清
            BuffManager?.Dispose();    // 路由退订（防 Run 重开后幽灵订阅）
            base.OnDestroy();
        }
    }
}
