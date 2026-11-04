using System.Text;
using UnityEngine;

namespace Managers
{
    public enum RngSystem
    {
        /// <summary>卡牌系统：牌库洗牌（战斗开始回洗后洗牌，Fisher-Yates 每次取一个 [0, i+1)）</summary>
        CardShuffle,
        /// <summary>卡牌系统：随机抽牌（预留——当前抽牌为抽顶，无随机消耗；未来"随机抽/随机弃"类效果使用）</summary>
        CardDraw,
        /// <summary>卡牌系统：Random 卡随机目标抽取</summary>
        CardTarget,
        /// <summary>战斗系统：核心随机位移（烟雾结算）</summary>
        CoreMove,
        /// <summary>战斗系统：敌方 AI 目标随机（Top-K 抽取 / 扫描锚点平局）</summary>
        EnemyAI,
        /// <summary>战斗系统：buff 触发效果随机目标抽样</summary>
        BuffTarget,
        // ── 哨兵：枚举值数量，不要放在它下面 ──
        _Count
    }

    /// <summary>
    /// 随机数管理器。
    /// 为每个子系统（以 RngSystem 标识）维护独立的伪随机序列，
    /// 支持种子（seed）驱动的确定性重放和完全随机的即时获取。
    /// </summary>
    public class RandomManager : Singleton<RandomManager>
    {
        /// <summary>单个子系统的缓存随机状态</summary>
        private class CachedRng
        {
            public System.Random Random;
            public int Count;
        }

        /// <summary>子系统缓存，以数组索引对应 RngSystem 枚举值</summary>
        private readonly CachedRng[] _rngCache = new CachedRng[(int)RngSystem._Count];

        #region Seed 设置方法
        /// <summary>当前跑团的主种子。空字符串 = 未初始化（此时 GetNext* 降级为纯随机）。</summary>
        public string MasterSeed { get; private set; } = "";

        /// <summary>是否已设置种子（即是否处于可重放模式）</summary>
        public bool HasSeed => !string.IsNullOrEmpty(MasterSeed);

        /// <summary>
        /// 设置主种子并重置所有子系统缓存。
        /// 通常在开始新跑团时调用。
        /// </summary>
        public void SetSeed(string seed)
        {
            MasterSeed = seed ?? "";
            System.Array.Clear(_rngCache, 0, _rngCache.Length);
        }

        /// <summary>
        /// 生成一个随机种子字符串。
        /// 字符集 0-9 + A-Z（排除易混淆字符 I/O），默认长度 10。
        /// </summary>
        public static string GenerateSeed(int length = 10)
        {
            const string chars = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
                sb.Append(chars[UnityEngine.Random.Range(0, chars.Length)]);
            return sb.ToString();
        }

        /// <summary>
        /// 将任意字符串映射为确定性哈希值。
        /// 相同输入永远产生相同输出，用于将 seed + systemName 转换为 System.Random 的种子。
        /// </summary>
        public static int GetDeterministicHashCode(string str)
        {
            int num = 352654597;
            int num2 = num;
            for (int i = 0; i < str.Length; i += 2)
            {
                num = ((num << 5) + num) ^ str[i];
                if (i == str.Length - 1) break;
                num2 = ((num2 << 5) + num2) ^ str[i + 1];
            }
            return num + num2 * 1566083941;
        }
        #endregion

        #region 随机数方法
        /// <summary>获取 [0, 1) 的伪随机浮点数</summary>
        public float GetNextFloat(RngSystem system)
        {
            if (!HasSeed)
                return UnityEngine.Random.value;

            var cached = GetOrCreateRng(system);
            cached.Count++;
            return (float)cached.Random.NextDouble();
        }

        /// <summary>获取 [min, max) 的伪随机浮点数</summary>
        public float GetNextFloat(RngSystem system, float min, float max)
        {
            if (!HasSeed)
                return UnityEngine.Random.Range(min, max);

            var cached = GetOrCreateRng(system);
            cached.Count++;
            return min + (float)cached.Random.NextDouble() * (max - min);
        }

        /// <summary>获取 [min, max) 的伪随机整数</summary>
        public int GetNextInt(RngSystem system, int min, int max)
        {
            if (!HasSeed)
                return UnityEngine.Random.Range(min, max);

            var cached = GetOrCreateRng(system);
            cached.Count++;
            // 必须与 NextDouble 同源且单次采样：SetAllCounts 快进按 NextDouble 逐次对齐；
            // CoreCLR 的 Random.Next(min,max) 带拒绝采样、单次消耗采样数不定，会破坏读档重放
            return min + (int)(cached.Random.NextDouble() * (max - min));
        }
        #endregion
        
        #region 纯随机获取（不绑定种子，不可重放） 
        /// <summary>获取 [0, 1) 的纯随机浮点数</summary>
        public float GetPureFloat()
        {
            return UnityEngine.Random.value;
        }

        /// <summary>获取 [min, max) 的纯随机浮点数</summary>
        public float GetPureFloat(float min, float max)
        {
            return UnityEngine.Random.Range(min, max);
        }

        /// <summary>获取 [min, max) 的纯随机整数</summary>
        public int GetPureInt(int min, int max)
        {
            return UnityEngine.Random.Range(min, max);
        }
        #endregion

        #region 子系统状态管理
        /// <summary>重置所有子系统的计数为 0（保留种子）。</summary>
        public void ResetAllCounts()
        {
            System.Array.Clear(_rngCache, 0, _rngCache.Length);
        }

        /// <summary>获取指定子系统当前的消耗计数。未使用过的返回 0。</summary>
        public int GetCount(RngSystem system)
        {
            return _rngCache[(int)system]?.Count ?? 0;
        }

        /// <summary>获取所有子系统的计数快照（用于存档）。以枚举 int 值为 key。</summary>
        public int[] GetAllCounts()
        {
            var snapshot = new int[(int)RngSystem._Count];
            for (int i = 0; i < snapshot.Length; i++)
                snapshot[i] = _rngCache[i]?.Count ?? 0;
            return snapshot;
        }

        /// <summary>
        /// 从存档恢复所有子系统的计数（以枚举 int 值为 index 的数组）。
        /// 调用前需先 SetSeed() 设置对应的种子。
        /// </summary>
        public void SetAllCounts(int[] counts)
        {
            if (counts == null) return;

            int length = Mathf.Min(counts.Length, (int)RngSystem._Count);
            for (int i = 0; i < length; i++)
            {
                int count = counts[i];
                if (count <= 0) continue;

                RngSystem system = (RngSystem)i;
                string key = system.ToString();

                int hash = GetDeterministicHashCode(MasterSeed + key);
                var rng = new System.Random(hash);

                // 快进到存档位置
                for (int j = 0; j < count; j++)
                    rng.NextDouble();

                _rngCache[i] = new CachedRng { Random = rng, Count = count };
            }
        }
        #endregion

        #region 辅助方法
        /// <summary>
        /// 获取或惰性创建指定子系统的缓存 RNG。
        /// 首次调用时从 MasterSeed + enum 名称计算哈希并创建 System.Random。
        /// </summary>
        private CachedRng GetOrCreateRng(RngSystem system)
        {
            int index = (int)system;
            var cached = _rngCache[index];
            if (cached == null)
            {
                int hash = GetDeterministicHashCode(MasterSeed + system.ToString());
                cached = new CachedRng
                {
                    Random = new System.Random(hash),
                    Count = 0
                };
                _rngCache[index] = cached;
            }
            return cached;
        }
        #endregion
    }
}