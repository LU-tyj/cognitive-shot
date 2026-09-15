using System;
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>抽牌。</summary>
    [Serializable]
    [AddTypeMenu("Data/Effect/DrawCard")]
    public sealed class DrawCardPayload : EffectPayload
    {
        [SerializeField] private int _count = 1;
        public int Count => _count;

        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => new DrawCardAction(_count);
    }
}
