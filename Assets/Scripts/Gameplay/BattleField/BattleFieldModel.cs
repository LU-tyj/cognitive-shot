using System;
using System.Collections.Generic;
using System.Linq;
using Gameplay.Data.Node;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Data
{
    public class BattleFieldModel
    {
        public NodeModel[] NodeModels { get; }
        private readonly Dictionary<int, ScanAreaData> _scanAreas = new();
        private readonly Dictionary<int, List<int>> _nodeToScanGroups = new();
        private int _nextScanGroupId = 1;
        private int _nextCoreId = 1;
        public int AllocateCoreId() => _nextCoreId++;

        #region 变更事件（Controller 订阅，驱动 View 同步）
        /// <summary>扫描区域添加。AddScanArea() 成功后广播。</summary>
        public event Action<int, OverlayType, int, NodeModel[]> ScanAreaAdded;
        // scanGroupId, type, coreCount, nodes

        /// <summary>扫描区域清除。ClearEphemeralAreas() / ClearAreas() 广播。</summary>
        public event Action<OverlayType, int[], int[]> ScanAreasCleared;
        // type, clearedGroupIds, affectedNodeIds

        /// <summary>节点状态变化（核心放置/移动/移除/摧毁/重置）。</summary>
        public event Action<int[]> NodesChanged;

        /// <summary>扫描区域核心计数变化。OnNodeCoresChanged 重算后仅广播计数实际变化的组。</summary>
        public event Action<int[]> ScanAreaCountsChanged;
        #endregion

        #region Public API
        private readonly int _gridRows;
        private readonly int _gridCols;

        public BattleFieldModel(BattleFieldConfig config)
        {
            _gridRows = config.GridRows;
            _gridCols = config.GridCols;
            int count = _gridRows * _gridCols;
            NodeModels = new NodeModel[count];
            for (int i = 0; i < count; i++)
                NodeModels[i] = new NodeModel(i, _gridCols);
            SubscribeAllNodes();
        }

        public void ResetAll()
        {
            ClearAreas(OverlayType.Ephemeral);
            ClearAreas(OverlayType.Persistent);
            _nextScanGroupId = 1;

            foreach (var node in NodeModels)
                foreach (var core in node.Cores.ToArray())
                    EventBus<CoreRemovedEvent>.Publish(new CoreRemovedEvent { CoreId = core.CoreId, NodeId = node.NodeId });
            int count = _gridRows * _gridCols;
            UnsubscribeAllNodes();
            for (int i = 0; i < count; i++)
                NodeModels[i] = new NodeModel(i, _gridCols);
            SubscribeAllNodes();

            var allIds = new int[count];
            for (int i = 0; i < count; i++) allIds[i] = i;
            NodesChanged?.Invoke(allIds);
        }
        
        public static int RowColToId(int row, int col) => BoardGeometry.RowColToId(row, col);
        public static (int row, int col) IdToRowCol(int nodeId) => BoardGeometry.IdToRowCol(nodeId);
        #endregion
        
        #region Node 获取方法
        public NodeModel GetNode(int nodeId) => NodeModels[nodeId];
        
        public NodeModel[] GetNodes(List<int> nodeIds)
        {
            var result = new List<NodeModel>();
            foreach (var nodeId in nodeIds)
                result.Add(NodeModels[nodeId]);
            return result.ToArray();
        }
        
        // Geometry methods (GetNeighborhood, GetCross, etc.) moved to BoardGeometry
        #endregion

        #region Core 相关方法（包括重心）
        public int CountCoresInNodes(IEnumerable<NodeModel> nodes)
        {
            int count = 0;
            foreach (var n in nodes)
                count += n.TotalCoreCount;
            return count;
        }

        public (float row, float col) GetCentroid(IEnumerable<NodeModel> nodes)
        {
            float sumR = 0, sumC = 0;
            int count = 0;
            foreach (var n in nodes)
            {
                sumR += n.Row;
                sumC += n.Col;
                count++;
            }
            if (count == 0) return (2f, 2f);
            return (sumR / count, sumC / count);
        }
        #endregion

        #region Overlay 覆盖 Node 获取
        public NodeModel[] GetNodesByScanGroup(int scanGroupId)
        {
            if (!_scanAreas.TryGetValue(scanGroupId, out var area))
                return Array.Empty<NodeModel>();
            return area.CoveredNodeIds.Select(id => NodeModels[id]).ToArray();
        }

        public ScanAreaData GetScanArea(int scanGroupId)
        {
            _scanAreas.TryGetValue(scanGroupId, out var area);
            return area;
        }

        public (OverlayType type, int coreCount)? GetEffectiveOverlay(int nodeId)
        {
            if (!_nodeToScanGroups.TryGetValue(nodeId, out var groups) || groups.Count == 0)
                return null;

            ScanAreaData best = null;
            foreach (var gid in groups)
            {
                var area = _scanAreas[gid];
                if (best == null || Priority(area.Type) > Priority(best.Type))
                    best = area;
            }
            return (best.Type, best.CoreCount);
        }

        private static int Priority(OverlayType t) => t switch
        {
            OverlayType.Persistent => 2,
            OverlayType.Ephemeral => 1,
            _ => 0
        };
        #endregion

        #region Overlay 处理方法
        public (int scanGroupId, int[] affectedNodeIds) AddScanArea(
            IEnumerable<NodeModel> nodes, OverlayType type, int coreCount, bool presenceOnly = false)
        {
            int groupId = _nextScanGroupId++;
            var nodeIds = new HashSet<int>();
            foreach (var n in nodes) nodeIds.Add(n.NodeId);

            var area = new ScanAreaData
            {
                ScanGroupId = groupId,
                Type = type,
                CoreCount = presenceOnly ? (coreCount > 0 ? 1 : 0) : coreCount,
                PresenceOnly = presenceOnly,
                CoveredNodeIds = nodeIds
            };
            _scanAreas[groupId] = area;

            foreach (var nid in nodeIds)
            {
                if (!_nodeToScanGroups.ContainsKey(nid))
                    _nodeToScanGroups[nid] = new List<int>();
                _nodeToScanGroups[nid].Add(groupId);

                NodeModels[nid].SetDetected(true);
            }

            var affectedNodeIds = nodeIds.ToArray();
            ScanAreaAdded?.Invoke(groupId, type, area.CoreCount, affectedNodeIds.Select(id => NodeModels[id]).ToArray());
            return (groupId, affectedNodeIds);
        }

        public int[] ClearEphemeralAreas()
        {
            var affectedNodes = new HashSet<int>();
            var toRemove = new List<int>();

            foreach (var (gid, area) in _scanAreas)
            {
                if (area.Type != OverlayType.Ephemeral) continue;
                toRemove.Add(gid);
                foreach (var nid in area.CoveredNodeIds)
                {
                    _nodeToScanGroups[nid].Remove(gid);
                    affectedNodes.Add(nid);
                }
            }

            foreach (var gid in toRemove)
                _scanAreas.Remove(gid);

            ScanAreasCleared?.Invoke(OverlayType.Ephemeral, toRemove.ToArray(), affectedNodes.ToArray());
            return affectedNodes.ToArray();
        }

        public int[] ClearAreas(OverlayType type)
        {
            var affectedNodes = new HashSet<int>();
            var toRemove = new List<int>();

            foreach (var (gid, area) in _scanAreas)
            {
                if (area.Type != type) continue;
                toRemove.Add(gid);
                foreach (var nid in area.CoveredNodeIds)
                {
                    _nodeToScanGroups[nid].Remove(gid);
                    affectedNodes.Add(nid);
                }
            }

            foreach (var gid in toRemove)
                _scanAreas.Remove(gid);

            ScanAreasCleared?.Invoke(type, toRemove.ToArray(), affectedNodes.ToArray());
            return affectedNodes.ToArray();
        }
        #endregion

        #region Node 核心变更订阅与扫描计数重算
        private void SubscribeAllNodes()
        {
            foreach (var n in NodeModels)
                n.NodeCoreChange += OnNodeCoresChanged;
        }

        private void UnsubscribeAllNodes()
        {
            foreach (var n in NodeModels)
                n.NodeCoreChange -= OnNodeCoresChanged;
        }

        private void OnNodeCoresChanged(int nodeId, int coreCount)
        {
            if (!_nodeToScanGroups.TryGetValue(nodeId, out var groups)) return;

            var changed = new List<int>();
            foreach (var gid in groups)
            {
                var area = _scanAreas[gid];
                int newCount = CountCoresInNodes(GetNodesByScanGroup(gid));
                if (area.PresenceOnly) newCount = newCount > 0 ? 1 : 0;
                if (newCount == area.CoreCount) continue;
                area.CoreCount = newCount;
                changed.Add(gid);
            }

            if (changed.Count > 0)
                ScanAreaCountsChanged?.Invoke(changed.ToArray());
        }
        #endregion

        #region Core 处理方法
        public void PlaceCore(int nodeId, CoreInfo core)
        {
            _nextCoreId = Math.Max(_nextCoreId, core.CoreId + 1);
            NodeModels[nodeId].AddCore(core);
            NodesChanged?.Invoke(new[] { nodeId });
        }

        public (NodeModel from, NodeModel to) MoveCore(int fromNodeId, int toNodeId, int coreId)
        {
            if (fromNodeId < 0 || fromNodeId >= NodeModels.Length ||
                toNodeId < 0 || toNodeId >= NodeModels.Length) return (null, null);
            var from = NodeModels[fromNodeId];
            var to = NodeModels[toNodeId];
            if (fromNodeId == toNodeId || from.IsDestroyed || to.IsDestroyed || !from.FindCore(coreId))
                return (from, to);
            var core = from.Cores.First(c => c.CoreId == coreId);
            from.RemoveCore(coreId);
            to.AddCore(core);
            NodesChanged?.Invoke(new[] { fromNodeId, toNodeId });
            return (from, to);
        }

        public NodeModel RemoveCore(int nodeId, int coreId)
        {
            if (!NodeModels[nodeId].RemoveCore(coreId)) return NodeModels[nodeId];
            EventBus<CoreRemovedEvent>.Publish(new CoreRemovedEvent { CoreId = coreId, NodeId = nodeId });
            NodesChanged?.Invoke(new[] { nodeId });
            return NodeModels[nodeId];
        }

        public void DestroyNode(int nodeId, int? attackerPlayerId = null)
        {
            var node = NodeModels[nodeId];
            if (node.IsDestroyed) return;
            var cores = Array.AsReadOnly(node.Cores.ToArray());
            bool hitCore = node.HasAnyCore;
            bool wasDetected = node.InfoState == InfoState.Detected;

            EventBus<AttackResolvedEvent>.Publish(new AttackResolvedEvent
            {
                TargetNodeId = nodeId,
                HitCore = hitCore,
                WasDetected = wasDetected,
            });

            node.Destroy();
            NodesChanged?.Invoke(new[] { nodeId });
            EventBus<NodeDestroyedEvent>.Publish(new NodeDestroyedEvent
            {
                NodeId = nodeId,
                HitCore = hitCore,
                DestroyedCores = cores,
                AttackerPlayerId = attackerPlayerId,
            });
        }
        #endregion
    }
}
