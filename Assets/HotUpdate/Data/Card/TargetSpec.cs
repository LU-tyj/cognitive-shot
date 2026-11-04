using System;
using System.Collections.Generic;
using System.Linq;
using Gameplay.Card;
using Gameplay.Target;
using UnityEngine;

namespace Data.Card
{
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Card", "Assembly-CSharp", "TargetSpec")]
    public class TargetSpec
    {
        [SerializeField] private TargetType _targetType = TargetType.None;
        [SerializeField] private SelectionMode _selectionMode = SelectionMode.None;
        [SerializeField] private int _targetCount = 1;
        [SerializeReference, SubclassSelector] private List<ITargetFilter> _filters;

        public TargetType TargetType => _targetType;
        public SelectionMode SelectionMode => _selectionMode;
        public int TargetCount => _targetCount;
        public IReadOnlyList<ITargetFilter> Filters => _filters != null ? _filters : Array.Empty<ITargetFilter>();

        public TargetSpec() { }
        public TargetSpec(TargetType targetType, SelectionMode mode, int count)
        { _targetType = targetType; _selectionMode = mode; _targetCount = count; }

        public TargetSpec Clone()
        {
            return new TargetSpec
            {
                _targetType = _targetType,
                _selectionMode = _selectionMode,
                _targetCount = _targetCount,
                _filters = _filters?.Select(f => f.Clone()).ToList()
                           ?? new List<ITargetFilter>()
            };
        }
    }
}
