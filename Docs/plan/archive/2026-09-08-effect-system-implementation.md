---
title: 卡牌效果系统实现计划（GameAction / ActionQueue）
status: draft
last_updated: 2026-09-08
last_published: null
related:
  - ../architecture/battle/effect-system-architecture.md
  - ../architecture/turn/turn-system-architecture.md
  - ../architecture/card/card-manager-architecture.md
---

# 卡牌效果系统实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 按 effect-system-architecture.md 重写 GameAction / ActionQueue 为异步接口 + 双端队列 + 深度结算，迁移 5 个原子 GA，并以 BattleFieldTestInitiator 测试面板独立验证（不接入出牌流程）。

**Architecture:** ActionQueue 为纯 C# 驱动循环（UniTask），LinkedList 双端队列承载 `GAEntry { Action, Depth }`；`Enqueue` 尾插 depth=0，`InsertFront` 头插 depth=当前+1（上限 8）；每条目执行完毕后按「下一条 depth < 当前 depth 或队列清空」触发结算点，调用 BM 注入的 `isBattleOver` 委托，战斗结束则 Clear 不广播。GA 构造参数携带确定目标，领域模型经 `GameContext` 获取。

**Tech Stack:** Unity 6.x (URP)、C#、UniTask (com.cysharp.unitask，已安装)、现有 BattleFieldModel / CardManager / EventBus。

**Spec:** `Docs/architecture/battle/effect-system-architecture.md`（§2 核心概念、§3 接口、§4 执行模型、§6 文件清单、§7 边界情况、§8 验收标准）

## Global Constraints

- 本次范围只含架构文档「本次实施」清单：不含 CompositeGameAction 基类、触发系统、新事件契约（均为「规划」）
- 不建测试程序集：验证 = Unity 编译 + 测试面板手动验收（用户偏好）
- 不改场景 / .prefab：本任务无 Editor 接线步骤（纯 C#，BattleManager 场景对象已存在）；新增 `Actions/` 文件夹的 .meta 由 Unity 导入时自动生成
- GA 纯 C#：不引用 UnityEngine（含 Debug.Log 与 Object）；日志由 ActionQueue 统一输出
- MVP 全部 GA 同步完成：`await` 立即返回，UniTask 接口一次到位
- 深度上限 `MaxReactionDepth = 8`；结算只清队列、不广播胜负（胜负转移由 TurnFSM 每帧 Any() 兜底）
- 旧占位 `Assets/Scripts/Gameplay/GameAction/` 目录已不存在（此前重构已删除），无需再删

---

### Task 1: 基础类型 GameActionResult / GameContext

**Files:**
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/GameActionResult.cs`
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/GameContext.cs`

**Interfaces:**
- Consumes: 无（纯新文件）
- Produces:
  - `GameActionResult` — readonly struct，构造签名 `GameActionResult(Kind resultKind, string description, int targetNodeId = -1, bool hitCore = false, bool wasDetected = false)`；属性 `ResultKind / Description / TargetNodeId / HitCore / WasDetected`
  - `GameContext` — 字段 `BattleFieldModel BattleField`、`ActionQueue Queue`（Queue 由 ActionQueue 构造时注入自身）

- [ ] **Step 1: 创建 GameActionResult.cs**

```csharp
namespace Gameplay.Battle.ActionQueue
{
    /// <summary>GA 执行结果：队列日志 / 批界结算记录 / 上层读取。</summary>
    public readonly struct GameActionResult
    {
        public enum Kind { Success, Skipped, Failed }

        public Kind ResultKind { get; }
        public string Description { get; }
        public int TargetNodeId { get; }
        public bool HitCore { get; }
        public bool WasDetected { get; }

        public GameActionResult(Kind resultKind, string description,
            int targetNodeId = -1, bool hitCore = false, bool wasDetected = false)
        {
            ResultKind = resultKind;
            Description = description;
            TargetNodeId = targetNodeId;
            HitCore = hitCore;
            WasDetected = wasDetected;
        }
    }
}
```

- [ ] **Step 2: 创建 GameContext.cs**

