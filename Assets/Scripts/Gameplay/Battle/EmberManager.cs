using System;
using Gameplay.Battle.Turn;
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
        public const int RetrieveCost = 4;

        private readonly EventBinding<CardDiscardedEvent> _onCardDiscarded;
        private readonly EventBinding<TurnPhaseEvent> _onTurnPhase;

        private int _ember;
        private bool _isPlayerTurn;

        public int Ember => _ember;

        public EmberManager()
        {
            _onCardDiscarded = new EventBinding<CardDiscardedEvent>(OnCardDiscarded);
            _onTurnPhase = new EventBinding<TurnPhaseEvent>(OnTurnPhase);

            EventBus<CardDiscardedEvent>.Subscribe(_onCardDiscarded);
            EventBus<TurnPhaseEvent>.Subscribe(_onTurnPhase);
        }

        public void Reset()
        {
            _ember = 0;
            EventBus<EmberChangedEvent>.Publish(new EmberChangedEvent { Ember = 0 });
        }

        public bool TryRetrieve(string cardId)
        {
            if (_ember < RetrieveCost) return false;
            if (!_isPlayerTurn) return false;

            var manager = CardManager.Instance;
            if (manager == null || !manager.RetrieveCard(cardId)) return false;

            _ember -= RetrieveCost;
            EventBus<EmberChangedEvent>.Publish(new EmberChangedEvent { Ember = _ember });
            return true;
        }

        public void Dispose()
        {
            EventBus<CardDiscardedEvent>.Unsubscribe(_onCardDiscarded);
            EventBus<TurnPhaseEvent>.Unsubscribe(_onTurnPhase);
        }

        private void OnCardDiscarded(CardDiscardedEvent _)
        {
            _ember++;
            EventBus<EmberChangedEvent>.Publish(new EmberChangedEvent { Ember = _ember });
            Debug.Log("Card discarded: " + _ember);
        }

        private void OnTurnPhase(TurnPhaseEvent e)
        {
            _isPlayerTurn = e.Phase == TurnPhase.PlayerTurn;
        }
    }
}
