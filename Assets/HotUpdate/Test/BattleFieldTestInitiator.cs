using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Data.Buff;
using Data.Effect;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Gameplay.Battle.Buff;
using Managers;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Data
{
    public class BattleFieldTestInitiator : MonoBehaviour
    {
        [SerializeField] private BattleFieldController _battleFieldController;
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

        // ── Turn system state ──
        private BattleManager _battleManager;
        private string _currentPhaseLabel = "—";
        private EventBinding<PlayerTurnStartedEvent> _onPlayerTurnStarted;
        private EventBinding<PlayerTurnEndedEvent> _onPlayerTurnEnded;

        // ── GA 入队测试 ──
        private (string Name, string Hint, System.Func<IGameAction> Build)[] _gaEntries;

        // ── Buff 测试 ──
        private Rect _buffPanelRect = new Rect(630, 10, 300, 370);
        private int _buffTargetPlayerId = 0;

        private void Awake()
        {
            _rng = new System.Random();
            _overlayTypeNames = new[] { "Ephemeral (yellow/temp)", "Persistent (green/lasting)" };
            _onPlayerTurnStarted = new EventBinding<PlayerTurnStartedEvent>(_ => _currentPhaseLabel = "Player Turn");
            _onPlayerTurnEnded = new EventBinding<PlayerTurnEndedEvent>(_ => _currentPhaseLabel = "Enemy Turn");
            EventBus<PlayerTurnStartedEvent>.Subscribe(_onPlayerTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Subscribe(_onPlayerTurnEnded);

            _gaEntries = new (string, string, System.Func<IGameAction>)[]
            {
                ("DamageNode", "all selected nodes", BuildDamageNode),
                ("ScanNode", "all selected nodes", BuildScanNode),
                ("MoveCore", "first 2 selected nodes", BuildMoveCore),
                ("DrawCard", "draw 1", () => new DrawCardAction()),
                ("GainCard", "bullet template x1", BuildGainCard),
            };
        }

        private void Start()
        {
            _battleManager = FindFirstObjectByType<BattleManager>();
        }

        private void OnDestroy()
        {
            EventBus<PlayerTurnStartedEvent>.Unsubscribe(_onPlayerTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Unsubscribe(_onPlayerTurnEnded);
        }

        private void OnGUI()
        {
            if (_battleFieldController == null || _battleFieldView == null || _battleFieldController.Model == null)
                return;

            _overlayPanelRect = GUILayout.Window(0, _overlayPanelRect, DrawOverlayPanel, "Overlay / Turn Control");
            _corePanelRect = GUILayout.Window(1, _corePanelRect, DrawCorePanel, "Grid");
            _buffPanelRect = GUILayout.Window(2, _buffPanelRect, DrawBuffPanel, "Buff Test");
        }

        #region Panel 1: Overlay + Turn
        private void DrawOverlayPanel(int windowId)
        {
            GUILayout.BeginVertical();

            // ── Overlay Type ──
            GUILayout.Label("── Overlay Type ──");
            _selectedOverlayIndex = GUILayout.SelectionGrid(
                _selectedOverlayIndex, _overlayTypeNames, 1);
            _selectedOverlayType = _selectedOverlayIndex switch
            {
                0 => OverlayType.Ephemeral,
                _ => OverlayType.Persistent
            };

            GUILayout.Space(6);

            // ── Manual Scan ──
            GUILayout.Label("── Manual Scan ──");
            GUILayout.Label($"Selected nodes: {_selectedNodeIds.Count}");
            GUILayout.BeginHorizontal();
            var oldBg = GUI.backgroundColor;
            GUI.backgroundColor = Color.green;
            if (GUILayout.Button($"Scan! ({_selectedOverlayType})", GUILayout.Height(28)))
                ScanSelectedNodes();
            GUI.backgroundColor = oldBg;
            if (GUILayout.Button("Clear selection", GUILayout.Height(28)))
                ClearSelection();
            GUILayout.EndHorizontal();

            GUILayout.Space(6);

            // ── Quick shapes ──
            GUILayout.Label("── Quick Shapes ──");
            if (GUILayout.Button("Select: row #2"))
                SelectRow(2);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Select: column #2"))
                SelectColumn(2);
            if (GUILayout.Button("Select: cross (2,2)"))
                SelectCross(2, 2);
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // ── Reset ──
            GUILayout.Label("── Reset ──");
            GUI.backgroundColor = Color.red;
            if (GUILayout.Button("Full Reset", GUILayout.Height(28)))
                ResetAll();
            GUI.backgroundColor = oldBg;

            GUILayout.Space(10);

            // ── 回合系统 ──
            GUILayout.Label("── Turn System ──");
            GUILayout.Label($"Current phase: {_currentPhaseLabel}");
            GUI.backgroundColor = Color.cyan;
            if (GUILayout.Button("End Player Turn → EnemyTurn", GUILayout.Height(28)))
                _battleManager?.EndPlayerTurn();
            GUI.backgroundColor = oldBg;

            GUILayout.Space(10);

            // ── GA 入队测试 ──
            GUILayout.Label("── GA Enqueue Test ──");
            foreach (var entry in _gaEntries)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{entry.Name} ({entry.Hint})", GUILayout.Width(190));
                if (GUILayout.Button("Enqueue", GUILayout.Height(22)))
                {
                    var action = entry.Build();
                    if (action != null && _battleManager != null)
                    {
                        _battleManager.ActionQueue.Enqueue(action);
                        _lastAction = $"{entry.Name} enqueued";
                    }
                    else
                    {
                        _lastAction = $"{entry.Name} enqueue failed (insufficient params)";
                    }
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(4);

            // ── 队列控制 ──
            GUILayout.Label("── Queue Control ──");
            if (GUILayout.Button("InsertFront test (pick 2 nodes)", GUILayout.Height(24)))
                EnqueueInsertFrontTest();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Pause", GUILayout.Height(24)))
                _battleManager?.ActionQueue.Pause();
            if (GUILayout.Button("Resume", GUILayout.Height(24)))
                _battleManager?.ActionQueue.Resume();
            if (GUILayout.Button("Clear", GUILayout.Height(24)))
                _battleManager?.ActionQueue.Clear();
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // ── Status ──
            GUILayout.Label("── Status ──");
            var model = _battleFieldController.Model;
            int detectedCount = model.NodeModels.Count(n => n.InfoState == InfoState.Detected);
            int destroyedCount = model.NodeModels.Count(n => n.IsDestroyed);
            int totalCores = model.NodeModels.Sum(n => n.TotalCoreCount);
            GUILayout.Label($"Detected: {detectedCount} / {model.NodeModels.Length}");
            GUILayout.Label($"Destroyed: {destroyedCount} / {model.NodeModels.Length}");
            GUILayout.Label($"Total Cores: {totalCores}");

            if (!string.IsNullOrEmpty(_lastAction))
                GUILayout.Label($"Last: {_lastAction}");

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
            if (GUILayout.Button("Scan Select Mode", GUILayout.Height(24)))
                _gridMode = GridMode.SelectForScan;

            GUI.backgroundColor = _gridMode == GridMode.PlaceCore ? Color.yellow : Color.gray;
            if (GUILayout.Button("Core Placement Mode", GUILayout.Height(24)))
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
                GUILayout.Label($"Next CoreId: {_nextCoreId}  |  LMB=add  |  RMB=remove");
            }
            else
            {
                GUILayout.Label($"Selected {_selectedNodeIds.Count} nodes  |  click node to toggle");
            }

            GUILayout.Space(4);

            // ── N x N Grid ──
            var model = _battleFieldController.Model;
            int rows = BoardGeometry.GridRows;
            int cols = BoardGeometry.GridCols;
            float cellSize = Mathf.Clamp(220f / cols, 22f, 50f);
            float gap = 3f;

            for (int row = 0; row < rows; row++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(10);
                for (int col = 0; col < cols; col++)
                {
                    int nodeId = BoardGeometry.RowColToId(row, col);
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
            if (GUILayout.Button("Refresh All Visuals"))
                RefreshAllViews();
            if (GUILayout.Button("Clear All Cores"))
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
                _lastAction = "No nodes selected";
                return;
            }

            if (_battleManager != null)
            {
                _battleManager.ActionQueue.Enqueue(
                    new ScanNodeAction(_selectedNodeIds.ToArray(), _selectedOverlayType));
            }
            else
            {
                var model = _battleFieldController.Model;
                var nodes = _selectedNodeIds.Select(id => model.GetNode(id)).ToArray();
                model.AddScanArea(nodes, _selectedOverlayType, model.CountCoresInNodes(nodes));
            }

            _lastAction = $"{_selectedOverlayType} Scan → {_selectedNodeIds.Count} nodes [{string.Join(",", _selectedNodeIds)}]";
            ClearSelection();
        }

        private void ClearSelection()
        {
            _selectedNodeIds.Clear();
        }

        private void SelectRow(int row)
        {
            ClearSelection();
            for (int col = 0; col < BoardGeometry.GridCols; col++)
                _selectedNodeIds.Add(BoardGeometry.RowColToId(row, col));
        }

        private void SelectColumn(int col)
        {
            ClearSelection();
            for (int row = 0; row < BoardGeometry.GridRows; row++)
                _selectedNodeIds.Add(BoardGeometry.RowColToId(row, col));
        }

        private void SelectCross(int row, int col)
        {
            ClearSelection();
            var nodes = BoardGeometry.GetCross(_battleFieldController.Model.NodeModels, row, col);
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
            _battleFieldController.Model.PlaceCore(nodeId, core);
            _lastAction = $"Core#{core.CoreId} → Node#{nodeId} (P{core.OwnerPlayerId}, {(core.IsReal ? "Real" : "Fake")})";
        }

        private void RemoveCoreFromNode(int nodeId)
        {
            var node = _battleFieldController.Model.GetNode(nodeId);
            if (node.TotalCoreCount == 0) return;

            var core = node.Cores.Last();
            _battleFieldController.Model.RemoveCore(nodeId, core.CoreId);
            _lastAction = $"Removed Core#{core.CoreId} ← Node#{nodeId}";
        }

        private void RefreshAllViews()
        {
            foreach (var view in _battleFieldView.NodeViews)
                view.RefreshVisuals();
            _lastAction = "All visuals refreshed";
        }

        private void ClearAllCores()
        {
            var model = _battleFieldController.Model;
            for (int i = 0; i < model.NodeModels.Length; i++)
            {
                var node = model.NodeModels[i];
                var coreIds = node.Cores.Select(c => c.CoreId).ToList();
                foreach (var cid in coreIds)
                    model.RemoveCore(i, cid);
            }
            _nextCoreId = 1;
            _lastAction = "All cores cleared";
        }
        #endregion

        #region Turn / Reset
        private IGameAction BuildDamageNode()
        {
            if (_selectedNodeIds.Count == 0) return null;
            return new DamageNodeAction(_selectedNodeIds.ToArray());
        }

        private IGameAction BuildScanNode()
        {
            if (_selectedNodeIds.Count == 0) return null;
            return new ScanNodeAction(_selectedNodeIds.ToArray(), _selectedOverlayType);
        }

        private IGameAction BuildMoveCore()
        {
            if (_battleManager == null || _selectedNodeIds.Count < 2) return null;
            var ids = _selectedNodeIds.Take(2).ToArray();
            var from = _battleManager.BattlefieldModel.GetNode(ids[0]);
            if (from.TotalCoreCount == 0) return null;
            return new MoveCoreAction(ids[0], ids[1], _battleManager.LocalPlayerId);
        }

        private IGameAction BuildGainCard()
        {
            var template = CardManager.Instance != null ? CardManager.Instance.BulletCard : null;
            return template != null ? new GainCardAction(template) : null;
        }

        private void EnqueueInsertFrontTest()
        {
            if (_battleManager == null || _selectedNodeIds.Count < 2) return;
            var ids = _selectedNodeIds.Take(2).ToArray();
            _battleManager.ActionQueue.Enqueue(new TestCompositeAction(ids[0]));
            _battleManager.ActionQueue.Enqueue(new DamageNodeAction(new[] { ids[1] }));
            _lastAction = $"InsertFront test: main GA inserted child Damage(node {ids[0]}), tail Damage(node {ids[1]})";
        }

        private void ResetAll()
        {
            _battleFieldController.Model.ResetAll();
            _nextCoreId = 1;
            ClearSelection();
            _lastAction = "Full reset done";
        }
        #endregion

        #region Buff 测试
        private void DrawBuffPanel(int windowId)
        {
            GUILayout.BeginVertical();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Target:", GUILayout.Width(40));
            if (GUILayout.Button("P0", GUILayout.Width(40))) _buffTargetPlayerId = 0;
            if (GUILayout.Button("P1", GUILayout.Width(40))) _buffTargetPlayerId = 1;
            GUILayout.Label($"→ {_buffTargetPlayerId}");
            GUILayout.EndHorizontal();

            GUILayout.Space(6);

            GUILayout.Label("── AddBuff (program-built samples) ──");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Draw 1 on turn end\n(1 trigger)"))
                AddSampleBuff(BuildTriggerBuffSample());
            if (GUILayout.Button("+ Lasts 2 turns\n(stackable)"))
                AddSampleBuff(BuildTickBuffSample());
            GUILayout.EndHorizontal();

            if (GUILayout.Button("RemoveBuff (remove first)"))
                RemoveFirstBuff();
            if (GUILayout.Button("ClearScope(Battle)"))
            {
                _battleManager?.BuffManager?.ClearScope(BuffScope.Battle);
                _lastAction = "ClearScope(Battle) called";
            }

            GUILayout.Space(6);

            GUILayout.Label("── Trigger Simulation (via BuffEventHandler) ──");
            if (GUILayout.Button("Publish PlayerTurnEnded"))
                _battleManager?.BuffManager?.EventHandler?.Publish(BuffEvent.PlayerTurnEnded);
            if (GUILayout.Button("Publish CardPlayed"))
                _battleManager?.BuffManager?.EventHandler?.Publish(BuffEvent.CardPlayed);

            GUILayout.Space(6);

            GUILayout.Label("── Query ──");
            if (GUILayout.Button("Log Buff List"))
                LogBuffs();

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        /// <summary>测试用触发 buff：回合结束抽 1 张（1 次）。</summary>
        private BuffDataSo BuildTriggerBuffSample()
        {
            var so = ScriptableObject.CreateInstance<BuffDataSo>();
            so.BuffName = "Test: Draw on Turn End";
            so.BuffDescription = "Draws 1 card when your turn ends (1 charge)";
            so.TriggerResponder = new BuffResponder { Event = BuffEvent.PlayerTurnEnded, Count = 1 };
            so.Effects.Add(new DrawCardPayload());
            return so;
        }

        /// <summary>测试用寿命 buff：持续 2 回合，可无限叠加（Remaining = 叠加值）。</summary>
        private BuffDataSo BuildTickBuffSample()
        {
            var so = ScriptableObject.CreateInstance<BuffDataSo>();
            so.BuffName = "Test: Lasts 2 Turns";
            so.BuffDescription = "Loses 1 lifetime when your turn ends (stackable)";
            so.MaxStack = 0;
            so.TickResponder = new BuffResponder { Event = BuffEvent.PlayerTurnEnded, Count = 2 };
            return so;
        }

        private void AddSampleBuff(BuffDataSo data)
        {
            var manager = _battleManager?.BuffManager;
            if (manager == null)
            {
                _lastAction = "BuffManager not ready";
                return;
            }
            manager.AddBuff(data.CreateRuntime(_buffTargetPlayerId, _buffTargetPlayerId), BuffScope.Battle);
            _lastAction = $"AddBuff[{data.BuffName}] → P{_buffTargetPlayerId}";
        }

        private void RemoveFirstBuff()
        {
            var manager = _battleManager?.BuffManager;
            if (manager == null) return;
            var buffs = manager.GetBuffs(_buffTargetPlayerId);
            if (buffs.Count == 0)
            {
                _lastAction = $"P{_buffTargetPlayerId} has no buffs";
                return;
            }
            manager.RemoveBuff(buffs[0]);
            _lastAction = $"RemoveBuff[{buffs[0].Data.BuffName}] ← P{_buffTargetPlayerId}";
        }

        private void LogBuffs()
        {
            var manager = _battleManager?.BuffManager;
            if (manager == null) return;
            var buffs = manager.GetBuffs(_buffTargetPlayerId);
            Debug.Log($"[BuffTest] P{_buffTargetPlayerId} buffs ({buffs.Count}): " +
                      string.Join(" / ", buffs.Select(b =>
                          b.Data.BuffName + (b.TickResponder != null && b.TickResponder.Remaining > 0
                              ? $" ×{b.TickResponder.Remaining}" : ""))));
            _lastAction = $"P{_buffTargetPlayerId} buffs: {buffs.Count}";
        }
        #endregion

        /// <summary>测试用主 GA：执行时经 InsertFront 生成子 DamageNodeAction（模拟主 GA 子链，验证深度装配与插队顺序）。</summary>
        private sealed class TestCompositeAction : GameAction
        {
            private readonly int _childNodeId;

            public TestCompositeAction(int childNodeId)
            {
                _childNodeId = childNodeId;
            }

            public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
            {
                ctx.Queue.InsertFront(new DamageNodeAction(new[] { _childNodeId }));
                return UniTask.FromResult(new GameActionResult(
                    GameActionResult.Kind.Success,
                    $"Test main GA: inserted child DamageNodeAction at front (node {_childNodeId})"));
            }
        }
    }
}
