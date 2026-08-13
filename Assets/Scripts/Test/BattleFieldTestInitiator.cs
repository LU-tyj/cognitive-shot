using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Gameplay.Turn;
using Utils.EventBus;

namespace Gameplay.BattleField
{
    public class BattleFieldTestInitiator : MonoBehaviour
    {
        [SerializeField] private BattleFieldView _battleFieldView;

        private System.Random _rng;

        // ── Overlay panel state ──
        private OverlayType _selectedOverlayType = OverlayType.Ephemeral;
        private string[] _overlayTypeNames;
        private int _selectedOverlayIndex;
        private Rect _overlayPanelRect = new Rect(10, 10, 280, 280);
        private string _lastAction = "";

        // ── Core panel state ──
        private Rect _corePanelRect = new Rect(300, 10, 320, 460);
        private int _coreOwnerPlayerId = 0;
        private bool _coreIsReal = true;
        private int _nextCoreId = 1;
        private enum GridMode { PlaceCore, SelectForScan }
        private GridMode _gridMode = GridMode.SelectForScan;

        // ── Selection state ──
        private HashSet<int> _selectedNodeIds = new();

        private void Awake()
        {
            _rng = new System.Random();
            _overlayTypeNames = new[] { "Ephemeral (黄/临时)", "Persistent (绿/持续)", "Destroyed (红/摧毁)" };
        }

        private void OnGUI()
        {
            if (_battleFieldView == null)
            {
                GUILayout.Label("BattleFieldView 未绑定");
                return;
            }

            _overlayPanelRect = GUILayout.Window(0, _overlayPanelRect, DrawOverlayPanel, "叠层 / 回合控制");
            _corePanelRect = GUILayout.Window(1, _corePanelRect, DrawCorePanel, "棋盘");
        }

        #region Panel 1: Overlay + Turn
        private void DrawOverlayPanel(int windowId)
        {
            GUILayout.BeginVertical();

            // ── Overlay Type ──
            GUILayout.Label("── 叠层类型 ──");
            _selectedOverlayIndex = GUILayout.SelectionGrid(
                _selectedOverlayIndex, _overlayTypeNames, 1);
            _selectedOverlayType = _selectedOverlayIndex switch
            {
                0 => OverlayType.Ephemeral,
                1 => OverlayType.Persistent,
                2 => OverlayType.Destroyed,
                _ => OverlayType.Ephemeral
            };

            GUILayout.Space(6);

            // ── Manual Scan ──
            GUILayout.Label("── 手动 Scan ──");
            GUILayout.Label($"已选节点: {_selectedNodeIds.Count}");
            GUILayout.BeginHorizontal();
            var oldBg = GUI.backgroundColor;
            GUI.backgroundColor = Color.green;
            if (GUILayout.Button($"Scan! ({_selectedOverlayType})", GUILayout.Height(28)))
                ScanSelectedNodes();
            GUI.backgroundColor = oldBg;
            if (GUILayout.Button("清除选择", GUILayout.Height(28)))
                ClearSelection();
            GUILayout.EndHorizontal();

            GUILayout.Space(6);

            // ── Quick shapes ──
            GUILayout.Label("── 快速形状 ──");
            if (GUILayout.Button("选中: 整行 #2"))
                SelectRow(2);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("选中: 整列 #2"))
                SelectColumn(2);
            if (GUILayout.Button("选中: 十字 (2,2)"))
                SelectCross(2, 2);
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // ── Turn / Reset ──
            GUILayout.Label("── 回合控制 ──");
            GUI.backgroundColor = Color.cyan;
            if (GUILayout.Button("回合结束 (清除Ephemeral)", GUILayout.Height(28)))
                EndTurn();
            GUI.backgroundColor = Color.red;
            if (GUILayout.Button("清零初始化", GUILayout.Height(28)))
                ResetAll();
            GUI.backgroundColor = oldBg;

            GUILayout.Space(10);

            // ── Status ──
            GUILayout.Label("── 状态 ──");
            var model = _battleFieldView.Model;
            int detectedCount = model.NodeModels.Count(n => n.InfoState == InfoState.Detected);
            int destroyedCount = model.NodeModels.Count(n => n.IsDestroyed);
            int totalCores = model.NodeModels.Sum(n => n.TotalCoreCount);
            GUILayout.Label($"Detected: {detectedCount} / 25");
            GUILayout.Label($"Destroyed: {destroyedCount} / 25");
            GUILayout.Label($"Total Cores: {totalCores}");

