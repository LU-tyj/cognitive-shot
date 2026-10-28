using UnityEngine;

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Utils.EventBus;
#endif

namespace Data.Buff
{
    public sealed class BuffEventTypeAttribute : PropertyAttribute { }

#if UNITY_EDITOR
    /// <summary>IEvent 类型列下拉（仅结构体实现）：显示全名，存储装配限定名。</summary>
    [CustomPropertyDrawer(typeof(BuffEventTypeAttribute))]
    public sealed class BuffEventTypeDrawer : PropertyDrawer
    {
        private static List<Type> s_types;
        private static string[] s_names;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EnsureTypes();

            int selected = -1;
            for (int i = 0; i < s_types.Count; i++)
                if (property.stringValue == s_types[i].AssemblyQualifiedName) { selected = i; break; }

            int offset = 0;
            var names = s_names;
            if (selected < 0)
            {
                offset = 1;
                names = new string[s_names.Length + 1];
                names[0] = string.IsNullOrEmpty(property.stringValue) ? "(None)" : $"Missing: {property.stringValue}";
                Array.Copy(s_names, 0, names, 1, s_names.Length);
            }

            position = EditorGUI.PrefixLabel(position, label);
            int picked = EditorGUI.Popup(position, selected + offset, names);
            int typeIndex = picked - offset;
            if (picked >= offset && typeIndex != selected)
                property.stringValue = s_types[typeIndex].AssemblyQualifiedName;
        }

        private static void EnsureTypes()
        {
            if (s_names != null) return;
            s_types = TypeCache.GetTypesDerivedFrom<IEvent>()
                .Where(t => t.IsValueType)
                .OrderBy(t => t.FullName)
                .ToList();
            s_names = s_types.Select(t => t.FullName).ToArray();
        }
    }
#endif
}
