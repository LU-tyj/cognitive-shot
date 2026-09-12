using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>抽牌。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/DrawCardPayload", fileName = "DrawCardPayload")]
    public sealed class DrawCardPayload : EffectPayloadSo
    {
        [SerializeField] private int _count = 1;
        public int Count => _count;

        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => new DrawCardAction(_count);
    }
}
