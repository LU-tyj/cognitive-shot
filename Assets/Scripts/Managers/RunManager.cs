using Gameplay.Battle.Buff;
using Data.Buff;
using UnityEngine;
using Utils.EventBus;
using Gameplay.Card.Modifiers;

namespace Managers
{
    /// <summary>
    /// Run 级组合根（SceneSingleton）：持有跨战斗存活的 Run 域管理器（BuffManager，未来：Run 状态 / 玩家属性）。
    /// 当前单场景阶段与战斗同场景；Multi-Scene 落地后移入 Run 持久场景，战斗场景按场 additive 加载。
    /// </summary>
    public class RunManager : SceneSingleton<RunManager>
    {
        [SerializeField] private BuffEventDataSo _buffEvents;
        [SerializeField, Min(1)] private int _initialHp = 25;
        private int _playerId = -1;
        public int CurrentHp { get; private set; }
        public bool IsRunOver => CurrentHp <= 0;
        public CardModifierManager CardModifierManager => BuffManager.Modifiers;
        public CardResolver CardResolver => BuffManager.Resolver;
        public void InitializePlayer(int playerId)
        {
            if (_playerId >= 0 && _playerId != playerId) throw new System.InvalidOperationException("Run player changed");
            _playerId = playerId;
        }
        public bool TryGetCurrentHp(int playerId, out int hp)
        { hp = CurrentHp; return _playerId == playerId && _playerId >= 0; }
        internal void ApplyHpCost(int playerId, int cost) { CurrentHp -= cost; }
        internal void PublishHpChanged() => EventBus<PlayerHpChangedEvent>.Publish(
            new PlayerHpChangedEvent { PlayerId = _playerId, CurrentHp = CurrentHp });
        public BuffManager BuffManager { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            CurrentHp = Mathf.Max(1, _initialHp);
            BuffManager = new BuffManager(_buffEvents);
        }

        protected override void OnDestroy()
        {
            BuffManager?.ClearAll();   // Run 结束：容器与事件桶全清
            BuffManager?.Dispose();    // 路由退订（防 Run 重开后幽灵订阅）
            base.OnDestroy();
        }
    }
}
