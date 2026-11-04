using System;
using System.Collections.Generic;
using Data.Card;
using Gameplay.Battle.ActionQueue;
using UnityEngine;

namespace Data.Effect
{
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "EffectPayload")]
    public abstract class EffectPayload : IEffect
    {
        [SerializeField] private TargetSpec _targetSpec = new();

        public virtual bool ValidateConfiguration() => _targetSpec != null;

        public TargetSpec TargetSpec => _targetSpec;

        public abstract IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext);

        /// <summary>MemberwiseClone + TargetSpec 深拷贝；子类新增可变引用字段须重写。</summary>
        public virtual IEffect Clone()
        {
            var copy = (EffectPayload)MemberwiseClone();
            copy._targetSpec = _targetSpec?.Clone();
            return copy;
        }

        protected static int[] ToArray(IReadOnlyList<int> ids)
        {
            if (ids == null || ids.Count == 0) return Array.Empty<int>();
            var array = new int[ids.Count];
            for (int i = 0; i < ids.Count; i++)
                array[i] = ids[i];
            return array;
        }
    }
}
