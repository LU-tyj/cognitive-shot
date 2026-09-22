using UnityEngine;
using Utils;

namespace Gameplay.Card.CardUIShowPanel
{
    /// <summary>
    /// ObjectPool&lt;CardUIView&gt; 薄封装。CardUIView 无交互状态，
    /// Get 时 ApplyCardData 全量覆盖，Release 不需 Reset。
    /// </summary>
    public class CardUIViewPool
    {
        private readonly ObjectPool<CardUIView> _pool;

        public CardUIViewPool(CardUIView prefab, int initialCapacity, Transform parent)
        {
            _pool = new ObjectPool<CardUIView>(prefab, initialCapacity, maxSize: -1, parent);
        }

        public CardUIView Get(CardModel model)
        {
            var view = _pool.Get();
            if (view == null) return null;
            view.ApplyCardData(model);
            return view;
        }

        public void Release(CardUIView view)
        {
            _pool.Release(view);
        }
    }
}