```csharp
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue
{
    /// <summary>效果执行的战斗级共享环境（纯数据）。BattleManager 构建，随战斗存活。</summary>
    public sealed class GameContext
    {
        public BattleFieldModel BattleField;
        public ActionQueue Queue;
    }
}
```

- [ ] **Step 3: Commit**

```bash
git add Assets/Scripts/Gameplay/Battle/ActionQueue/GameActionResult.cs Assets/Scripts/Gameplay/Battle/ActionQueue/GameContext.cs
git commit -m "Add GameActionResult and GameContext foundation types for the effect execution layer"
```

---

### Task 2: 队列核心重写（GameAction / ActionQueue / Actions / BattleManager）

**Files:**
- Rewrite: `Assets/Scripts/Gameplay/Battle/ActionQueue/GameAction.cs`（删除现有 4 个具体 GA，只留接口 + 抽象基类）
- Rewrite: `Assets/Scripts/Gameplay/Battle/ActionQueue/ActionQueue.cs`
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DamageNodeAction.cs`
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/ScanNodeAction.cs`
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/MoveCoreAction.cs`
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DrawCardAction.cs`
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainBulletAction.cs`
- Modify: `Assets/Scripts/Managers/BattleManager.cs`（Awake / OnDestroy / Start / 新增委托方法）

**Interfaces:**
- Consumes: Task 1 的 `GameActionResult` / `GameContext`；`BattleFieldModel`（`GetNode / DestroyNode / MoveCore / AddScanArea / CountCoresInNodes`）、`NodeModel`（`IsDestroyed / FindCore / HasAnyCore / InfoState`）、`CardManager.Instance`（`DeckCount / DrawCard() / GainBullet()`）均为现有 API，不改动
- Produces:
  - `IGameAction { bool Validate(GameContext); UniTask<GameActionResult> ExecuteAsync(GameContext); void Cancel(GameContext); }`
  - `abstract class GameAction : IGameAction`（Validate 默认 true，Cancel 默认空）
  - `ActionQueue(GameContext context, Func<GameContext, bool> isBattleOver)`；`bool IsRunning`；`const int MaxReactionDepth = 8`；`Enqueue(IGameAction)` 尾插 depth=0；`InsertFront(IGameAction)` 头插 depth=当前+1；`Pause() / Resume() / Clear()`
  - 具体 GA 构造签名：`DamageNodeAction(int nodeId)`、`ScanNodeAction(int[] nodeIds, OverlayType type)`、`MoveCoreAction(int fromNodeId, int toNodeId, int coreId)`、`DrawCardAction()`、`GainBulletAction()`（目标为构造参数，模型经 ctx 获取）

- [ ] **Step 1: 重写 GameAction.cs（全文件替换）**

```csharp
using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue
{
    /// <summary>战斗领域变更单元：有序、可被反应插入、结果需记录。具体 GA 构造参数永远携带确定目标。</summary>
    public interface IGameAction
    {
        bool Validate(GameContext ctx);
        UniTask<GameActionResult> ExecuteAsync(GameContext ctx);
        void Cancel(GameContext ctx);
    }

    public abstract class GameAction : IGameAction
    {
        public virtual bool Validate(GameContext ctx) => true;
        public abstract UniTask<GameActionResult> ExecuteAsync(GameContext ctx);
        public virtual void Cancel(GameContext ctx) { }
    }
}
```

- [ ] **Step 2: 重写 ActionQueue.cs（全文件替换）**

```csharp
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Gameplay.Battle.ActionQueue
{
    public struct GAEntry
    {
        public IGameAction Action;
        public int Depth;
    }

    /// <summary>效果执行队列：FIFO + 前端插队（反应型效果），深度批界结算。纯 C#，BattleManager 持有。</summary>
    public class ActionQueue
    {
        public const int MaxReactionDepth = 8;

        private readonly LinkedList<GAEntry> _queue = new();
        private readonly GameContext _context;
        private readonly Func<GameContext, bool> _isBattleOver;
        private bool _isRunning;
        private bool _paused;
        private GAEntry _current;
        private bool _executing;

        public bool IsRunning => _isRunning;

        public ActionQueue(GameContext context, Func<GameContext, bool> isBattleOver)
        {
            _context = context;
            _isBattleOver = isBattleOver;
            context.Queue = this;
        }

        public void Enqueue(IGameAction action)
        {
            if (action == null)
            {
                Debug.LogWarning("[ActionQueue] 忽略 null 行动");
                return;
            }

            _queue.AddLast(new GAEntry { Action = action, Depth = 0 });
            if (!_isRunning)
                DriveQueue().Forget();
        }

        public void InsertFront(IGameAction action)
        {
            if (action == null)
            {
                Debug.LogWarning("[ActionQueue] 忽略 null 行动");
                return;
            }

            int depth = (_isRunning ? _current.Depth : 0) + 1;
            if (depth > MaxReactionDepth)
            {
                Debug.LogWarning($"[ActionQueue] {action.GetType().Name} 反应深度 {depth} 超过上限 {MaxReactionDepth}，拒绝入队");
                return;
            }

            _queue.AddFirst(new GAEntry { Action = action, Depth = depth });
            if (!_isRunning)
                DriveQueue().Forget();
        }

        public void Pause() => _paused = true;

        public void Resume() => _paused = false;

        public void Clear()
        {
            if (_executing && _current.Action != null)
                _current.Action.Cancel(_context);
            _queue.Clear();
            _paused = false;
        }

        private async UniTask DriveQueue()
        {
            _isRunning = true;
            while (_queue.Count > 0)
            {
                await UniTask.WaitWhile(() => _paused);
                if (_queue.Count == 0) break;

                _current = _queue.First.Value;
                _queue.RemoveFirst();
                var entry = _current;

                if (!entry.Action.Validate(_context))
                {
                    Debug.LogWarning($"[ActionQueue] {entry.Action.GetType().Name} Validate 失败，已跳过");
                    continue;
                }

                _executing = true;
                GameActionResult result;
                try
                {
                    result = await entry.Action.ExecuteAsync(_context);
                }
                finally
                {
                    _executing = false;
                }

                Debug.Log($"[ActionQueue] {entry.Action.GetType().Name} → {result.ResultKind} | {result.Description}");

                if (ShouldSettle(entry))
                {
                    Debug.Log($"[ActionQueue] 结算点（depth {entry.Depth} 批界完成）");
                    if (_isBattleOver(_context))
                    {
                        Debug.Log("[ActionQueue] 结算：战斗结束，清空剩余队列");
                        Clear();
                        break;
                    }
                }
            }
            _isRunning = false;
        }

        private bool ShouldSettle(GAEntry completed)
        {
            if (_queue.Count == 0) return true;
            return _queue.First.Value.Depth < completed.Depth;
        }
    }
}
```

- [ ] **Step 3: 创建 Actions/DamageNodeAction.cs**

```csharp
using Cysharp.Threading.Tasks;
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>攻击节点：命中即摧毁（含核心/假核心）。</summary>
    public class DamageNodeAction : GameAction
    {
        private readonly int _nodeId;

        public DamageNodeAction(int nodeId)
        {
            _nodeId = nodeId;
        }

        public override bool Validate(GameContext ctx)
        {
            return ctx.BattleField != null && !ctx.BattleField.GetNode(_nodeId).IsDestroyed;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var node = ctx.BattleField.GetNode(_nodeId);
            bool wasDetected = node.InfoState == InfoState.Detected;
            bool hitCore = node.HasAnyCore;
            ctx.BattleField.DestroyNode(_nodeId);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"节点 {_nodeId} 已摧毁{(hitCore ? "（命中核心）" : "")}",
                _nodeId, hitCore, wasDetected));
        }
    }
}
```

- [ ] **Step 4: 创建 Actions/ScanNodeAction.cs**

```csharp
using System.Linq;
using Cysharp.Threading.Tasks;
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>扫描指定节点集，添加叠层并返回核心总数。</summary>
    public class ScanNodeAction : GameAction
    {
        private readonly int[] _nodeIds;
        private readonly OverlayType _type;

        public ScanNodeAction(int[] nodeIds, OverlayType type)
        {
            _nodeIds = nodeIds;
            _type = type;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _nodeIds == null || _nodeIds.Length == 0) return false;
            return _nodeIds.All(id => !ctx.BattleField.GetNode(id).IsDestroyed);
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var nodes = _nodeIds.Select(id => ctx.BattleField.GetNode(id)).ToArray();
            int coreCount = ctx.BattleField.CountCoresInNodes(nodes);
            ctx.BattleField.AddScanArea(nodes, _type, coreCount);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"扫描 {_nodeIds.Length} 节点, 类型 {_type}, 发现核心 {coreCount}"));
        }
    }
}
```

- [ ] **Step 5: 创建 Actions/MoveCoreAction.cs**

```csharp
using Cysharp.Threading.Tasks;
using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>移动核心：from → to。</summary>
    public class MoveCoreAction : GameAction
    {
        private readonly int _fromNodeId;
        private readonly int _toNodeId;
        private readonly int _coreId;

        public MoveCoreAction(int fromNodeId, int toNodeId, int coreId)
        {
            _fromNodeId = fromNodeId;
            _toNodeId = toNodeId;
            _coreId = coreId;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _fromNodeId == _toNodeId) return false;
            var from = ctx.BattleField.GetNode(_fromNodeId);
            var to = ctx.BattleField.GetNode(_toNodeId);
            return !from.IsDestroyed && !to.IsDestroyed && from.FindCore(_coreId);
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            ctx.BattleField.MoveCore(_fromNodeId, _toNodeId, _coreId);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"Core#{_coreId}: 节点 {_fromNodeId} → {_toNodeId}"));
        }
    }
}
```

- [ ] **Step 6: 创建 Actions/DrawCardAction.cs**

```csharp
using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>抽 1 张牌（牌库空 → DrawFailedEvent 由 CardManager 发布，本 GA 返回 Skipped）。</summary>
    public class DrawCardAction : GameAction
    {
        public override bool Validate(GameContext ctx)
        {
            return Managers.CardManager.Instance != null && Managers.CardManager.Instance.DeckCount > 0;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            bool ok = Managers.CardManager.Instance.DrawCard();
            return UniTask.FromResult(ok
                ? new GameActionResult(GameActionResult.Kind.Success, "抽牌成功")
                : new GameActionResult(GameActionResult.Kind.Skipped, "牌库为空，抽牌失败"));
        }
    }
}
```

- [ ] **Step 7: 创建 Actions/GainBulletAction.cs**

```csharp
using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>得 1 发子弹（连锁奖励载体，本次仅测试用）。</summary>
    public class GainBulletAction : GameAction
    {
        public override bool Validate(GameContext ctx)
        {
            return Managers.CardManager.Instance != null;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            Managers.CardManager.Instance.GainBullet();
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success, "获得 1 发子弹"));
        }
    }
}
```

- [ ] **Step 8: 修改 BattleManager.cs 注入 GameContext + isBattleOver 委托**

字段区（`private bool _coresDeployed;` 之后）新增：

```csharp
        private GameContext _context;
