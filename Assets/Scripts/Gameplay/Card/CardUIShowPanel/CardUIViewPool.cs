using UnityEngine;
using Utils;

namespace Gameplay.Card.CardUIShowPanel
{
    /// <summary>
    /// ObjectPool&lt;CardUIView&gt; 薄封装。取用绑定数据，回收时清理点击回调和悬停动画。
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
            view.ResetInteraction();
            view.ApplyCardData(model);
            return view;
        }

        public void Release(CardUIView view)
        {
            if (view == null) return;
            view.ResetInteraction();
            view.ClearCardData();
            _pool.Release(view);
        }
    }
}
