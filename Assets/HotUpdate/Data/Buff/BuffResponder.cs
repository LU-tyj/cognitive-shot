using System;
using UnityEngine;
using Data.Card;

namespace Data.Buff
{
    /// <summary>响应器：事件 + 消耗次数。TriggerResponder 决定何时执行 Effects，TickResponder 决定寿命。
    /// 耗尽判定 = Count > 0 && Remaining <= 0（Count <= 0 为永久）。Remaining 为逐实例状态，Tick 侧即叠加值。</summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Buff", "Assembly-CSharp", "BuffResponder")]
    public class BuffResponder
    {
        [Tooltip("OnAdd = 挂载时执行一次（仅 TriggerResponder 可用）")]
        public BuffEvent Event;

        [Tooltip("每 N 次匹配事件消耗一次（>=1）")]
        public int Every = 1;

        [Tooltip("<=0 = 永久；>0 = 可消耗次数（耗尽移除整个 buff）")]
        public int Count = -1;

        [Tooltip("CardPlayed 仅匹配载体玩家")]
        public bool OnlyCarrierPlayer = true;
        [Tooltip("核心死亡只匹配敌方攻击；未指定攻击方的移除不会匹配")]
        public bool OnlyDestroyedByOpponent;
        [Tooltip("CardPlayed 必须采用此 Modifier 来源（下一张牌来源需开启）")]
        public bool RequireUsedModifierSource;
        public bool FilterCardType;
        public CardType RequiredCardType;

        public bool IsUnlimited => Count <= 0;
        public bool IsExhausted => !IsUnlimited && Remaining <= 0;
        [HideInInspector] public int Remaining;
        [NonSerialized] private int _seen;

        public void Reset()
        {
            if (Every < 1) throw new ArgumentOutOfRangeException(nameof(Every));
            Remaining = Count;
            _seen = 0;
        }

        public BuffResponder Clone() => (BuffResponder)MemberwiseClone();

        /// <summary>事件到达：Every 门控通过且消耗一次 Remaining 时返回 true。</summary>
        public bool Consume() => TryRespond(Event);

        public bool TryRespond(BuffEvent evt, bool matches = true)
        {
            if (!matches || evt != Event || IsExhausted) return false;
            if (Every < 1) throw new InvalidOperationException("Every must be >= 1");
            if (++_seen < Every) return false;
            _seen = 0;
            if (!IsUnlimited) Remaining--;
            return true;
        }
    }
}