```

Awake 替换：

```csharp
        protected override void Awake()
        {
            base.Awake();
            _context = new GameContext();
            ActionQueue = new ActionQueue(_context, IsBattleOverCheck);
            _turnManager = new TurnManager(this);
            _emberManager = new EmberManager();
        }
```

OnDestroy 替换：

```csharp
        protected override void OnDestroy()
        {
            ActionQueue?.Clear();
            _emberManager?.Dispose();
            base.OnDestroy();
        }
```

Start 中 `BattlefieldModel = controller.Model;` 之后新增：

```csharp
            _context.BattleField = controller.Model;
```

「State 调用方法」region 之后（`EndBattle` 之后、私有辅助方法 region 之前）新增：

```csharp
        private bool IsBattleOverCheck(GameContext ctx) => IsBattleOver;
```

> 说明：委托复用现有 `IsBattleOver` 属性（含 `_coresDeployed` 守卫）。若注入纯 `CountAliveRealCores` 计数，部署核心前（双方均为 0）任何测试行动都会立即触发「战斗结束 → Clear」，测试面板在部署前将无法验证顺序/插队；守卫只在部署后启用结算判定，与验收标准 #4 一致。

- [ ] **Step 9: Commit**

```bash
git add Assets/Scripts/Gameplay/Battle/ActionQueue/ Assets/Scripts/Managers/BattleManager.cs
git commit -m "Rewrite ActionQueue as async dual-ended queue with depth settlement; migrate atomic GAs to Actions/ and inject GameContext/isBattleOver from BattleManager"
```

---

### Task 3: 测试面板接入新队列 API

> **已实施（2026-09-08，提交 b144154）：** 按用户要求改为 GA 列表式 UI——`_gaEntries` 列举五个原子 GA（名称/参数提示/Build 工厂），每行独立「入队」按钮；保留插队测试（TestCompositeAction 嵌套类）与 Pause/Resume/Clear。原计划中的固定按钮 + 顺序测试按钮未采用（GA 列表 + Pause 批量入队覆盖顺序验证）。

**Files:**
- Modify: `Assets/Scripts/Test/BattleFieldTestInitiator.cs`

**Interfaces:**
- Consumes: Task 2 全部产出；`OverlayType`、`CoreInfo`（现有）
- Produces: 无外部接口（面板私有方法）；新增私有嵌套类 `TestCompositeAction : GameAction`（模拟主 GA：执行时 `ctx.Queue.InsertFront` 生成子 DamageNodeAction）

- [ ] **Step 1: 新增 using**

`using UnityEngine;` 之前（保持字母序）新增两行：

```csharp
using Cysharp.Threading.Tasks;
using Gameplay.Battle.ActionQueue.Actions;
```

- [ ] **Step 2: 替换「── Action 测试 ──」按钮区（现有 3 按钮段）**

原：

```csharp
            // ── Action 测试 ──
            GUILayout.Label("── Action 测试 ──");
            GUI.backgroundColor = Color.magenta;
            if (GUILayout.Button("DamageAction → 首个选中节点", GUILayout.Height(26)))
                EnqueueDamageAction();
            if (GUILayout.Button("ScanAction → 全部选中节点", GUILayout.Height(26)))
                EnqueueScanAction();
            if (GUILayout.Button("MoveAction → 前2个选中节点", GUILayout.Height(26)))
                EnqueueMoveAction();
            GUI.backgroundColor = oldBg;
