using System.Linq;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.BattleField
{
    public class BattleFieldTestInitiator : MonoBehaviour
    {
        [SerializeField] private BattleFieldView _battleFieldView;

        private System.Random _rng;

        private void Awake()
        {
            _rng = new System.Random();
        }

        private void Update()
        {
            if (_battleFieldView == null) return;

            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                var nodes = GetRandomNodes(3);
                Debug.Log($"[Test] Add Ephemeral overlay on nodes: {string.Join(", ", nodes.Select(n => n.NodeId))}");
                _battleFieldView.AddScanOverlay(OverlayType.Ephemeral, nodes);
            }

            if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                var nodes = GetRandomNodes(2);
                Debug.Log($"[Test] Add Persistent overlay on nodes: {string.Join(", ", nodes.Select(n => n.NodeId))}");
                _battleFieldView.AddScanOverlay(OverlayType.Persistent, nodes);
            }

            if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                var nodes = GetRandomNodes(1);
                Debug.Log($"[Test] Add Destroyed overlay on nodes: {string.Join(", ", nodes.Select(n => n.NodeId))}");
                _battleFieldView.AddScanOverlay(OverlayType.Destroyed, nodes);
            }

            if (Input.GetKeyDown(KeyCode.T))
            {
                Debug.Log("[Test] TurnPhaseEvent(End) — clearing Ephemeral");
                EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.End });
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                Debug.Log("[Test] Reset all");
                _battleFieldView.Model.ResetAll();
                foreach (var view in _battleFieldView.NodeViews)
                    view.RefreshVisuals();
            }
        }

        private Node.NodeModel[] GetRandomNodes(int count)
        {
            var ids = Enumerable.Range(0, 25).OrderBy(_ => _rng.Next()).Take(count);
            return ids.Select(id => _battleFieldView.Model.GetNode(id)).ToArray();
        }
    }
}
