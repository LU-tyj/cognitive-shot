using System;
using UnityEngine;
using Utils.EventBus;

namespace Data.Buff
{
    /// <summary>抽牌失败触发器（无条件命中）：抽牌失败联动（加速终结）。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/Trigger/DrawFailed")]
    public sealed class DrawFailedTrigger : BuffTrigger<DrawFailedEvent>
    {
        protected override bool Evaluate(DrawFailedEvent e) => true;
    }
}
