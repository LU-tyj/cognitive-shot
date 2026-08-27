using System.Collections.Generic;
using Data.Card;
using Gameplay.Target;

namespace Gameplay.Card
{
    public class CardModel : ITarget
    {
        private readonly CardDataSo _data;

        public int CardId { get; internal set; }

        public CardDataSo Data             => _data;
        public string CardName             => _data.CardName;
        public int BaseCost                => _data.BaseCost;
        public CardType Type               => _data.Type;
        public CardSuit Suits              => _data.Suits;
        public CardRarity Rarity           => _data.Rarity;
        public CostData Cost               => _data.Cost;
        public TargetType TargetType       => _data.TargetType;
        public SelectionMode SelectionMode => _data.SelectionMode;
        public int TargetCount             => _data.TargetCount;
        public bool RequiresTarget         => _data.RequiresTarget;

        public List<CardSuit?> CostGemOrder => _data.Cost.GetGemOrder();

        // CardManager 是唯一写入者；区域集合是唯一事实源，CurrentZone 只是查询便利
        public CardZone CurrentZone { get; internal set; }

        public int OwnerPlayerId { get; set; }

        public CardModel(CardDataSo data)
        {
            _data = data;
        }

        #region ITarget / ITargetSource
        public int EntityId => CardId;

        //public ITargetSource AsTargetSource() => new CardTargetSource(this);
        #endregion
    }
}
