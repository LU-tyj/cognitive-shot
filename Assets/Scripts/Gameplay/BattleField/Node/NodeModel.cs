using System.Collections.Generic;
using Gameplay.Target;

namespace Gameplay.Data.Node
{
    public class NodeModel : ITarget
    {
        private readonly List<CoreInfo> _cores = new();

        public int NodeId { get; }
        public int Row { get; }
        public int Col { get; }
        public InfoState InfoState { get; private set; } = InfoState.UnDetected;
        public bool IsDestroyed { get; private set; }
        
        /// <summary>节点核心数量变化（增/删/清空）。参数：nodeId、当前核心总数。BattleFieldModel 订阅以重算扫描区域计数。</summary>
        public event System.Action<int, int> NodeCoreChange;

        public NodeModel(int nodeId, int gridCols)
        {
            NodeId = nodeId;
            Row = nodeId / gridCols;
            Col = nodeId % gridCols;
        }

        #region Core 相关方法
        public IReadOnlyList<CoreInfo> Cores => _cores;

        public bool HasRealCore
        {
            get
            {
                foreach (var c in _cores)
                    if (c.IsReal) return true;
                return false;
            }
        }

        public int TotalCoreCount => _cores.Count;

        public bool HasAnyCore => _cores.Count > 0;
        
        public bool HasSelfCore(int playerId)
        {
            foreach (var c in _cores)
                if (c.OwnerPlayerId == playerId) return true;
            return false;
        }
        
        public void AddCore(CoreInfo core)
        {
            _cores.Add(core);
            NodeCoreChange?.Invoke(NodeId, _cores.Count);
        }

        public bool RemoveCore(int coreId)
        {
            for (int i = 0; i < _cores.Count; i++)
            {
                if (_cores[i].CoreId == coreId)
                {
                    _cores.RemoveAt(i);
                    NodeCoreChange?.Invoke(NodeId, _cores.Count);
                    return true;
                }
            }
            return false;
        }

        private void ClearAllCores()
        {
            if (_cores.Count == 0) return;
            _cores.Clear();
            NodeCoreChange?.Invoke(NodeId, 0);
        }

        public bool FindCore(int coreId)
        {
            foreach (var c in _cores)
                if (c.CoreId == coreId) return true;
            return false;
        }
        #endregion

        #region ITarget 接口实现
        int ITarget.EntityId => NodeId;
        #endregion
        
        #region Node 状态改变方法
        public void SetDetected(bool isDetected)
        {
            InfoState = isDetected ? InfoState.Detected : InfoState.UnDetected;
        }

        /// <summary>摧毁节点：清空全部核心并标记摧毁。被摧毁节点永久退出战斗。</summary>
        public void Destroy()
        {
            ClearAllCores();
            IsDestroyed = true;
            InfoState = InfoState.Detected;
        }
        #endregion
    }
}
