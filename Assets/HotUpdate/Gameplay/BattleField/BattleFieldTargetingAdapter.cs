using Gameplay.Target;
using UnityEngine;
using Utils.EventBus;
using Data.Card;
using Gameplay.Card;
using Gameplay.Card.Runtime;

namespace Gameplay.Data
{
    /// <summary>战场会话桥接：SessionStarted/Ended 经 BattleFieldView 容器级入口分发；
    /// 转发 NodeClickedEvent 至 TargetSelector（合法性经 ValidIds 校验）。
    /// SelfCore 会话通过核心所在节点展示和点击，领域会话仍持有核心 ID。</summary>
    public class BattleFieldTargetingAdapter : MonoBehaviour, ITargetingViewAdapter
    {
        [SerializeField] private BattleFieldView _battleFieldView;

        private EventBinding<TargetingSessionStarted> _onSessionStarted;
        private EventBinding<TargetingSessionEnded> _onSessionEnded;
        private EventBinding<NodeClickedEvent> _onNodeClicked;
        private bool _registered;
        private TargetingSessionContext _session;

        #region Unity Lifecycle
        private void Awake()
        {
            _onSessionStarted = new EventBinding<TargetingSessionStarted>(OnSessionStarted);
            _onSessionEnded = new EventBinding<TargetingSessionEnded>(OnSessionEnded);
            _onNodeClicked = new EventBinding<NodeClickedEvent>(OnNodeClicked);
            if (_battleFieldView == null)
                _battleFieldView = FindFirstObjectByType<BattleFieldView>();
        }

        private void OnEnable()
        {
            EventBus<TargetingSessionStarted>.Subscribe(_onSessionStarted);
            EventBus<TargetingSessionEnded>.Subscribe(_onSessionEnded);
            EventBus<NodeClickedEvent>.Subscribe(_onNodeClicked);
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
            EventBus<NodeClickedEvent>.Unsubscribe(_onNodeClicked);
        }
        #endregion
        
        private void TryRegister()
        {
            if (_registered || TargetSelector.Instance == null)
                return;
            TargetSelector.Instance.RegisterAdapter(TargetType.AnyNode, this);
            TargetSelector.Instance.RegisterAdapter(TargetType.SelfCore, this);
            _registered = true;
        }

        private void Unregister()
        {
            if (!_registered)
                return;
            TargetSelector.Instance?.UnregisterAdapter(TargetType.AnyNode);
            TargetSelector.Instance?.UnregisterAdapter(TargetType.SelfCore);
            _registered = false;
        }

        private void OnSessionStarted(TargetingSessionStarted e)
        {
            _session = e.Context;
            _battleFieldView?.EnterTargetMode(ToBoardContext(e.Context));
        }

        private void OnSessionEnded()
        { _session = null; _battleFieldView?.ExitTargetMode(); }

        private void OnNodeClicked(NodeClickedEvent e)
        {
            if (_session?.Source.TargetType == TargetType.SelfCore)
            {
                var node = _battleFieldView?.Model?.GetNode(e.NodeId);
                if (node == null) return;
                foreach (var core in node.Cores)
                    if (_session.ValidIds.Contains(core.CoreId))
                    { TargetSelector.Instance?.OnTargetClicked(core.CoreId); return; }
                return;
            }
            TargetSelector.Instance?.OnTargetClicked(e.NodeId);
        }

        public void OnValidSetChanged(TargetingSessionContext context)
            => _battleFieldView?.OnValidSetChanged(ToBoardContext(context));

        private TargetingSessionContext ToBoardContext(TargetingSessionContext context)
        {
            if (context.Source.TargetType != TargetType.SelfCore || _battleFieldView?.Model == null) return context;
            var display = new TargetingSessionContext(context.Reason, new CardTargetSource(context.Source.SourcePlayerId,
                new TargetSpec(TargetType.AnyNode, Gameplay.Card.SelectionMode.Targeted, 1), null));
            foreach (var node in _battleFieldView.Model.NodeModels)
                foreach (var core in node.Cores)
                {
                    if (context.ValidIds.Contains(core.CoreId)) display.ValidIds.Add(node.NodeId);
                    if (context.SelectedIds.Contains(core.CoreId) && !display.SelectedIds.Contains(node.NodeId))
                        display.SelectedIds.Add(node.NodeId);
                }
            return display;
        }
    }
}
