using System.Collections.Generic;
using Data.Effect;
using Gameplay.Battle.Buff;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>buff 定义：展示元数据 + Effects + 触发/寿命两个响应器。资产引用即 buff 身份（叠加合并键、HasBuff 查询键）。</summary>
    [CreateAssetMenu(menuName = "Data/Buff/Buff", fileName = "BuffData")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Buff", "Assembly-CSharp", "BuffDataSo")]
    public class BuffDataSo : ScriptableObject
    {
        public string BuffName;
        public string BuffDescription;
        public Sprite BuffIcon;

        [Tooltip("<0 = 不可叠加；0 = 无限叠加；>0 = 叠加值（Remaining）上限")]
        public int MaxStack = -1;

        [Tooltip("保留的旧字段；结算顺序使用登记顺序")]
        public int Priority; // Legacy serialized metadata; execution follows registration order.

        [SerializeReference, SubclassSelector]
        public List<IEffect> Effects = new();

        [Tooltip("何时执行 Effects；Event = OnAdd 时挂载即执行一次。null = 纯寿命/标记")]
        [SerializeReference]
        public BuffResponder TriggerResponder;

        [Tooltip("寿命：每次命中消耗 1 点 Remaining（= 叠加值），耗尽移除整个 buff。null = 无限寿命")]
        [SerializeReference]
        public BuffResponder TickResponder;

        /// <summary>数据 → 运行时实例的唯一边界：逐实例深拷贝 + Reset（资产保持只读）。
        /// playerId = 载体（己方 = LocalPlayerId，敌方 = 1 − LocalPlayerId），ownerPlayerId = 授予方。</summary>
        public BuffRuntime CreateRuntime(int playerId, int ownerPlayerId, int? boundCoreId = null)
        {
            var trigger = TriggerResponder?.Clone();
            var tick = TickResponder?.Clone();
            trigger?.Reset();
            tick?.Reset();
            return new BuffRuntime(playerId, ownerPlayerId, this, CloneEffects(), trigger, tick, boundCoreId);
        }

        private List<IEffect> CloneEffects()
        {
            var list = new List<IEffect>(Effects.Count);
            foreach (var effect in Effects)
                list.Add(effect?.Clone());
            return list;
        }

        private void OnValidate()
        {
            if ((TriggerResponder != null && TriggerResponder.Every < 1) ||
                (TickResponder != null && TickResponder.Every < 1))
                Debug.LogError($"[BuffData] {name}: Every must be >= 1", this);
            if (TickResponder != null && TickResponder.Event == BuffEvent.OnAdd)
                Debug.LogError($"[BuffData] {name}: lifetime responder cannot be OnAdd", this);
            if (TriggerResponder == null && TickResponder == null)
                Debug.LogError($"[BuffData] {name}: at least one Responder must be configured", this);
            if (Effects.Count > 0 && TriggerResponder == null)
                Debug.LogWarning($"[BuffData] {name}: has Effects but no TriggerResponder, effects will never run", this);
            if (MaxStack >= 0 && TickResponder == null)
                Debug.LogWarning($"[BuffData] {name}: MaxStack has no effect without a TickResponder", this);
            if (MaxStack >= 0 && TickResponder != null && TickResponder.Count <= 0)
                Debug.LogWarning($"[BuffData] {name}: permanent lifetime cannot stack, MaxStack has no effect", this);
        }
    }
}
