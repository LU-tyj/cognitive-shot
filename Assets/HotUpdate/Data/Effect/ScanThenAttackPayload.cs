using System;
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;

namespace Data.Effect
{
    [Serializable, AddTypeMenu("Data/Effect/ScanThenAttack")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "ScanThenAttackPayload")]
    public sealed class ScanThenAttackPayload : NodeAreaPayload
    {
        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
            => selectedIds?.Count == 1 ? new ScanThenAttackAction(selectedIds[0], sourceContext.OwnerPlayerId) : null;
    }
}