            if (!string.IsNullOrEmpty(_lastAction))
                GUILayout.Label($"最近: {_lastAction}");

            GUILayout.EndVertical();
            GUI.DragWindow();
        }
        #endregion

        #region Panel 2: Grid
        private void DrawCorePanel(int windowId)
        {
            GUILayout.BeginVertical();

            // ── Mode toggle ──
            GUILayout.BeginHorizontal();
            var oldBg = GUI.backgroundColor;

            GUI.backgroundColor = _gridMode == GridMode.SelectForScan ? Color.cyan : Color.gray;
            if (GUILayout.Button("Scan 选择模式", GUILayout.Height(24)))
                _gridMode = GridMode.SelectForScan;

            GUI.backgroundColor = _gridMode == GridMode.PlaceCore ? Color.yellow : Color.gray;
            if (GUILayout.Button("Core 放置模式", GUILayout.Height(24)))
                _gridMode = GridMode.PlaceCore;

            GUI.backgroundColor = oldBg;
            GUILayout.EndHorizontal();

            GUILayout.Space(4);

            // ── Mode-specific config ──
            if (_gridMode == GridMode.PlaceCore)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("OwnerPlayer:", GUILayout.Width(80));
                if (GUILayout.Button("-", GUILayout.Width(20))) _coreOwnerPlayerId = Mathf.Max(0, _coreOwnerPlayerId - 1);
                GUILayout.Label(_coreOwnerPlayerId.ToString(), GUILayout.Width(20));
                if (GUILayout.Button("+", GUILayout.Width(20))) _coreOwnerPlayerId++;
                GUILayout.FlexibleSpace();
                _coreIsReal = GUILayout.Toggle(_coreIsReal, "Real");
                GUILayout.EndHorizontal();
                GUILayout.Label($"下次 CoreId: {_nextCoreId}  |  左键=添加  |  右键=移除");
            }
            else
            {
                GUILayout.Label($"已选中 {_selectedNodeIds.Count} 个节点  |  点击节点切换选中");
            }

            GUILayout.Space(4);

            // ── 5x5 Grid ──
            var model = _battleFieldView.Model;
            float cellSize = 50f;
            float gap = 3f;

            for (int row = 0; row < 5; row++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(10);
                for (int col = 0; col < 5; col++)
                {
                    int nodeId = row * 5 + col;
                    var node = model.GetNode(nodeId);
                    bool isSelected = _selectedNodeIds.Contains(nodeId);

                    Color bgColor = GetNodeColor(model, nodeId, isSelected);

                    GUI.backgroundColor = bgColor;

                    string label = node.TotalCoreCount > 0 ? $"x{node.TotalCoreCount}" : "·";
                    string marker = isSelected ? "■ " : "";
                    if (GUILayout.Button($"{marker}{nodeId}\n{label}",
                        GUILayout.Width(cellSize), GUILayout.Height(cellSize)))
                    {
                        HandleGridClick(nodeId);
                    }

                    GUI.backgroundColor = oldBg;
                    GUILayout.Space(gap);
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(gap);
            }

            GUILayout.Space(6);

            // ── Batch operations ──
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("全部刷新视觉"))
                RefreshAllViews();
            if (GUILayout.Button("清空全部 Core"))
                ClearAllCores();
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private Color GetNodeColor(BattleFieldModel model, int nodeId, bool isSelected)
        {
            var node = model.GetNode(nodeId);

            Color bgColor;
            if (node.IsDestroyed)
                bgColor = new Color(0.6f, 0.15f, 0.15f);
            else if (node.InfoState == InfoState.Detected)
                bgColor = new Color(0.5f, 0.5f, 0.3f);
            else
                bgColor = new Color(0.3f, 0.3f, 0.3f);

            var effective = model.GetEffectiveOverlay(nodeId);
            if (effective.HasValue)
            {
                bgColor = effective.Value.type switch
                {
                    OverlayType.Ephemeral => Color.Lerp(bgColor, Color.yellow, 0.5f),
                    OverlayType.Persistent => Color.Lerp(bgColor, Color.green, 0.4f),
                    OverlayType.Destroyed => Color.Lerp(bgColor, Color.red, 0.6f),
                    _ => bgColor
                };
            }

            if (isSelected)
                bgColor = Color.Lerp(bgColor, Color.cyan, 0.5f);

            return bgColor;
        }

