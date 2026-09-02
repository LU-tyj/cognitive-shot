using System;
using System.Collections.Generic;
using Data.Card;
using UnityEngine;

namespace Gameplay.Card.Zones
{
    [Serializable]
    public class CostData
    {
        [SerializeField] private int _discardCount;
        [SerializeField] private List<CardSuit> _requiredSuits = new();
        [SerializeField] private int _hpCost;

        public int DiscardCount => _discardCount;
        public IReadOnlyList<CardSuit> RequiredSuits => _requiredSuits;
        public int HpCost => _hpCost;

        public int AnyCount => Mathf.Max(0, _discardCount - _requiredSuits.Count);

        /// <summary>
        /// 代价宝石显示顺序：有色要求在前，null = 任意/无色槽。
        /// </summary>
        public List<CardSuit?> GetGemOrder()
        {
            var order = new List<CardSuit?>(_discardCount);
            foreach (var suit in _requiredSuits)
                order.Add(suit);
            for (int i = 0; i < AnyCount; i++)
                order.Add(null);
            return order;
        }
    }
}
