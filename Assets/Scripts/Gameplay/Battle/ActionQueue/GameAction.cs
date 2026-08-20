using System.Linq;
using Gameplay.BattleField;
using UnityEngine;

namespace Gameplay.Battle.ActionQueue
{
    public abstract class GameAction
    {
        public abstract bool Validate();
        public abstract void Execute();
    }

    public class ScanAction : GameAction
    {
        private readonly BattleFieldModel _model;
        private readonly int[] _nodeIds;
        private readonly OverlayType _type;

        public ScanAction(BattleFieldModel model, int[] nodeIds, OverlayType type)
        {
            _model = model;
            _nodeIds = nodeIds;
            _type = type;
        }

        public override bool Validate()
        {
            if (_model == null || _nodeIds == null || _nodeIds.Length == 0) return false;
            return _nodeIds.All(id => !_model.GetNode(id).IsDestroyed);
        }

        public override void Execute()
        {
            var nodes = _nodeIds.Select(id => _model.GetNode(id)).ToArray();
            int coreCount = _model.CountCoresInNodes(nodes);
            _model.AddScanArea(nodes, _type, coreCount);
            Debug.Log($"[ScanAction] 扫描 {_nodeIds.Length} 节点, 类型 {_type}, 发现核心 {coreCount}");
        }
    }

    public class DamageAction : GameAction
    {
        private readonly BattleFieldModel _model;
        private readonly int _nodeId;

        public DamageAction(BattleFieldModel model, int nodeId)
        {
            _model = model;
            _nodeId = nodeId;
        }

        public override bool Validate()
        {
            return _model != null && !_model.GetNode(_nodeId).IsDestroyed;
        }

        public override void Execute()
        {
            _model.DestroyNode(_nodeId);
            Debug.Log($"[DamageAction] 节点 {_nodeId} 已摧毁");
        }
    }

    public class MoveAction : GameAction
    {
        private readonly BattleFieldModel _model;
        private readonly int _fromNodeId;
        private readonly int _toNodeId;
        private readonly int _coreId;

        public MoveAction(BattleFieldModel model, int fromNodeId, int toNodeId, int coreId)
        {
            _model = model;
            _fromNodeId = fromNodeId;
            _toNodeId = toNodeId;
            _coreId = coreId;
        }

        public override bool Validate()
        {
            if (_model == null || _fromNodeId == _toNodeId) return false;
            var from = _model.GetNode(_fromNodeId);
            var to = _model.GetNode(_toNodeId);
            return !from.IsDestroyed && !to.IsDestroyed && from.FindCore(_coreId);
        }

        public override void Execute()
        {
            _model.MoveCore(_fromNodeId, _toNodeId, _coreId);
            Debug.Log($"[MoveAction] Core#{_coreId}: 节点 {_fromNodeId} → {_toNodeId}");
        }
    }

    public class DrawCardAction : GameAction
    {
        public override bool Validate()
        {
            return Managers.CardManager.Instance != null && Managers.CardManager.Instance.DeckCount > 0;
        }

        public override void Execute()
        {
            Managers.CardManager.Instance?.DrawCard();
        }
    }
}
