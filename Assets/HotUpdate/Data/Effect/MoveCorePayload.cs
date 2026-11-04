using System;
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Managers;

namespace Data.Effect
{
    /// <summary>移动己方核心。AreaShape（Cross）表达目的地派生——解析层按形状展开相邻节点随机取 1，平铺为 [from, to]。</summary>
    [Serializable]
    [AddTypeMenu("Data/Effect/MoveCore")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "MoveCorePayload")]
    public sealed class MoveCorePayload : NodeAreaPayload
    {
        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
        {
            if (selectedIds == null || selectedIds.Count < 2) return null;
            return new MoveCoreAction(selectedIds[0], selectedIds[1], sourceContext.OwnerPlayerId,
                selectedIds.Count > 2 ? selectedIds[2] : (int?)null);
        }
    }
}
