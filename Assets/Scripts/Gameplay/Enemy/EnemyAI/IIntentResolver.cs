using System;
using System.Collections.Generic;
using Gameplay.Data;
using Managers;
using UnityEngine;

namespace Gameplay.Enemy.EnemyAI
{
    /// <summary>
    /// 意图目标选择算法：从概率矩阵 + 战场公开状态产出锁定节点集。
    /// K 由调用方（EnemyAIRuntime.EquipIntents）按「剩余核心数 + 2 + TopKOffset」计算后传入，Resolver 不自己持有 K。
    /// 返回空 = 无合法目标，调用方按 Skip 政策放弃该意图。
    /// </summary>
    public interface IIntentResolver
    {
        IReadOnlyList<int> Resolve(ProbabilityMatrix matrix, BattleFieldModel battlefield, int k);
    }

    /// <summary>
    /// Top-K 随机：候选池 = 概率最高的 max(K, N) 个合法节点 + 边界平局扩展，池内不放回抽 N 个互异节点。
    /// 攻击 / 侦察共用；N 为意图自身配置（DamageStep / ScanStep 的 TargetCount），K 由调用方按「剩余核心数 + 2 + TopKOffset」传入。
    /// 可用候选不足 N 时打满可用的。随机走 RandomManager。
    /// </summary>
    public sealed class TopKResolver : IIntentResolver
    {
        private readonly int _targetCount;

        public TopKResolver(int targetCount = 1)
        {
            _targetCount = Math.Max(1, targetCount);
        }

        public IReadOnlyList<int> Resolve(ProbabilityMatrix matrix, BattleFieldModel battlefield, int k)
        {
            var candidates = new List<int>();
            foreach (var node in battlefield.NodeModels)
            {
                if (node.IsDestroyed) continue;
                if (matrix.GetProbability(node.NodeId) > 0f)
                    candidates.Add(node.NodeId);
            }

            if (candidates.Count == 0) return Array.Empty<int>();

            candidates.Sort((a, b) => matrix.GetProbability(b).CompareTo(matrix.GetProbability(a)));
            int window = Math.Min(Math.Max(1, Math.Max(k, _targetCount)), candidates.Count);
            float cutoff = matrix.GetProbability(candidates[window - 1]);
            while (window < candidates.Count && matrix.GetProbability(candidates[window]) >= cutoff)
                window++;

            int take = Math.Min(_targetCount, window);
            if (take == window) return candidates.GetRange(0, take);

            for (int i = 0; i < take; i++)
            {
                int j = i + RandomIndex(window - i);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }
            return candidates.GetRange(0, take);
        }

        private static int RandomIndex(int count)
            => RandomManager.Instance != null
                ? RandomManager.Instance.GetNextInt(RngSystem.EnemyAI, 0, count)
                : UnityEngine.Random.Range(0, count);
    }
}
