using System.Collections.Generic;
using Data.Card;
using Gameplay.Card;
using Managers;
using UnityEngine;

namespace Gameplay.Target
{
    /// <summary>随机/全量目标解析服务（纯 C# 静态）：候选宇宙（TargetResolver）→ RandomManager 抽样。
    /// SelectionMode.Random：合法候选集中无放回抽 TargetCount 个（GetNextInt 单次采样约定）；
    /// SelectionMode.All：返回全部合法候选。
    /// 候选不足 TargetCount → 返回实际能抽到的数量（调用方按 Skipped / 跳过处理）。
    /// 出牌随机卡（RngSystem.CardTarget）与 buff 触发效果（RngSystem.BuffTarget）共用，随机流隔离。</summary>
    public static class RandomTargetResolver
    {
        public static List<int> Resolve(TargetSpec spec, ITargetSource source, RngSystem channel)
        {
            var valid = TargetResolver.Resolve(source, System.Array.Empty<int>());
            if (spec.SelectionMode == SelectionMode.All)
                return new List<int>(valid);

            var pool = new List<int>(valid);
            var count = Mathf.Min(spec.TargetCount, pool.Count);
            var result = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                int index = RandomManager.Instance.GetNextInt(channel, 0, pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);   // 无放回
            }
            return result;
        }
    }
}
