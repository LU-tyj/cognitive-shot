using UnityEngine;
using Utils;

namespace Gameplay.Card
{
    public class CardViewPool
    {
        private readonly ObjectPool<CardView> _pool;

        public CardViewPool(CardView prefab, int initialCapacity, Transform parent)
        {
            _pool = new ObjectPool<CardView>(prefab, initialCapacity, maxSize: -1, parent);
        }

        public CardView Get(CardModel model)
        {
            var view = _pool.Get();
            if (view != null)
                view.Initialize(model);
            return view;
        }

        public void Release(CardView view)
        {
            view.Reset();
            _pool.Release(view);
        }
    }
}
