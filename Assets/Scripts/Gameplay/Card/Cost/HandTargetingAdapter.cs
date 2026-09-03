using Gameplay.Target;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Card.Zones
{
    /// <summary>手牌会话桥接：经 HandView 容器级入口分发交互态；转发 TargetCardClickedEvent。</summary>
    public class HandTargetingAdapter : MonoBehaviour, ITargetingViewAdapter
    {
        [SerializeField] private HandView _handView;

        private EventBinding<TargetingSessionStarted> _onSessionStarted;
        private EventBinding<TargetingSessionEnded> _onSessionEnded;
        private EventBinding<TargetCardClickedEvent> _onCardClicked;
        private bool _registered;

        private void Awake()
        {
            _onSessionStarted = new EventBinding<TargetingSessionStarted>(OnSessionStarted);
            _onSessionEnded = new EventBinding<TargetingSessionEnded>(OnSessionEnded);
            _onCardClicked = new EventBinding<TargetCardClickedEvent>(OnCardClicked);
            if (_handView == null)
                _handView = FindFirstObjectByType<HandView>();
        }

        private void OnEnable()
        {
            EventBus<TargetingSessionStarted>.Subscribe(_onSessionStarted);
            EventBus<TargetingSessionEnded>.Subscribe(_onSessionEnded);
            EventBus<TargetCardClickedEvent>.Subscribe(_onCardClicked);
            TryRegister();
        }

        // 场景加载时 Awake/OnEnable 按层级顺序执行，TargetSelector 可能尚未 Awake（Instance 为 null）；
        // Start 在所有对象 Awake 之后运行，补注册一次使挂载顺序无关。
        private void Start()
        {
            TryRegister();
        }

        private void OnDisable()
        {
            Unregister();
            EventBus<TargetingSessionStarted>.Unsubscribe(_onSessionStarted);
            EventBus<TargetingSessionEnded>.Unsubscribe(_onSessionEnded);
            EventBus<TargetCardClickedEvent>.Unsubscribe(_onCardClicked);
        }

        private void TryRegister()
        {
            if (_registered || TargetSelector.Instance == null)
                return;
            TargetSelector.Instance.RegisterAdapter(TargetType.CardInHand, this);
            _registered = true;
        }

        private void Unregister()
        {
            if (!_registered)
                return;
            TargetSelector.Instance?.UnregisterAdapter(TargetType.CardInHand);
            _registered = false;
        }

        private void OnSessionStarted(TargetingSessionStarted e)
            => _handView?.EnterTargetMode(e.Context);

        private void OnSessionEnded()
            => _handView?.ExitTargetMode();

        private void OnCardClicked(TargetCardClickedEvent e)
            => TargetSelector.Instance?.OnTargetClicked(e.CardId);

        public void OnValidSetChanged(TargetingSessionContext context)
            => _handView?.OnValidSetChanged(context);
    }
}
