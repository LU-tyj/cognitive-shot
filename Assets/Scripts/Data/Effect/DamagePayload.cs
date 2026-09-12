using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>摧毁节点集。AreaShape 非 None 时选择会话经扩展器展开成组（范围攻击卡）。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/DamagePayload", fileName = "DamagePayload")]
    public sealed class DamagePayload : NodeAreaPayload
    {
        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => new DamageNodeAction(ToArray(selectedIds));
    }
}
