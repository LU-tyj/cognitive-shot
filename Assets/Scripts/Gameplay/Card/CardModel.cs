using System;
using Data.Card;
using Gameplay.Target;

namespace Gameplay.Card
{
    public class CardModel
    {
        private readonly CardDataSo _data;

        public string CardId { get; }

        public string CardName          => _data.CardName;
        public int BaseCost             => _data.BaseCost;
        public TargetType TargetType    => _data.TargetType;
        public SelectionMode SelectionMode => _data.SelectionMode;
        public int TargetCount          => _data.TargetCount;
        public bool RequiresTarget      => _data.RequiresTarget;

        public int OwnerPlayerId { get; set; }

        public CardModel(CardDataSo data)
        {
            _data = data;
            CardId = Guid.NewGuid().ToString("N")[..8];
        }
    }
}
