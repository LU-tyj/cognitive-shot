using System;
using System.Collections.Generic;
using Data.Effect;
using Gameplay.Card;
using Gameplay.Target;
using UnityEngine;

namespace Data.Card
{
    /// <summary>效果描述符：负载 + 目标规格。目标信息唯一存在于 entry（卡级不设目标字段）。</summary>
    [Serializable]
    public class CardEffectEntry
    {
        [SerializeField] private EffectPayloadSo _payload;
        [SerializeField] private TargetSpec _targetSpec = new();

        public EffectPayloadSo Payload => _payload;
        public TargetSpec TargetSpec => _targetSpec;
    }

    /// <summary>目标规格：只承载选择会话消费的字段（域 / 选法 / 次数 / 约束），不含形状。</summary>
    [Serializable]
    public class TargetSpec
    {
        [SerializeField] private TargetType _targetType = TargetType.None;
        [SerializeField] private SelectionMode _selectionMode = SelectionMode.None;
        [SerializeField] private int _targetCount = 1;
        [SerializeReference] private List<ITargetFilter> _filters;

        public TargetType TargetType => _targetType;
        public SelectionMode SelectionMode => _selectionMode;
        public int TargetCount => _targetCount;
        public IReadOnlyList<ITargetFilter> Filters => _filters != null ? _filters : Array.Empty<ITargetFilter>();
    }
}
