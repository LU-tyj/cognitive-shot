using System;
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    public enum CoreDeathEffectKind { BombardRandomAdjacent, ScanAdjacent }

    [Serializable, AddTypeMenu("Data/Effect/CoreDeath")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "CoreDeathPayload")]
    public sealed class CoreDeathPayload : EffectPayload
    {
        [SerializeField] private CoreDeathEffectKind _kind;
        public CoreDeathEffectKind Kind => _kind;
        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
            => sourceContext.TriggerNodeId.HasValue ? new CoreDeathAction(
                sourceContext.TriggerNodeId.Value, _kind, sourceContext.OwnerPlayerId) : null;
    }
}
