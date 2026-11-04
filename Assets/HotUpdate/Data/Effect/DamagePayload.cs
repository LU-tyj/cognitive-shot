using System;
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;

namespace Data.Effect
{
    /// <summary>摧毁节点集。AreaShape 非 None 时选择会话经扩展器展开成组（范围攻击卡）。</summary>
    [Serializable]
    [AddTypeMenu("Data/Effect/Damage")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "DamagePayload")]
    public sealed class DamagePayload : NodeAreaPayload
    {
        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
            => new DamageNodeAction(ToArray(selectedIds), sourceContext.OwnerPlayerId);
    }
}