```

新：

```csharp
            // ── Action 测试 ──
            GUILayout.Label("── Action 测试 ──");
            GUI.backgroundColor = Color.magenta;
            if (GUILayout.Button("DamageNode → 首个选中节点", GUILayout.Height(26)))
                EnqueueDamageAction();
            if (GUILayout.Button("ScanNode → 全部选中节点", GUILayout.Height(26)))
                EnqueueScanAction();
            if (GUILayout.Button("MoveCore → 前2个选中节点", GUILayout.Height(26)))
                EnqueueMoveAction();
            if (GUILayout.Button("DrawCard（牌库抽1）", GUILayout.Height(26)))
                EnqueueDrawCard();
            if (GUILayout.Button("GainBullet（得子弹）", GUILayout.Height(26)))
                EnqueueGainBullet();
            GUI.backgroundColor = oldBg;

            GUILayout.Space(4);

            // ── 队列控制测试 ──
            GUILayout.Label("── 队列控制测试 ──");
            if (GUILayout.Button("顺序: Scan→Damage→Draw", GUILayout.Height(26)))
                EnqueueSequenceTest();
            if (GUILayout.Button("插队: 主GA(d0)→子Damage(d1)→Damage(d0)", GUILayout.Height(26)))
                EnqueueInsertFrontTest();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Pause", GUILayout.Height(26)))
                _battleManager?.ActionQueue.Pause();
            if (GUILayout.Button("Resume", GUILayout.Height(26)))
                _battleManager?.ActionQueue.Resume();
            if (GUILayout.Button("Clear", GUILayout.Height(26)))
                _battleManager?.ActionQueue.Clear();
            GUILayout.EndHorizontal();
