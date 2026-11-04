using Gameplay.Card;
using UnityEngine;
using UnityEngine.AddressableAssets;
using System;
using System.Collections.Generic;
using Data.Effect;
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
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Card", "Assembly-CSharp", "CardDataSo")]
    public class CardDataSo : ScriptableObject
    {
        [SerializeField] private string _cardId;
        [SerializeField] private string _cardName;
        [SerializeField] private string _cardDescription;
        [SerializeField] private AssetReferenceSprite _cardIcon;
        [SerializeField] private AssetReferenceSprite _cardBack;
        [SerializeField, HideInInspector] private int _baseCost; // Legacy asset field; runtime reads Cost only.
        [SerializeField] private CardType _type = CardType.Attack;
        [SerializeField] private CardSuit _suits;
        [SerializeField] private CardRarity _rarity = CardRarity.None;
        [SerializeField] private CostData _cost = new();
        [SerializeReference, SubclassSelector] private List<IEffect> _effects = new();
        [SerializeReference, SubclassSelector] private List<IEffect> _discardEffects = new();
        [SerializeField] private float _emberBudget;
        [SerializeField] private bool _isTransient;

        public string CardId => _cardId;
        public string CardName => _cardName;
        public string CardDescription => _cardDescription;
        public AssetReferenceSprite CardIcon => _cardIcon;
        public AssetReferenceSprite CardBack => _cardBack;
        public CardType Type => _type;
        public CardSuit Suits => _suits;
        public CardRarity Rarity => _rarity;
        public CostData Cost => _cost;
        public IReadOnlyList<IEffect> Effects => _effects;
        public IReadOnlyList<IEffect> DiscardEffects => _discardEffects;
        public float EmberBudget => _emberBudget;
        public bool IsTransient => _isTransient;

        public CardModel ToModel()
        {
            return new CardModel(this);
        }
    }
}
