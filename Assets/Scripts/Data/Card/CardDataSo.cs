using Gameplay.Card;
using Gameplay.Target;
using UnityEngine;
using System;
using System.Collections.Generic;
using Gameplay.Card.Zones;

namespace Data.Card
{
    public enum CardRarity
    {
        Common,
        Uncommon,
        Rare,
        None,
    }
    
    [Flags]
    public enum CardSuit
    {
        Silver = 1,
        Blue = 2,
        Red = 4,
        Green = 8,
    }
    
    public enum CardType
    {
        Attack,
        Skill,
        Power,
    }
    
    [CreateAssetMenu(menuName = "Data/Card/CardData", fileName = "CardData")]
    public class CardDataSo : ScriptableObject
    {
        [SerializeField] private string _cardId; // 模板 ID（ScriptableObject 资产级）
        [SerializeField] private string _cardName;
        [SerializeField] private string _cardDescription;
        [SerializeField] private Sprite _cardIcon;
        [SerializeField] private Sprite _cardBack;
        [SerializeField] private int _baseCost;
        [SerializeField] private CardType _type = CardType.Attack;
        [SerializeField] private CardSuit _suits;
        [SerializeField] private CardRarity _rarity = CardRarity.None;
        [SerializeField] private CostData _cost = new();
        [SerializeField] private TargetType _targetType = TargetType.None;
        [SerializeField] private SelectionMode _selectionMode = SelectionMode.None;
        [SerializeField] private int _targetCount = 1;
        [SerializeField] private List<CardEffectEntry> _effects = new();
        [SerializeField] private bool _isTransient;

        public string CardId => _cardId;
        public string CardName => _cardName;
        public string CardDescription => _cardDescription;
        public Sprite CardIcon => _cardIcon;
        public Sprite CardBack => _cardBack;
        public int BaseCost => _baseCost;
        public CardType Type => _type;
        public CardSuit Suits => _suits;
        public CardRarity Rarity => _rarity;
        public CostData Cost => _cost;
        public TargetType TargetType => _targetType;
        public SelectionMode SelectionMode => _selectionMode;
        public int TargetCount => _targetCount;
        public bool RequiresTarget => _selectionMode == SelectionMode.Targeted;
        public IReadOnlyList<CardEffectEntry> Effects => _effects;
        public bool IsTransient => _isTransient;

        public CardModel ToModel()
        {
            return new CardModel(this);
        }
    }
}