        private void HandleGridClick(int nodeId)
        {
            if (_gridMode == GridMode.SelectForScan)
            {
                if (!_selectedNodeIds.Add(nodeId))
                    _selectedNodeIds.Remove(nodeId);
            }
            else
            {
                var e = Event.current;
                if (e != null && e.button == 1)
                    RemoveCoreFromNode(nodeId);
                else
                    AddCoreToNode(nodeId);
            }
        }
        #endregion

        #region Selection / Scan
        private void ScanSelectedNodes()
        {
            if (_selectedNodeIds.Count == 0)
            {
                _lastAction = "未选择任何节点";
                return;
            }

            var nodes = _selectedNodeIds
                .Select(id => _battleFieldView.Model.GetNode(id))
                .ToArray();

            _battleFieldView.AddScanOverlay(_selectedOverlayType, nodes);
            _lastAction = $"{_selectedOverlayType} Scan → {_selectedNodeIds.Count} 节点 [{string.Join(",", _selectedNodeIds)}]";
            ClearSelection();
        }

        private void ClearSelection()
        {
            _selectedNodeIds.Clear();
        }

        private void SelectRow(int row)
        {
            ClearSelection();
            for (int col = 0; col < 5; col++)
                _selectedNodeIds.Add(BoardGeometry.RowColToId(row, col));
        }

        private void SelectColumn(int col)
        {
            ClearSelection();
            for (int row = 0; row < 5; row++)
                _selectedNodeIds.Add(BoardGeometry.RowColToId(row, col));
        }

        private void SelectCross(int row, int col)
        {
            ClearSelection();
            var nodes = BoardGeometry.GetCross(_battleFieldView.Model.NodeModels, row, col);
            foreach (var n in nodes)
                _selectedNodeIds.Add(n.NodeId);
        }
        #endregion

        #region Core placement
        private void AddCoreToNode(int nodeId)
        {
            var core = new CoreInfo
            {
                OwnerPlayerId = _coreOwnerPlayerId,
                CoreId = _nextCoreId++,
                IsReal = _coreIsReal
            };
            _battleFieldView.Model.PlaceCore(nodeId, core);
            _battleFieldView.NodeViews[nodeId].RefreshVisuals();
            _lastAction = $"Core#{core.CoreId} → Node#{nodeId} (P{core.OwnerPlayerId}, {(core.IsReal ? "Real" : "Fake")})";
        }

        private void RemoveCoreFromNode(int nodeId)
        {
            var node = _battleFieldView.Model.GetNode(nodeId);
            if (node.TotalCoreCount == 0) return;

            var core = node.Cores.Last();
            _battleFieldView.Model.RemoveCore(nodeId, core.CoreId);
            _battleFieldView.NodeViews[nodeId].RefreshVisuals();
            _lastAction = $"移除 Core#{core.CoreId} ← Node#{nodeId}";
        }

        private void RefreshAllViews()
        {
            foreach (var view in _battleFieldView.NodeViews)
                view.RefreshVisuals();
            _lastAction = "已刷新全部视觉";
        }

        private void ClearAllCores()
        {
            var model = _battleFieldView.Model;
            for (int i = 0; i < model.NodeModels.Length; i++)
            {
                var node = model.NodeModels[i];
                var coreIds = node.Cores.Select(c => c.CoreId).ToList();
                foreach (var cid in coreIds)
                    model.RemoveCore(i, cid);
            }
            _nextCoreId = 1;
            RefreshAllViews();
            _lastAction = "已清空全部 Core";
        }
        #endregion

        #region Turn / Reset
        private void EndTurn()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.TurnEnd });
            _lastAction = "回合结束 → Ephemeral 已清除";
        }

        private void ResetAll()
        {
            _battleFieldView.Model.ResetAll();
            _nextCoreId = 1;
            ClearSelection();
            foreach (var view in _battleFieldView.NodeViews)
                view.RefreshVisuals();
            _lastAction = "已清零初始化";
        }
        #endregion
    }
}
