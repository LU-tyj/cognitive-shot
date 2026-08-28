using Gameplay.Target;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.BattleField
{
    /// <summary>战场会话桥接：SessionStarted/Ended 经 BattleFieldView 容器级入口分发。
    /// 仅注册 AnyNode——SelfCore/AnyCore 待 CoreView 落地后接入。</summary>
    public class BattleFieldTargetingAdapter : MonoBehaviour, ITargetingViewAdapter
    {
        [SerializeField] private BattleFieldView _battleFieldView;

        private EventBinding<TargetingSessionStarted> _onSessionStarted;
        private EventBinding<TargetingSessionEnded> _onSessionEnded;

        private void Awake()
        {
            _onSessionStarted = new EventBinding<TargetingSessionStarted>(OnSessionStarted);
            _onSessionEnded = new EventBinding<TargetingSessionEnded>(OnSessionEnded);
            if (_battleFieldView == null)
                _battleFieldView = FindFirstObjectByType<BattleFieldView>();
        }

        private void OnEnable()
        {
            TargetSelector.Instance?.RegisterAdapter(TargetType.AnyNode, this);
            EventBus<TargetingSessionStarted>.Subscribe(_onSessionStarted);
            EventBus<TargetingSessionEnded>.Subscribe(_onSessionEnded);
        }

        private void OnDisable()
        {
            TargetSelector.Instance?.UnregisterAdapter(TargetType.AnyNode);
            EventBus<TargetingSessionStarted>.Unsubscribe(_onSessionStarted);
            EventBus<TargetingSessionEnded>.Unsubscribe(_onSessionEnded);
        }

        private void OnSessionStarted(TargetingSessionStarted e)
            => _battleFieldView?.EnterTargetMode(e.Context);

        private void OnSessionEnded()
            => _battleFieldView?.ExitTargetMode();

        // 战场静态会话 ValidIds 不随选择变化，无需重设
        public void OnValidSetChanged(TargetingSessionContext context) { }
    }
}
