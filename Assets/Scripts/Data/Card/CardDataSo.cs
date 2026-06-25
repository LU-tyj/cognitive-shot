using Gameplay.Card;
using Gameplay.Target;
using UnityEngine;

namespace Data.Card
{
    public class CardDataSo : ScriptableObject
    {
        [SerializeField] private string _cardId;          // 模板 ID（ScriptableObject 资产级）
        [SerializeField] private string _cardName;
        [SerializeField] private string _cardDescription;
        [SerializeField] private Sprite _cardIcon;
        [SerializeField] private Sprite _cardCover;
        [SerializeField] private Sprite _cardBack;
        [SerializeField] private int _baseCost;
        [SerializeField] private int _baseDamage;
        [SerializeField] private TargetType _targetType = TargetType.None;
        [SerializeField] private SelectionMode _selectionMode = SelectionMode.None;
        [SerializeField] private int _targetCount = 1;

        public string CardId => _cardId;
        public string CardName => _cardName;
        public string CardDescription => _cardDescription;
        public Sprite CardIcon => _cardIcon;
        public Sprite CardCover => _cardCover;
        public Sprite CardBack => _cardBack;
        public int BaseCost => _baseCost;
        public TargetType TargetType => _targetType;
        public SelectionMode SelectionMode => _selectionMode;
        public int TargetCount => _targetCount;
        public bool RequiresTarget => _selectionMode == SelectionMode.Targeted;

        public CardModel ToModel()
        {
            return new CardModel(this);
        }
    }
}