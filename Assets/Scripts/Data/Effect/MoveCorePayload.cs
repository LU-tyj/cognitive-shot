using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>移动己方核心。AreaShape（Cross）表达目的地派生——解析层按形状展开相邻节点随机取 1，平铺为 [from, to]。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/MoveCorePayload", fileName = "MoveCorePayload")]
    public sealed class MoveCorePayload : NodeAreaPayload
    {
        public override IGameAction Build(IReadOnlyList<int> selectedIds)
        {
            if (selectedIds == null || selectedIds.Count < 2) return null;
            return new MoveCoreAction(selectedIds[0], selectedIds[1]);
        }
    }
}
