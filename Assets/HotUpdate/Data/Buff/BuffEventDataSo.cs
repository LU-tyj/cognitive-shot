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
                        Debug.LogError($"[BuffEventData] {name}: OnAdd is not a domain event and should not be in the pairing table", this);
                    continue;
                }
                if (!seen.Add(mapping.Event))
                    Debug.LogError($"[BuffEventData] {name}: duplicate {mapping.Event} pairing", this);
                else if (string.IsNullOrEmpty(mapping.TypeName))
                    Debug.LogWarning($"[BuffEventData] {name}: {mapping.Event} has no event type selected", this);
                else if (Type.GetType(mapping.TypeName) == null)
                    Debug.LogWarning($"[BuffEventData] {name}: {mapping.TypeName} cannot be resolved", this);
            }
        }
    }

    /// <summary>一行 = 一对：左列事件枚举，右列 IEvent 实现类型（存装配限定名，Editor 侧下拉选择）。</summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Buff", "Assembly-CSharp", "BuffEventMapping")]
    public class BuffEventMapping
    {
        public BuffEvent Event;

        [BuffEventType] public string TypeName;
    }
}
