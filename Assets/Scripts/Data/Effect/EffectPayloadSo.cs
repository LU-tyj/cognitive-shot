using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>效果负载基类：类型即判别符，Build 把解析层产出的确定目标翻译为 GA（纯翻译函数，零环境依赖）。</summary>
    public abstract class EffectPayloadSo : ScriptableObject
    {
        /// <summary>装配期构建 GA。selectedIds 为域无关的确定实体 ID（可为空：无目标效果）。
        /// 目标不足无法构建时返回 null，由装配层跳过并警告。</summary>
        public abstract IGameAction Build(IReadOnlyList<int> selectedIds);

        protected static int[] ToArray(IReadOnlyList<int> ids)
        {
            if (ids == null || ids.Count == 0) return System.Array.Empty<int>();
            var array = new int[ids.Count];
            for (int i = 0; i < ids.Count; i++)
                array[i] = ids[i];
            return array;
        }
    }
}
