using UnityEngine;
using Utils;

namespace Gameplay.Card
{
    public class CardViewPool
    {
        private readonly ObjectPool<CardViewController> _pool;
        private CardPlayer _cardPlayer;

        public CardViewPool(CardViewController prefab, int initialCapacity, Transform parent)
        {
            _pool = new ObjectPool<CardViewController>(prefab, initialCapacity, maxSize: -1, parent);
        }

        public void SetCardPlayer(CardPlayer cardPlayer) => _cardPlayer = cardPlayer;

        public CardViewController Get(CardModel model)
        {
            var view = _pool.Get();
            if (view == null) return null;
            view.Initialize(model);
            view.BindCardPlayer(_cardPlayer);
            return view;
        }

        public void Release(CardViewController viewController)
        {
            viewController.Reset();
            _pool.Release(viewController);
        }
    }
}
