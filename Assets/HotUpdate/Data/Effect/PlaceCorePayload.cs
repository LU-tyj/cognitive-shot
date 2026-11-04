using System;
using System.Collections.Generic;
using Data.Buff;
using Data.Card;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    [Serializable, AddTypeMenu("Data/Effect/PlaceCore")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "PlaceCorePayload")]
    public sealed class PlaceCorePayload : NodeAreaPayload
    {
        [SerializeField] private bool _isReal;
        [SerializeField] private CardSuit _color = CardSuit.Silver;
        [SerializeField] private List<BuffDataSo> _buffs = new();
        public bool IsReal => _isReal;
        public CardSuit Color => _color;
        public IReadOnlyList<BuffDataSo> Buffs => _buffs;
        public override bool ValidateConfiguration() => base.ValidateConfiguration() && _buffs != null && !_buffs.Contains(null);
        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
            => selectedIds == null || selectedIds.Count == 0 ? null :
                new PlaceCoreAction(ToArray(selectedIds), sourceContext.OwnerPlayerId, _isReal, _color, _buffs.ToArray());
        public override IEffect Clone()
        {
            var copy = (PlaceCorePayload)base.Clone();
            copy._buffs = new List<BuffDataSo>(_buffs);
            return copy;
        }
    }
}
