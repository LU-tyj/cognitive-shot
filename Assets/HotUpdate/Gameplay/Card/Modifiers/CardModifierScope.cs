using System;
using Data.Card;

namespace Gameplay.Card.Modifiers
{
    public readonly struct CardModifierScope : IEquatable<CardModifierScope>
    {
        private readonly int _kind;
        private readonly int _cardId;
        private readonly CardType _cardType;
        public int PlayerId { get; }
        private CardModifierScope(int playerId, int kind, CardType type = default, int cardId = 0)
        { PlayerId = playerId; _kind = kind; _cardType = type; _cardId = cardId; }
        public static CardModifierScope ForPlayer(int playerId) => new(playerId, 1);
        public static CardModifierScope ForCardType(int playerId, CardType type)
        {
            if (!Enum.IsDefined(typeof(CardType), type)) throw new ArgumentException("Invalid card type");
            return new CardModifierScope(playerId, 2, type);
        }
        public static CardModifierScope ForCard(int playerId, int cardId)
        {
            if (cardId <= 0) throw new ArgumentException("Missing runtime card binding");
            return new CardModifierScope(playerId, 3, cardId: cardId);
        }
        internal bool IsValid => _kind >= 1 && _kind <= 3 && PlayerId >= 0;
        public bool Matches(CardModel card) => IsValid && card.OwnerPlayerId == PlayerId &&
            (_kind == 1 || (_kind == 2 && card.Type == _cardType) || (_kind == 3 && card.CardId == _cardId));
        public bool Equals(CardModifierScope other) => PlayerId == other.PlayerId && _kind == other._kind &&
            _cardId == other._cardId && _cardType == other._cardType;
        public override bool Equals(object obj) => obj is CardModifierScope other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(PlayerId, _kind, _cardId, _cardType);
    }
}
