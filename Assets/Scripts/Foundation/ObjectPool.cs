using System.Collections.Generic;
using UnityEngine;

namespace Utils
{
    public class ObjectPool<T> where T : Component
    {
        private readonly Queue<T> _pool = new();
        private readonly T _prefab;
        private readonly Transform _parent;
        private readonly int _maxSize;

        private int _totalCreated;

        public int CountInactive => _pool.Count;
        public int CountActive => _totalCreated - _pool.Count;

        /// <param name="prefab">池化的 Prefab</param>
        /// <param name="defaultCapacity">预实例化数量（不超过 maxSize）</param>
        /// <param name="maxSize">池中最大闲置对象数，-1 = 无上限。超过时 Release 会 Destroy 而非入池</param>
        /// <param name="parent">实例化的父节点，null = 场景根</param>
        public ObjectPool(T prefab, int defaultCapacity = 10, int maxSize = -1, Transform parent = null)
        {
            _prefab = prefab;
            _parent = parent;
            _maxSize = maxSize;

            var cap = maxSize >= 0 ? Mathf.Min(defaultCapacity, maxSize) : defaultCapacity;
            for (int i = 0; i < cap; i++)
                CreateAndEnqueue();
        }

        /// <summary>
        /// 从池中取出一个实例并 SetActive(true)。池空时自动 Instantiate 扩容，始终返回有效对象。
        /// </summary>
        public T Get()
        {
            if (_pool.Count > 0)
            {
                var obj = _pool.Dequeue();
                obj.gameObject.SetActive(true);
                return obj;
            }

            var newObj = CreateNew();
            newObj.gameObject.SetActive(true);
            return newObj;
        }

        /// <summary>
        /// 将实例 SetActive(false) 后放回池中。若池中闲置对象已达 maxSize，则直接 Destroy。
        /// </summary>
        public void Release(T obj)
        {
            if (obj == null) return;

            obj.gameObject.SetActive(false);

            if (_maxSize >= 0 && _pool.Count >= _maxSize)
            {
                Object.Destroy(obj.gameObject);
                _totalCreated--;
                return;
            }

            _pool.Enqueue(obj);
        }

        private void CreateAndEnqueue()
        {
            var obj = CreateNew();
            obj.gameObject.SetActive(false);
            _pool.Enqueue(obj);
        }

        private T CreateNew()
        {
            var obj = Object.Instantiate(_prefab, _parent);
            _totalCreated++;
            return obj;
        }
    }
}
