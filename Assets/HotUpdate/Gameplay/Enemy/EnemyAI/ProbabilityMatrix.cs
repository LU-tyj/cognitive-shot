namespace Gameplay.Enemy.EnemyAI
{
    /// <summary>
    /// 观察方视角的信念矩阵：每个节点持有对方核心的概率（逐节点边际近似，全盲均匀先验）。
    /// 对外只读；写入仅经 ProbabilityManager。
    /// </summary>
    public sealed class ProbabilityMatrix
    {
        public int ObserverPlayerId { get; }

        /// <summary>对方剩余核心数（公开口径：初始核心数 - 已确认摧毁数）。</summary>
        public int RemainingCores { get; internal set; }

        public float Sum { get; internal set; }

        private readonly float[] _probabilities;

        public ProbabilityMatrix(int observerPlayerId, int nodeCount, int remainingCores)
        {
            ObserverPlayerId = observerPlayerId;
            RemainingCores = remainingCores;
            _probabilities = new float[nodeCount];
            float uniform = remainingCores / (float)nodeCount;
            for (int i = 0; i < nodeCount; i++)
                _probabilities[i] = uniform;
            Sum = remainingCores;
        }

        public float GetProbability(int nodeId) => _probabilities[nodeId];

        internal void SetProbability(int nodeId, float value)
        {
            Sum += value - _probabilities[nodeId];
            _probabilities[nodeId] = value;
        }
    }
}
