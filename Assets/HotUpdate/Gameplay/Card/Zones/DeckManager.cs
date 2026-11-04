using System;
using System.Collections.Generic;

namespace Gameplay.Card.Zones
{
    /// <summary>
    /// 有序牌库：index 0 = 堆底，末尾 = 堆顶。随机源由 CardManager 以 nextInt 委托注入。
    /// </summary>
    public class DeckManager
    {
        private readonly List<CardModel> _cards = new();

        public int Count => _cards.Count;

        /// <summary>牌库全量列表（index 0 = 堆底，末尾 = 堆顶）。只读暴露。</summary>
        public IReadOnlyList<CardModel> Cards => _cards;

        /// <summary>Fisher-Yates 洗牌。nextInt(maxExclusive) 返回 [0, maxExclusive) 的伪随机整数。</summary>
        public void Shuffle(Func<int, int> nextInt)
        {
            for (int i = _cards.Count - 1; i > 0; i--)
            {
                int j = nextInt(i + 1);
                (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
            }
        }

        public CardModel DrawTop()
        {
            if (_cards.Count == 0) return null;
            var card = _cards[^1];
            _cards.RemoveAt(_cards.Count - 1);
            return card;
        }

        public void AddToBottom(CardModel model)
        {
            _cards.Insert(0, model);
        }

        public CardModel Remove(int cardId)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                if (_cards[i].CardId != cardId) continue;
                var card = _cards[i];
                _cards.RemoveAt(i);
                return card;
            }

            return null;
        }

        public List<CardModel> PeekTop(int n)
        {
            int count = Math.Min(n, _cards.Count);
            var result = new List<CardModel>(count);
            for (int i = _cards.Count - count; i < _cards.Count; i++)
                result.Add(_cards[i]);
            return result;
        }

        public void Clear()
        {
            _cards.Clear();
        }
    }
}
