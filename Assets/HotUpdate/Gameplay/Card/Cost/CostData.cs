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

    }
}
