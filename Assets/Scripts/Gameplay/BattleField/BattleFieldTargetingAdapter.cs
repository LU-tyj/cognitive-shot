using Gameplay.Target;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Data
{
    /// <summary>战场会话桥接：SessionStarted/Ended 经 BattleFieldView 容器级入口分发。
    /// 仅注册 AnyNode——SelfCore/AnyCore 待 CoreView 落地后接入。</summary>
    public class BattleFieldTargetingAdapter : MonoBehaviour, ITargetingViewAdapter
    {
        [SerializeField] private BattleFieldView _battleFieldView;

        private EventBinding<TargetingSessionStarted> _onSessionStarted;
        private EventBinding<TargetingSessionEnded> _onSessionEnded;
        private bool _registered;

        #region Unity Lifecycle
        private void Awake()
        {
            _onSessionStarted = new EventBinding<TargetingSessionStarted>(OnSessionStarted);
            _onSessionEnded = new EventBinding<TargetingSessionEnded>(OnSessionEnded);
            if (_battleFieldView == null)
                _battleFieldView = FindFirstObjectByType<BattleFieldView>();
        }

        private void OnEnable()
        {
            EventBus<TargetingSessionStarted>.Subscribe(_onSessionStarted);
            EventBus<TargetingSessionEnded>.Subscribe(_onSessionEnded);
            TryRegister();
        }

        private void Start()
        {
            TryRegister();
        }

        private void OnDisable()
        {
            Unregister();
            EventBus<TargetingSessionStarted>.Unsubscribe(_onSessionStarted);
            EventBus<TargetingSessionEnded>.Unsubscribe(_onSessionEnded);
        }
        #endregion
        
        private void TryRegister()
        {
            if (_registered || TargetSelector.Instance == null)
                return;
            TargetSelector.Instance.RegisterAdapter(TargetType.AnyNode, this);
            _registered = true;
        }

        private void Unregister()
        {
            if (!_registered)
                return;
            TargetSelector.Instance?.UnregisterAdapter(TargetType.AnyNode);
            _registered = false;
        }

        private void OnSessionStarted(TargetingSessionStarted e)
            => _battleFieldView?.EnterTargetMode(e.Context);

        private void OnSessionEnded()
            => _battleFieldView?.ExitTargetMode();

        public void OnValidSetChanged(TargetingSessionContext context) { }
    }
}