```

- [ ] **Step 3: 更新 ScanSelectedNodes 的队列分支（构造签名去掉 model 参数）**

原：

```csharp
                _battleManager.ActionQueue.Enqueue(
                    new ScanAction(_battleManager.BattlefieldModel,
                        _selectedNodeIds.ToArray(), _selectedOverlayType));
```

新：

```csharp
                _battleManager.ActionQueue.Enqueue(
                    new ScanNodeAction(_selectedNodeIds.ToArray(), _selectedOverlayType));
```

- [ ] **Step 4: 重写三个 Enqueue 方法 + 新增两个 GA 方法与两个测试方法**

替换 `EnqueueDamageAction` / `EnqueueScanAction` / `EnqueueMoveAction` 三个方法为：

```csharp
        private void EnqueueDamageAction()
        {
            if (_battleManager == null || _selectedNodeIds.Count == 0) return;
            int nodeId = _selectedNodeIds.First();
            _battleManager.ActionQueue.Enqueue(new DamageNodeAction(nodeId));
            _lastAction = $"DamageNodeAction → 节点 {nodeId}";
        }

        private void EnqueueScanAction()
        {
            if (_battleManager == null || _selectedNodeIds.Count == 0) return;
            _battleManager.ActionQueue.Enqueue(
                new ScanNodeAction(_selectedNodeIds.ToArray(), _selectedOverlayType));
            _lastAction = $"ScanNodeAction → {_selectedNodeIds.Count} 节点";
        }

        private void EnqueueMoveAction()
        {
            if (_battleManager == null || _selectedNodeIds.Count < 2) return;
            var ids = _selectedNodeIds.Take(2).ToArray();
            var from = _battleManager.BattlefieldModel.GetNode(ids[0]);
            if (from.TotalCoreCount == 0) { _lastAction = "起始节点无核心"; return; }
            var core = from.Cores.First();
            _battleManager.ActionQueue.Enqueue(
                new MoveCoreAction(ids[0], ids[1], core.CoreId));
            _lastAction = $"MoveCoreAction → Core#{core.CoreId}";
        }

        private void EnqueueDrawCard()
        {
            if (_battleManager == null) return;
            _battleManager.ActionQueue.Enqueue(new DrawCardAction());
            _lastAction = "DrawCardAction 已入队";
        }

        private void EnqueueGainBullet()
        {
            if (_battleManager == null) return;
            _battleManager.ActionQueue.Enqueue(new GainBulletAction());
            _lastAction = "GainBulletAction 已入队";
        }

        private void EnqueueSequenceTest()
        {
            if (_battleManager == null || _selectedNodeIds.Count == 0) return;
            _battleManager.ActionQueue.Enqueue(
                new ScanNodeAction(_selectedNodeIds.ToArray(), _selectedOverlayType));
            _battleManager.ActionQueue.Enqueue(new DamageNodeAction(_selectedNodeIds.First()));
            _battleManager.ActionQueue.Enqueue(new DrawCardAction());
            _lastAction = "顺序测试: Scan→Damage→Draw 已入队";
        }

        private void EnqueueInsertFrontTest()
        {
            if (_battleManager == null || _selectedNodeIds.Count < 2) return;
            var ids = _selectedNodeIds.Take(2).ToArray();
            _battleManager.ActionQueue.Enqueue(new TestCompositeAction(ids[0]));
            _battleManager.ActionQueue.Enqueue(new DamageNodeAction(ids[1]));
            _lastAction = $"插队测试: 主GA插入子Damage(节点{ids[0]})，尾Damage(节点{ids[1]})";
        }
