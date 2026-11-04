using System;
using Managers;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Battle
{
    /// <summary>
    /// 余烬计数 + 取回编排。战斗级纯 C# 类，由 BattleManager 持有（创建/清零/Dispose）。
    /// 余烬只计进入弃牌堆的牌（CardDiscardedEvent）。
    /// </summary>
    public class EmberManager : IDisposable
    {
        public const int DefaultRetrieveCost = 4;

        private readonly EventBinding<CardDiscardedEvent> _onCardDiscarded;
        private readonly EventBinding<PlayerTurnStartedEvent> _onPlayerTurnStarted;
        private readonly EventBinding<PlayerTurnEndedEvent> _onPlayerTurnEnded;

        private int _ember;
        private bool _isPlayerTurn;
        private bool _isRetrieving;
        private int _retrieveCost = DefaultRetrieveCost;

        public int Ember => _ember;
        public int RetrieveCost
        {
            get => _retrieveCost;
            set => _retrieveCost = Math.Max(1, value);
        }
        public bool CanRetrieve => !_isRetrieving && _isPlayerTurn && _ember >= RetrieveCost;

        public EmberManager(int retrieveCost = DefaultRetrieveCost)
        {
            RetrieveCost = retrieveCost;
            _onCardDiscarded = new EventBinding<CardDiscardedEvent>(OnCardDiscarded);
            _onPlayerTurnStarted = new EventBinding<PlayerTurnStartedEvent>(OnPlayerTurnStarted);
            _onPlayerTurnEnded = new EventBinding<PlayerTurnEndedEvent>(OnPlayerTurnEnded);

            EventBus<CardDiscardedEvent>.Subscribe(_onCardDiscarded);
            EventBus<PlayerTurnStartedEvent>.Subscribe(_onPlayerTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Subscribe(_onPlayerTurnEnded);
        }

        public void Reset()
        {
            _ember = 0;
            EventBus<EmberChangedEvent>.Publish(new EmberChangedEvent { Ember = 0 });
        }

        public bool TryRetrieve(int cardId)
        {
            if (!CanRetrieve) return false;

            var manager = CardManager.Instance;
            if (manager == null) return false;

            // 区域事件同步广播，监听者可能再次请求取回或修改费用。
            int cost = RetrieveCost;
            _isRetrieving = true;
            try
            {
                if (!manager.RetrieveCard(cardId)) return false;
                _ember -= cost;
                EventBus<EmberChangedEvent>.Publish(new EmberChangedEvent { Ember = _ember });
                return true;
            }
            finally { _isRetrieving = false; }
        }

        public void Dispose()
        {
            EventBus<CardDiscardedEvent>.Unsubscribe(_onCardDiscarded);
            EventBus<PlayerTurnStartedEvent>.Unsubscribe(_onPlayerTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Unsubscribe(_onPlayerTurnEnded);
        }

        private void OnCardDiscarded(CardDiscardedEvent _)
        {
            _ember++;
            EventBus<EmberChangedEvent>.Publish(new EmberChangedEvent { Ember = _ember });
            Debug.Log("Card discarded: " + _ember);
        }

        private void OnPlayerTurnStarted(PlayerTurnStartedEvent _)
        {
            _isPlayerTurn = true;
        }

        private void OnPlayerTurnEnded(PlayerTurnEndedEvent _)
        {
            _isPlayerTurn = false;
        }
    }
}
