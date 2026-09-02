using UnityEngine;
using Utils;

namespace Gameplay.Card
{
    public class CardViewPool
    {
        private readonly ObjectPool<CardViewController> _pool;

        public CardViewPool(CardViewController prefab, int initialCapacity, Transform parent)
        {
            _pool = new ObjectPool<CardViewController>(prefab, initialCapacity, maxSize: -1, parent);
        }

        public CardViewController Get(CardModel model)
        {
            var view = _pool.Get();
            if (view == null) return null;
            view.Initialize(model);
            return view;
        }

        public void Release(CardViewController viewController)
        {
            viewController.Reset();
            _pool.Release(viewController);
        }
    }
}
