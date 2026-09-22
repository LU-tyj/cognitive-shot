using System.Collections.Generic;
using Data.Card;
using Data.Effect;
using Gameplay.Card.Zones;
using Gameplay.Target;
using UnityEngine;

namespace Gameplay.Card
{
    public class CardModel : ITarget
    {
        private readonly CardDataSo _data;
        private readonly List<IEffect> _effects;

        public int CardId { get; internal set; }

        public CardDataSo Data             => _data;
        public IReadOnlyList<IEffect> Effects => _effects;
        public string CardName             => _data.CardName;
        public string CardDescription      => _data.CardDescription;
        public Sprite CardIcon             => _data.CardIcon;
        public int BaseCost                => _data.BaseCost;
        public CardType Type               => _data.Type;
        public CardSuit Suits              => _data.Suits;
        public CardRarity Rarity           => _data.Rarity;
        public CostData Cost               => _data.Cost;
        public List<CardSuit?> CostGemOrder => _data.Cost.GetGemOrder();
        public CardZone CurrentZone { get; internal set; }
        public int OwnerPlayerId { get; set; }

        public CardModel(CardDataSo data)
        {
            _data = data;
            _effects = new List<IEffect>();
            foreach (var effect in data.Effects)
            {
                if (effect != null)
                    _effects.Add(effect.Clone());
            }
        }

        public int EntityId => CardId;
    }
}
