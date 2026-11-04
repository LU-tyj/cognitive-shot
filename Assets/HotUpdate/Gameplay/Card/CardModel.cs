using System.Collections.Generic;
using Data.Card;
using Data.Effect;
using Gameplay.Card.Zones;
using Gameplay.Target;
using UnityEngine.AddressableAssets;
using System;
using Gameplay.Card.Modifiers;

namespace Gameplay.Card
{
    public class CardModel : ITarget
    {
        private readonly CardDataSo _data;
        private readonly List<IEffect> _effects;
        private readonly List<IEffect> _discardEffects;
        private readonly int _discardCount;
        private readonly int _hpCost;
        public IReadOnlyList<CardSuit> RequiredSuits { get; }
        public int GetBaseStat(CardStatType type) => type switch
        {
            CardStatType.DiscardCount => _discardCount,
            CardStatType.HpCost => _hpCost,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        public int CardId { get; internal set; }

        public CardDataSo Data             => _data;
        public IReadOnlyList<IEffect> Effects => _effects;
        public IReadOnlyList<IEffect> DiscardEffects => _discardEffects;
        public string CardName             => _data.CardName;
        public string CardDescription      => _data.CardDescription;
        public AssetReferenceSprite CardIcon             => _data.CardIcon;
        public CardType Type               => _data.Type;
        public CardSuit Suits              => _data.Suits;
        public CardRarity Rarity           => _data.Rarity;
        public CardZone CurrentZone { get; internal set; }
        public int OwnerPlayerId { get; set; }

        public CardModel(CardDataSo data)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _discardCount = data.Cost?.DiscardCount ?? 0;
            _hpCost = data.Cost?.HpCost ?? 0;
            if (_discardCount < 0 || _hpCost < 0) throw new ArgumentException("Negative base cost");
            RequiredSuits = new List<CardSuit>(data.Cost?.RequiredSuits ?? Array.Empty<CardSuit>()).AsReadOnly();
            _effects = new List<IEffect>();
            foreach (var effect in data.Effects)
            {
                _effects.Add(effect?.Clone());
            }
            _discardEffects = new List<IEffect>();
            foreach (var effect in data.DiscardEffects)
                _discardEffects.Add(effect?.Clone());
        }

        public int EntityId => CardId;
    }
}
