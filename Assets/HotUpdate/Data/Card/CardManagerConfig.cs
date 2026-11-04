using System;
using System.Collections.Generic;
using UnityEngine;

namespace Data.Card
{
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Card", "Assembly-CSharp", "CardCountEntry")]
    public class CardCountEntry
    {
        [SerializeField] private CardDataSo _card;
        [SerializeField] private int _count = 1;

        public CardDataSo Card => _card;
        public int Count => _count;
    }

    [CreateAssetMenu(menuName = "Data/Card/CardManagerConfig", fileName = "CardManagerConfig")]
    public class CardManagerConfig : ScriptableObject
    {
        [SerializeField] private List<CardCountEntry> _initialDeck = new();
        [SerializeField] private CardDataSo _bulletCard;
        [SerializeField] private int _initialHandSize = 5;
        [SerializeField] private int _maxHandSize = 10;
        [SerializeField] private int _rngSeed = 0; // 0 = 不设种子（RandomManager 降级纯随机）；非 0 = 调试种子，CardManager.Awake 注入 RandomManager.SetSeed

        public IReadOnlyList<CardCountEntry> InitialDeck => _initialDeck;
        public CardDataSo BulletCard => _bulletCard;
        public int InitialHandSize => _initialHandSize;
        public int MaxHandSize => _maxHandSize;
        public int RngSeed => _rngSeed;
    }
}