```

- [ ] **Step 5: 类末尾（最后一个 region 结束、类闭合括号前）新增测试主 GA 嵌套类**

```csharp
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
                ctx.Queue.InsertFront(new DamageNodeAction(_childNodeId));
                return UniTask.FromResult(new GameActionResult(
                    GameActionResult.Kind.Success,
                    $"测试主GA：已前端插入子 DamageNodeAction(节点 {_childNodeId})"));
            }
        }
```

- [ ] **Step 6: Commit**

```bash
git add Assets/Scripts/Test/BattleFieldTestInitiator.cs
git commit -m "Wire test panel to new queue API; add sequence/insert-front/pause/clear test buttons and DrawCard/GainBullet actions"
```

---

### Task 4: 编译验证与验收

**Files:** 无（如有编译修复则改对应文件）

- [ ] **Step 1: 打开 Unity 编译**

在 Unity Editor 中打开项目，等待编译完成；若有编译错误，修复后重复。预期无错误：旧 `ScanAction / DamageAction / MoveAction / DrawCardAction` 引用点仅 BattleFieldTestInitiator（已全部更新），`IsExecuting` 无外部引用。

- [ ] **Step 2: 运行验收清单（Play 模式 + Console 日志）**

对照架构文档 §8，逐项操作：

| # | 验收项 | 面板操作 | 预期 |
|---|--------|---------|------|
| 1 | 顺序执行 | 选中节点 → 「顺序: Scan→Damage→Draw」 | Console 按 Scan→Damage→Draw 顺序输出，末尾一次「结算点」 |
| 2 | 前端插队 | 选中 2 节点 → 「插队」按钮 | 顺序：测试主GA(d0) → 子Damage(d1) → 尾Damage(d0) → 结算 → 尾执行 → 结算 |
| 3 | 深度结算 | 观察 #2 日志 | 子链（d1）完成、下一条 depth 回退（d0）时触发「结算点」，整条子链只结算一次 |
| 4 | 结算清空 | 部署完成后摧毁一侧全部 Real 核心，再入队多个行动 | 结算点日志后「战斗结束，清空剩余队列」，剩余 GA 不执行 |
| 5 | Validate 失败 | 对已摧毁节点再点 DamageNode | 警告「Validate 失败，已跳过」，后续 GA 继续 |
| 6 | Pause/Resume | Pause → 入队若干 → 无日志 → Resume | 恢复后按序执行 |
| 7 | Clear | Pause → 入队 → Clear → Resume | 无执行，队列已清空 |
| 8 | 异步接口 | 观察所有 GA 日志 | 全部同步完成，无挂起 |
| 9 | 五 GA 按钮 | DamageNode / ScanNode / MoveCore / DrawCard / GainBullet | 各自效果生效（叠层 / 摧毁 / 移动 / 手牌+1 / 子弹入牌） |
| 10 | 纯 C# | 检查 GA 源码 | Actions/ 下无 UnityEngine 引用 |

- [ ] **Step 3: 提交验收修复（如有）**

```bash
git add -A
git commit -m "Fix issues found during effect system verification"
```

- [ ] **Step 4（可选，需用户确认）: 更新架构文档状态**

将 `Docs/architecture/battle/effect-system-architecture.md` 的 `status: draft` 调整为实施后状态，并同步「本次实施 / 规划」分界表述。由用户决定是否执行及措辞。

---

## 自审记录

**Spec 覆盖**：§2.2 GameContext（Task 1）、§2.3 GameActionResult（Task 1）、§3.1 接口（Task 2 Step 1）、§3.2 五原子 GA（Task 2 Step 3-7）、§4.1-4.5 队列模型（Task 2 Step 2）、文件清单 BattleManager / 测试面板（Task 2 Step 8 / Task 3）、§8 验收（Task 4）。「规划」项（CompositeGameAction 基类、PlaceFakeCoreAction、DestroyNodeAction、触发系统、新事件）未实现——Task 3 的 TestCompositeAction 是测试面板私有嵌套类，非规划中的 CompositeGameAction 基类。

**已知偏差**：`isBattleOver` 委托复用含 `_coresDeployed` 守卫的 `IsBattleOver` 属性（Task 2 Step 8 说明），防止部署前测试行动误触战斗结束清空。

**类型一致性**：`GameActionResult` 构造签名、`InsertFront` 深度装配（`_current.Depth + 1`，空闲时按 0 计）、`MaxReactionDepth = 8`、Actions 命名空间 `Gameplay.Battle.ActionQueue.Actions` 在各任务间一致。
