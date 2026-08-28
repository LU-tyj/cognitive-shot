using Gameplay.BattleField.Node;
using UnityEngine;

namespace Gameplay.BattleField
{
    public class BattleFieldController : MonoBehaviour
    {
        [SerializeField] private BattleFieldConfig _config;
        [SerializeField] private BattleFieldView _view;
        [SerializeField] private int _localPlayerId;

        public BattleFieldModel Model { get; private set; }
        public int LocalPlayerId => _localPlayerId;

        private void Awake()
        {
            Model = new BattleFieldModel(_config);

            Model.ScanAreaAdded += OnScanAreaAdded;
            Model.ScanAreasCleared += OnScanAreasCleared;
            Model.NodesChanged += OnNodesChanged;

            _view.Initialize(Model, _localPlayerId);
        }

        private void OnDestroy()
        {
            if (Model == null) return;
            Model.ScanAreaAdded -= OnScanAreaAdded;
            Model.ScanAreasCleared -= OnScanAreasCleared;
            Model.NodesChanged -= OnNodesChanged;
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

        #endregion
    }
}
