using System;
using System.Collections.Generic;
using Data.Card;
using Gameplay.Target;

namespace Gameplay.Card
{
    public class CardModel
    {
        private readonly CardDataSo _data;

        public string CardId { get; }

        public CardDataSo Data             => _data;
        public string CardName             => _data.CardName;
        public int BaseCost                => _data.BaseCost;
        public CardType Type               => _data.Type;
        public CardSuit Suits              => _data.Suits;
        public CardRarity Rarity           => _data.Rarity;
        public CardCostSpec Cost           => _data.Cost;
        public TargetType TargetType       => _data.TargetType;
        public SelectionMode SelectionMode => _data.SelectionMode;
        public int TargetCount             => _data.TargetCount;
        public bool RequiresTarget         => _data.RequiresTarget;

        public List<CardSuit?> CostGemOrder => _data.Cost.GetGemOrder();

        public int OwnerPlayerId { get; set; }

        public CardModel(CardDataSo data)
        {
            _data = data;
            CardId = Guid.NewGuid().ToString("N")[..8];
        }
    }
}
