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
        private Rect _buffPanelRect = new Rect(630, 10, 300, 340);
        private int _buffTargetPlayerId = 0;

        private void Awake()
        {
            _rng = new System.Random();
            _overlayTypeNames = new[] { "Ephemeral (黄/临时)", "Persistent (绿/持续)" };
            _onPlayerTurnStarted = new EventBinding<PlayerTurnStartedEvent>(_ => _currentPhaseLabel = "玩家回合");
            _onPlayerTurnEnded = new EventBinding<PlayerTurnEndedEvent>(_ => _currentPhaseLabel = "非玩家回合");
            EventBus<PlayerTurnStartedEvent>.Subscribe(_onPlayerTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Subscribe(_onPlayerTurnEnded);

            _gaEntries = new (string, string, System.Func<IGameAction>)[]
            {
                ("DamageNode", "全部选中节点", BuildDamageNode),
                ("ScanNode", "全部选中节点", BuildScanNode),
                ("MoveCore", "前2个选中节点", BuildMoveCore),
                ("DrawCard", "抽 1 张", () => new DrawCardAction()),
                ("GainCard", "子弹模板 ×1", BuildGainCard),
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

            _overlayPanelRect = GUILayout.Window(0, _overlayPanelRect, DrawOverlayPanel, "叠层 / 回合控制");
            _corePanelRect = GUILayout.Window(1, _corePanelRect, DrawCorePanel, "棋盘");
            _buffPanelRect = GUILayout.Window(2, _buffPanelRect, DrawBuffPanel, "Buff 测试");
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
                _ => OverlayType.Persistent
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

            // ── Reset ──
            GUILayout.Label("── 重置 ──");
            GUI.backgroundColor = Color.red;
            if (GUILayout.Button("清零初始化", GUILayout.Height(28)))
                ResetAll();
            GUI.backgroundColor = oldBg;

            GUILayout.Space(10);

            // ── 回合系统 ──
            GUILayout.Label("── 回合系统 ──");
            GUILayout.Label($"当前阶段: {_currentPhaseLabel}");
            GUI.backgroundColor = Color.cyan;
            if (GUILayout.Button("玩家回合结束 → EnemyTurn", GUILayout.Height(28)))
                _battleManager?.EndPlayerTurn();
            GUI.backgroundColor = oldBg;

            GUILayout.Space(10);

            // ── GA 入队测试 ──
            GUILayout.Label("── GA 入队测试 ──");
            foreach (var entry in _gaEntries)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{entry.Name}（{entry.Hint}）", GUILayout.Width(190));
                if (GUILayout.Button("入队", GUILayout.Height(22)))
                {
                    var action = entry.Build();
                    if (action != null && _battleManager != null)
                    {
                        _battleManager.ActionQueue.Enqueue(action);
                        _lastAction = $"{entry.Name} 已入队";
                    }
                    else
                    {
                        _lastAction = $"{entry.Name} 入队失败（参数不足）";
                    }
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(4);

            // ── 队列控制 ──
            GUILayout.Label("── 队列控制 ──");
            if (GUILayout.Button("插队测试（选2节点）", GUILayout.Height(24)))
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
            GUILayout.Label("── 状态 ──");
            var model = _battleFieldController.Model;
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
            var model = _battleFieldController.Model;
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
            var model = _battleFieldController.Model;
            for (int i = 0; i < model.NodeModels.Length; i++)
            {
                var node = model.NodeModels[i];
                var coreIds = node.Cores.Select(c => c.CoreId).ToList();
                foreach (var cid in coreIds)
                    model.RemoveCore(i, cid);
            }
            _nextCoreId = 1;
            _lastAction = "已清空全部 Core";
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
            _lastAction = $"插队测试: 主GA插入子Damage(节点{ids[0]})，尾Damage(节点{ids[1]})";
        }

        private void ResetAll()
        {
            _battleFieldController.Model.ResetAll();
            _nextCoreId = 1;
            ClearSelection();
            _lastAction = "已清零初始化";
        }
        #endregion

        #region Buff 测试
        private void DrawBuffPanel(int windowId)
        {
            GUILayout.BeginVertical();

            GUILayout.BeginHorizontal();
            GUILayout.Label("载体:", GUILayout.Width(40));
            if (GUILayout.Button("P0", GUILayout.Width(40))) _buffTargetPlayerId = 0;
            if (GUILayout.Button("P1", GUILayout.Width(40))) _buffTargetPlayerId = 1;
            GUILayout.Label($"→ {_buffTargetPlayerId}");
            GUILayout.EndHorizontal();

            GUILayout.Space(6);

            GUILayout.Label("── AddBuff（程序构建示例）──");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+ 卡费覆盖0\n(回合结束移除)"))
                AddSampleBuff(BuildStatBuffSample());
            if (GUILayout.Button("+ 回合结束抽1\n(1次)"))
                AddSampleBuff(BuildTriggerBuffSample());
            GUILayout.EndHorizontal();

            if (GUILayout.Button("RemoveBuff（移除第一个）"))
                RemoveFirstBuff();
            if (GUILayout.Button("ClearScope(Battle)"))
            {
                _battleManager?.BuffManager?.ClearScope(BuffScope.Battle);
                _lastAction = "ClearScope(Battle) 已调用";
            }

            GUILayout.Space(6);

            GUILayout.Label("── 触发模拟 ──");
            if (GUILayout.Button("发布 PlayerTurnEndedEvent"))
                EventBus<PlayerTurnEndedEvent>.Publish(new PlayerTurnEndedEvent());
            if (GUILayout.Button("发布 CardPlayedEvent"))
                EventBus<CardPlayedEvent>.Publish(new CardPlayedEvent { CardId = -1 });

            GUILayout.Space(6);

            GUILayout.Label("── 查询 ──");
            if (GUILayout.Button("Log GetModifiedValue(CardCost, 3)"))
            {
                var manager = _battleManager?.BuffManager;
                _lastAction = manager != null
                    ? $"ModifiedValue(CardCost) = {manager.GetModifiedValue(_buffTargetPlayerId, StatType.CardCost, 3)}"
                    : "BuffManager 未就绪";
            }
            if (GUILayout.Button("Log Buffs 列表"))
                LogBuffs();

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        /// <summary>测试用被动 buff：StatModifier(CardCost, Override, 0) + 寿命型条目（回合结束移除）。</summary>
        private BuffDataSo BuildStatBuffSample()
        {
            var so = ScriptableObject.CreateInstance<BuffDataSo>();
            so.BuffName = "测试：卡费覆盖0";
            so.BuffDescription = "下一张卡消耗为 0（回合结束移除）";
            var payload = new StatBuffPayload();
            payload.Modifiers.Add(new StatModifier { Type = StatType.CardCost, Op = ModOp.Override, Value = 0 });
            payload.Entries.Add(new BuffTriggerEntry { Trigger = new PlayerTurnEndedTrigger { Count = 1 } });
            so.Payload = payload;
            return so;
        }

        /// <summary>测试用触发 buff：回合结束抽 1 张（1 次）。</summary>
        private BuffDataSo BuildTriggerBuffSample()
        {
            var so = ScriptableObject.CreateInstance<BuffDataSo>();
            so.BuffName = "测试：回合结束抽牌";
            so.BuffDescription = "回合结束时抽 1 张（1 次）";
            var payload = new TriggerBuffPayload();
            var entry = new BuffTriggerEntry { Trigger = new PlayerTurnEndedTrigger { Count = 1 } };
            entry.Effects.Add(new DrawCardPayload());
            payload.Entries.Add(entry);
            so.Payload = payload;
            return so;
        }

        private void AddSampleBuff(BuffDataSo data)
        {
            var manager = _battleManager?.BuffManager;
            if (manager == null)
            {
                _lastAction = "BuffManager 未就绪";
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
                _lastAction = $"P{_buffTargetPlayerId} 无 buff";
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
                      string.Join(" / ", buffs.Select(b => b.Data.BuffName)));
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
                    $"测试主GA：已前端插入子 DamageNodeAction(节点 {_childNodeId})"));
            }
        }
    }
}
