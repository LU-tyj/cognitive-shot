using Gameplay.Card;
using UnityEngine;

namespace Data.Card
{
    public class CardDataSo : ScriptableObject
    {
        [SerializeField] private string _cardId;
        [SerializeField] private string _cardName;
        [SerializeField] private string _cardDescription;
        [SerializeField] private Sprite _cardIcon;
        [SerializeField] private Sprite _cardCover;
        [SerializeField] private Sprite _cardBack;
        [SerializeField] private int _baseCost;
        [SerializeField] private int _baseDamage;

        public string CardId => _cardId;
        public string CardName => _cardName;
        public string CardDescription => _cardDescription;
        public Sprite CardIcon => _cardIcon;
        public Sprite CardCover => _cardCover;
        public Sprite CardBack => _cardBack;
        public int BaseCost => _baseCost;
        public int BaseDamage => _baseDamage;

        public CardModel ToModel()
        {
            return new CardModel(this);   
        }
    }
}