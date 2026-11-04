using Gameplay.Data.Node;
using UnityEngine;

namespace Gameplay.Data
{
    public class BattleFieldController : MonoBehaviour
    {
        [SerializeField] private BattleFieldConfig _config;
        [SerializeField] private BattleFieldView _view;
        [SerializeField] private int _localPlayerId;

        public BattleFieldModel Model { get; private set; }
        public int LocalPlayerId => _localPlayerId;

        /// <summary>初始化时机由 BattleManager.Start 驱动（组合根顺序），Awake 不再自初始化。</summary>
        public void Initialize()
        {
            var config = BuildRuntimeConfig();

            Model = new BattleFieldModel(config);

            Model.ScanAreaAdded += OnScanAreaAdded;
            Model.ScanAreasCleared += OnScanAreasCleared;
            Model.NodesChanged += OnNodesChanged;
            Model.ScanAreaCountsChanged += OnScanAreaCountsChanged;

            _view.Initialize(Model, _localPlayerId, config);
        }

        /// <summary>运行时克隆配置并覆盖网格尺寸（原型设置界面驱动），资产文件保持只读。</summary>
        private BattleFieldConfig BuildRuntimeConfig()
        {
            var config = Instantiate(_config);
            config.GridRows = Prototype.PrototypeMatchSettings.GridSize;
            config.GridCols = Prototype.PrototypeMatchSettings.GridSize;
            return config;
        }

        private void OnDestroy()
        {
            if (Model == null) return;
            Model.ScanAreaAdded -= OnScanAreaAdded;
            Model.ScanAreasCleared -= OnScanAreasCleared;
            Model.NodesChanged -= OnNodesChanged;
            Model.ScanAreaCountsChanged -= OnScanAreaCountsChanged;
        }

        #region Model 事件 → View 调用

        private void OnScanAreaAdded(int scanGroupId, OverlayType type, int coreCount, NodeModel[] nodes)
        {
            _view.AddScanOverlayVisual(scanGroupId, type, coreCount, nodes);
        }

        private void OnScanAreasCleared(OverlayType type, int[] clearedGroupIds, int[] affectedNodeIds)
        {
            _view.ClearOverlayVisuals(type, clearedGroupIds, affectedNodeIds);
        }

        private void OnNodesChanged(int[] nodeIds)
        {
            foreach (var nid in nodeIds)
                _view.NodeViews[nid].RefreshVisuals();
        }

        private void OnScanAreaCountsChanged(int[] groupIds)
        {
            _view.RefreshBadgeCounts(groupIds);
        }

        #endregion
    }
}
