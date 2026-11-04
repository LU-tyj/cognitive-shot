using System;
using System.Collections.Generic;
using Gameplay.Data;
using Gameplay.Data.Node;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Enemy.EnemyAI
{
    /// <summary>
    /// 双方信念矩阵管理器（纯 C#，BattleManager 持有、InitBattle 重建）。
    /// 事件进、矩阵出：订阅扫描区域计数、攻击命中、节点摧毁等公开信息做贝叶斯后验，不读取对方核心位置。
    /// </summary>
    public sealed class ProbabilityManager
    {
        public event Action MatrixUpdated;

        private readonly BattleFieldModel _battlefield;
        private readonly ProbabilityMatrix[] _matrices = new ProbabilityMatrix[2];
        private readonly EventBinding<AttackResolvedEvent> _onAttackResolved;
        private readonly EventBinding<NodeDestroyedEvent> _onNodeDestroyed;

        public ProbabilityManager(BattleFieldModel battlefield, int coreCountPerSide)
        {
            _battlefield = battlefield;
            int nodeCount = battlefield.NodeModels.Length;
            _matrices[0] = new ProbabilityMatrix(0, nodeCount, coreCountPerSide);
            _matrices[1] = new ProbabilityMatrix(1, nodeCount, coreCountPerSide);

            battlefield.ScanAreaAdded += OnScanAreaAdded;
            battlefield.ScanAreaCountsChanged += OnScanAreaCountsChanged;
            _onAttackResolved = new EventBinding<AttackResolvedEvent>(OnAttackResolved);
            _onNodeDestroyed = new EventBinding<NodeDestroyedEvent>(OnNodeDestroyed);
            EventBus<AttackResolvedEvent>.Subscribe(_onAttackResolved);
            EventBus<NodeDestroyedEvent>.Subscribe(_onNodeDestroyed);
        }

        public ProbabilityMatrix GetMatrix(int observerPlayerId) => _matrices[observerPlayerId];

        public void Dispose()
        {
            _battlefield.ScanAreaAdded -= OnScanAreaAdded;
            _battlefield.ScanAreaCountsChanged -= OnScanAreaCountsChanged;
            EventBus<AttackResolvedEvent>.Unsubscribe(_onAttackResolved);
            EventBus<NodeDestroyedEvent>.Unsubscribe(_onNodeDestroyed);
        }

        #region 事件更新

        private void OnScanAreaAdded(int scanGroupId, OverlayType type, int coreCount, NodeModel[] nodes)
        {
            var coveredIds = new int[nodes.Length];
            for (int i = 0; i < nodes.Length; i++)
                coveredIds[i] = nodes[i].NodeId;
            foreach (var matrix in _matrices)
                ApplyScanConstraint(matrix, coveredIds, coreCount);
            MatrixUpdated?.Invoke();
        }

        private void OnScanAreaCountsChanged(int[] groupIds)
        {
            foreach (var groupId in groupIds)
            {
                var area = _battlefield.GetScanArea(groupId);
                if (area == null) continue;
                foreach (var matrix in _matrices)
                    ApplyScanConstraint(matrix, area.CoveredNodeIds, area.CoreCount);
            }
            MatrixUpdated?.Invoke();
        }

        private void OnAttackResolved(AttackResolvedEvent e)
        {
            if (!e.HitCore) return;
            foreach (var matrix in _matrices)
            {
                // 命中且该节点无观察方己方核心 → 对方核心确认被摧毁。
                // 跨边叠放时无法区分命中归属，按保守口径（无己方核心才确认）不提前扣减。
                if (matrix.RemainingCores > 0 && !_battlefield.GetNode(e.TargetNodeId).HasSelfCore(matrix.ObserverPlayerId))
                    matrix.RemainingCores--;
            }
        }

        private void OnNodeDestroyed(NodeDestroyedEvent e)
        {
            foreach (var matrix in _matrices)
            {
                matrix.SetProbability(e.NodeId, 0f);
                Renormalize(matrix);
            }
            MatrixUpdated?.Invoke();
        }

        #endregion

        #region 贝叶斯后验

        /// <summary>扫描约束：区域内对方核心期望 = 扫描总数 - 己方在该区域的已知核心数（自排除，叠放不排除节点）。</summary>
        private void ApplyScanConstraint(ProbabilityMatrix matrix, IEnumerable<int> coveredIds, int totalCount)
        {
            var inArea = new List<int>();
            var inAreaSet = new HashSet<int>();
            float massIn = 0f;
            int ownCoresInArea = 0;

            foreach (var nodeId in coveredIds)
            {
                var node = _battlefield.GetNode(nodeId);
                if (node.IsDestroyed) continue;
                inArea.Add(nodeId);
                inAreaSet.Add(nodeId);
                massIn += matrix.GetProbability(nodeId);
                if (node.HasSelfCore(matrix.ObserverPlayerId)) ownCoresInArea++;
            }

            int opponentInArea = Mathf.Clamp(totalCount - ownCoresInArea, 0, matrix.RemainingCores);
            ScaleToTarget(matrix, inArea, massIn, opponentInArea);

            var outside = new List<int>();
            float massOut = 0f;
            foreach (var node in _battlefield.NodeModels)
            {
                if (node.IsDestroyed || inAreaSet.Contains(node.NodeId)) continue;
                outside.Add(node.NodeId);
                massOut += matrix.GetProbability(node.NodeId);
            }
            ScaleToTarget(matrix, outside, massOut, matrix.RemainingCores - opponentInArea);
        }

        /// <summary>把指定节点集的概率和缩放至目标值：有现存质量按比例缩放，否则均匀摊派。</summary>
        private static void ScaleToTarget(ProbabilityMatrix matrix, List<int> nodeIds, float currentMass, float targetMass)
        {
            if (nodeIds.Count == 0) return;
            if (currentMass > 1e-6f)
            {
                float scale = targetMass / currentMass;
                foreach (var nodeId in nodeIds)
                    matrix.SetProbability(nodeId, matrix.GetProbability(nodeId) * scale);
            }
            else
            {
                float perNode = targetMass / nodeIds.Count;
                foreach (var nodeId in nodeIds)
                    matrix.SetProbability(nodeId, perNode);
            }
        }

        /// <summary>节点摧毁后归一化：存活节点概率和 = 剩余核心数。</summary>
        private void Renormalize(ProbabilityMatrix matrix)
        {
            if (matrix.RemainingCores <= 0)
            {
                foreach (var node in _battlefield.NodeModels)
                    matrix.SetProbability(node.NodeId, 0f);
                return;
            }

            var live = new List<int>();
            float mass = 0f;
            foreach (var node in _battlefield.NodeModels)
            {
                if (node.IsDestroyed) continue;
                live.Add(node.NodeId);
                mass += matrix.GetProbability(node.NodeId);
            }
            ScaleToTarget(matrix, live, mass, matrix.RemainingCores);
        }

        #endregion
    }
}
