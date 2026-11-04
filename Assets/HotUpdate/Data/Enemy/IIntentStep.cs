using System;
using System.Collections.Generic;
using System.Linq;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Gameplay.Data;
using Gameplay.Enemy.EnemyAI;
using UnityEngine;

namespace Data.Enemy
{
    public enum IntentType
    {
        Scan,
        Damage,
        Move,
        Special,
    }

    /// <summary>
    /// 敌方意图步骤：SO 内嵌不可变数据。Type 供揭示事件与展示层使用；
    /// Resolver 为 null 表示无需目标选择（如固定区域侦察）；Build 是目标已锁定的纯翻译，执行只经 ActionQueue。
    /// </summary>
    public interface IIntentStep
    {
        IntentType Type { get; }

        IIntentResolver Resolver { get; }

        IGameAction Build(IReadOnlyList<int> lockedTargets);
    }

    /// <summary>攻击意图：Top-K 概率选点，摧毁目标节点。</summary>
    [Serializable]
    [AddTypeMenu("Data/Enemy/Intent/Damage")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Enemy", "Assembly-CSharp", "DamageStep")]
    public sealed class DamageStep : IIntentStep
    {
        [Tooltip("本次意图锁定的目标节点数量（≥1）。候选池取概率最高的 max(K, TargetCount) 个 + 边界平局扩展，池内不放回抽取")]
        [Min(1)]
        public int TargetCount = 1;

        public IntentType Type => IntentType.Damage;

        public IIntentResolver Resolver => new TopKResolver(TargetCount);

        public IGameAction Build(IReadOnlyList<int> lockedTargets)
            => lockedTargets == null || lockedTargets.Count == 0
                ? null
                : new DamageNodeAction(lockedTargets.ToArray(), 1 - (Managers.BattleManager.Instance?.LocalPlayerId ?? 0));
    }

    /// <summary>侦察意图：Top-K 概率选点，探查目标节点（扫描叠层对双方可见）。</summary>
    [Serializable]
    [AddTypeMenu("Data/Enemy/Intent/Scan")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Enemy", "Assembly-CSharp", "ScanStep")]
    public sealed class ScanStep : IIntentStep
    {
        [Tooltip("本次意图探查的目标节点数量（≥1）。候选池取概率最高的 max(K, TargetCount) 个 + 边界平局扩展，池内不放回抽取")]
        [Min(1)]
        public int TargetCount = 1;

        [Tooltip("扫描叠层类型（双边透明的侦察结果展示方式）")]
        public OverlayType OverlayType = OverlayType.Ephemeral;

        public IntentType Type => IntentType.Scan;

        public IIntentResolver Resolver => new TopKResolver(TargetCount);

        public IGameAction Build(IReadOnlyList<int> lockedTargets)
            => lockedTargets == null || lockedTargets.Count == 0
                ? null
                : new ScanNodeAction(lockedTargets.ToArray(), OverlayType);
    }
}
