using Managers;
using UnityEngine;
using UnityEngine.UI;
using Utils.EventBus;

namespace Gameplay.Battle.Turn
{
    /// <summary>回合结束按钮：仅玩家回合可点击（语义事件驱动），点击调 BM.EndPlayerTurn() 广播请求。</summary>
    public class TurnEndButton : MonoBehaviour
    {
        [SerializeField] private Button _button;
        private EventBinding<PlayerTurnStartedEvent> _onStarted;
        private EventBinding<PlayerTurnEndedEvent> _onEnded;

        private void Awake()
        {
            if (_button == null) _button = GetComponent<Button>();
            _button.interactable = false;   // 战斗恒从 CombatInit 启动，初始非玩家回合恒正确
        }

        private void OnEnable()
        {
            _onStarted = new EventBinding<PlayerTurnStartedEvent>(_ => _button.interactable = true);
            _onEnded = new EventBinding<PlayerTurnEndedEvent>(_ => _button.interactable = false);
            EventBus<PlayerTurnStartedEvent>.Subscribe(_onStarted);
            EventBus<PlayerTurnEndedEvent>.Subscribe(_onEnded);
            _button.onClick.AddListener(OnClicked);
        }

        private void OnDisable()
        {
            EventBus<PlayerTurnStartedEvent>.Unsubscribe(_onStarted);
            EventBus<PlayerTurnEndedEvent>.Unsubscribe(_onEnded);
            _button.onClick.RemoveListener(OnClicked);
        }

        private void OnClicked() => BattleManager.Instance?.EndPlayerTurn();
    }
}
