using System;
using System.Collections.Generic;
using Data.Card;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>获得卡牌：模板 × 数量。</summary>
    [Serializable]
    [AddTypeMenu("Data/Effect/GainCard")]
    public sealed class GainCardPayload : EffectPayload
    {
        [SerializeField] private CardDataSo _template;
        [SerializeField] private int _count = 1;

        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => _template != null ? new GainCardAction(_template, _count) : null;
    }
}
