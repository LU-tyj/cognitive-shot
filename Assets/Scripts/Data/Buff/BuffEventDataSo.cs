using System;
using System.Collections.Generic;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>BuffEvent ⇋ IEvent 配对表（单资产）：BuffEventHandler 逐行解析 TypeName 反射订阅。</summary>
    [CreateAssetMenu(menuName = "Data/Buff/BuffEventData", fileName = "BuffEventData")]
    public class BuffEventDataSo : ScriptableObject
    {
        [SerializeField] private List<BuffEventMapping> _mappings = new();
        public IReadOnlyList<BuffEventMapping> Mappings => _mappings;

        private void OnValidate()
        {
            if (_mappings == null) return;
            var seen = new HashSet<BuffEvent>();
            foreach (var mapping in _mappings)
            {
                if (mapping == null) continue;
                if (mapping.Event == BuffEvent.OnAdd)
                {
                    // 新行默认 OnAdd + 空 TypeName = 未配置，静默；选了类型才算故意配对 OnAdd
                    if (!string.IsNullOrEmpty(mapping.TypeName))
                        Debug.LogError($"[BuffEventData] {name}: OnAdd 不是领域事件，不应入配对表", this);
                    continue;
                }
                if (!seen.Add(mapping.Event))
                    Debug.LogError($"[BuffEventData] {name}: 重复的 {mapping.Event} 配对", this);
                else if (string.IsNullOrEmpty(mapping.TypeName))
                    Debug.LogWarning($"[BuffEventData] {name}: {mapping.Event} 未选择事件类型", this);
                else if (Type.GetType(mapping.TypeName) == null)
                    Debug.LogWarning($"[BuffEventData] {name}: {mapping.TypeName} 无法解析", this);
            }
        }
    }

    /// <summary>一行 = 一对：左列事件枚举，右列 IEvent 实现类型（存装配限定名，Editor 侧下拉选择）。</summary>
    [Serializable]
    public class BuffEventMapping
    {
        public BuffEvent Event;

        [BuffEventType] public string TypeName;
    }
}
