using System;
using System.Collections.Generic;
using UnityEngine;

namespace Data.Enemy
{
    /// <summary>敌方行为配置：嵌套树直接序列化，零索引、零交叉引用，纯 Inspector 可配置。</summary>
    [CreateAssetMenu(menuName = "Data/Enemy/EnemyAI", fileName = "EnemyAIData")]
    public class EnemyAIDataSo : ScriptableObject
    {
        [Tooltip("主循环行为链：每元素 = 一回合意图组，链尾自动回链头")]
        public IntentChain MainChain;

        [Tooltip("全局响应分支：任意时刻都响应（如血量低于阈值永久切换狂暴模式）")]
        public List<TriggerBranch> GlobalBranches = new();

        [Tooltip("Top-K 公式偏移：k = 剩余核心数 + 2 + TopKOffset。精英/BOSS 为负（更精确），难度越高越小")]
        public int TopKOffset;

        private void OnValidate()
        {
            if (MainChain == null)
            {
                Debug.LogWarning("[EnemyAIData] Main chain not configured", this);
                return;
            }

            var ids = new HashSet<string>();
            ValidateChain(MainChain, "Main Chain", 0, ids);

            for (int i = 0; i < GlobalBranches.Count; i++)
            {
                var branch = GlobalBranches[i];
                if (branch == null) continue;
                branch.Trigger?.Validate();
                if (branch.Response != null)
                    ValidateChain(branch.Response, $"Global Branch[{i}]", 1, ids);
                else
                    Debug.LogWarning($"[EnemyAIData] Global Branch[{i}] has no response chain", this);
            }
        }

        private static void ValidateChain(IntentChain chain, string label, int depth, HashSet<string> ids)
        {
            if (!string.IsNullOrEmpty(chain.Id) && !ids.Add(chain.Id))
                Debug.LogWarning($"[EnemyAIData] Duplicate chain Id: {chain.Id}");

            if (chain.Turns == null || chain.Turns.Count == 0)
            {
                Debug.LogWarning($"[EnemyAIData] {label} has empty Turns");
                return;
            }

            for (int i = 0; i < chain.Turns.Count; i++)
            {
                var node = chain.Turns[i];
                if (node == null)
                {
                    Debug.LogWarning($"[EnemyAIData] {label} turn {i + 1} is null");
                    continue;
                }

                if (node.Steps == null || node.Steps.Count == 0 || node.Steps.TrueForAll(entry => entry?.Step == null))
                    Debug.LogWarning($"[EnemyAIData] {label} turn {i + 1} has no valid intent steps");

                if (depth + 1 > 2 && node.Branches is { Count: > 0 })
                    Debug.LogWarning($"[EnemyAIData] {label} turn {i + 1} node-level branch nesting exceeds 2 levels");

                foreach (var branch in node.Branches)
                {
                    if (branch == null) continue;
                    branch.Trigger?.Validate();
                    if (branch.Response != null)
                        ValidateChain(branch.Response, $"{label} turn {i + 1} branch", depth + 1, ids);
                }
            }
        }
    }

    /// <summary>一条行为链 = 多回合意图序列，链尾自动回链头循环。临时响应链执行完后经返回栈回到主链。</summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Enemy", "Assembly-CSharp", "IntentChain")]
    public class IntentChain
    {
        [Tooltip("链标识，如「常规循环」「狂暴模式」")]
        public string Id;

        [Tooltip("每元素 = 一回合的意图组")]
        public List<IntentPatternNode> Turns = new();
    }

    /// <summary>一回合的意图组：同回合同时揭示、按配置顺序结算。</summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Enemy", "Assembly-CSharp", "IntentPatternNode")]
    public class IntentPatternNode
    {
        [Tooltip("本回合意图组：同回合同时揭示、按配置顺序结算")]
        public List<IntentStepEntry> Steps = new();

        [Tooltip("节点级响应：仅当游标位于本回合时生效（可选，多数敌人留空）")]
        public List<TriggerBranch> Branches = new();
    }

    /// <summary>一次意图执行（Steps 列表中每条目 = 一条意图）。保留为序列化容器。</summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Enemy", "Assembly-CSharp", "IntentStepEntry")]
    public class IntentStepEntry
    {
        [SerializeReference, SubclassSelector]
        [Tooltip("意图步骤（多态选择：Damage / Scan）")]
        public IIntentStep Step;
    }

    /// <summary>条件响应分支：触发器命中 → 进入响应链；永久切换循环自身，临时响应执行完回主链。</summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Enemy", "Assembly-CSharp", "TriggerBranch")]
    public class TriggerBranch
    {
        [SerializeReference, SubclassSelector]
        [Tooltip("触发条件（多态选择：HpThreshold / CoreDestroyed / TurnCount）")]
        public TriggerSession Trigger;

        [SerializeReference]
        [Tooltip("响应链：触发后进入的行为序列。SerializeReference 切断序列化递归环——by-value 嵌套超过 Unity 深度上限（10）会被静默截断")]
        public IntentChain Response;

        [Tooltip("true = 永久切换（循环自身不再返回，直到被另一触发器切走）；false = 执行完回主链打断处的下一回合")]
        public bool IsPermanent;
    }
}
