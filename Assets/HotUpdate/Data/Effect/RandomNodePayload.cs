using System;
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>Random starter effects resolve their live candidates only when the action executes.</summary>
    [Serializable]
    [AddTypeMenu("Data/Effect/RandomNodes")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "RandomNodePayload")]
    public sealed class RandomNodePayload : EffectPayload
    {
        [SerializeField] private bool _scan;
        [SerializeField] private int _count = 1;
        public override bool ValidateConfiguration() => base.ValidateConfiguration() && _count > 0;
        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
            => new RandomNodeAction(_scan, _count, sourceContext.OwnerPlayerId);
    }
}
