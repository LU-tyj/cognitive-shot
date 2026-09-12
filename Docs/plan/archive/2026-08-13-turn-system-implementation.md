# 回合系统实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 实现战斗回合制流程：TurnManager + TurnFSM（6 状态）+ BattleBaseState（UniTask 驱动）+ GameAction/ActionQueue + BattleManager 门面。

**Architecture:** BattleManager（MonoBehaviour，Battle 作用域根）持有 ActionQueue 与 TurnManager。TurnManager 驱动 TurnFSM（BaseStateMachine 子类）在 6 个 BattleBaseState 间流转。State 不直接访问子系统，统一调用 BattleManager 门面方法。阶段变更通过 EventBus 广播。

**Tech Stack:** Unity 6.x (URP)、C#、UniTask (com.cysharp.unitask，已安装)、现有 Utils.EventBus / Utils.StateMachine、DOTween。

**设计文档：** `Docs/plan/2026-08-10-turn-system-design.md`

## Global Constraints

- Unity 6.x，UniTask 命名空间为 `Cysharp.Threading.Tasks`，git URL 包已装入 `Packages/manifest.json`
- 测试方式：打开 `Assets/Scenes/BattleFieldScene.unity` 按 Play，用 `BattleFieldTestInitiator` 的 OnGUI 面板驱动；无自动化测试框架
- 编译验证：Unity Console 无报错为准（`dotnet build` 需 Unity 重新生成 csproj 后才包含新文件，仅作辅助）
- 命名空间：回合系统用 `Gameplay.Turn`，State 用 `Gameplay.Turn.States`，BattleManager 用 `Gameplay`
- 所有文档写入 `Docs/`；代码注释仅写"为什么"（未实现系统的占位说明）
- 提交风格参考仓库历史：单行英文摘要
- `DrawCardAction` 方法体保持为空（CardManager 未实现）；`ActionQueue.InsertFront()` 仅定义接口（RelicManager 未设计）
- AIManager / CardManager 不存在——所有涉及它们的门面方法用 Debug.Log 占位，不建空类

---

### Task 1: 更新 TurnPhase 枚举并适配现有消费方

**Files:**
- Modify: `Assets/Scripts/Utils/EventBus/Events.cs`
- Modify: `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs:252`
- Modify: `Assets/Scripts/Test/BattleFieldTestInitiator.cs:362`

**Interfaces:**
- Consumes: 无
- Produces: `TurnPhase` 枚举 6 值：`CombatInit, Intent, PlayerTurn, EnemyTurn, TurnEnd, BattleEnd`；新事件 `BattleEndedEvent { bool PlayerWin }`

- [ ] **Step 1: 替换 Events.cs 中的 TurnPhase 枚举，并新增 BattleEndedEvent**

`Assets/Scripts/Utils/EventBus/Events.cs` 中，将现有枚举整体替换：

```csharp
    public enum TurnPhase
    {
        CombatInit,
        Intent,
        PlayerTurn,
        EnemyTurn,
        TurnEnd,
        BattleEnd
    }
```

并在 `TurnPhaseEvent` 之后新增：

```csharp
    public struct BattleEndedEvent : IEvent
    {
        public bool PlayerWin;
    }
```

- [ ] **Step 2: 适配 BattleFieldView 的枚举引用**

`Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs:252`，将：

```csharp
            if (e.Phase != TurnPhase.End) return;
```

改为：

```csharp
            if (e.Phase != TurnPhase.TurnEnd) return;
```

- [ ] **Step 3: 适配 BattleFieldTestInitiator 的枚举引用**

`Assets/Scripts/Test/BattleFieldTestInitiator.cs:362`，将：

```csharp
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.End });
```

改为：

```csharp
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.TurnEnd });
```

（Task 6 会将此按钮改为调用 `BattleManager.EndPlayerTurn()`，此处仅保证编译。）

- [ ] **Step 4: 编译验证**

打开 Unity，等待导入完成，Console 无编译错误。

- [ ] **Step 5: Play 回归验证**

Play 模式下用测试面板放置 Ephemeral 叠层 → 点击"回合结束 (清除Ephemeral)" → 叠层仍正常淡出清除（原有功能未破坏）。

- [ ] **Step 6: Commit**

```bash
git add Assets/Scripts/Utils/EventBus/Events.cs Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs Assets/Scripts/Test/BattleFieldTestInitiator.cs
git commit -m "Update TurnPhase enum to 6-phase flow, add BattleEndedEvent"
```

---

### Task 2: GameAction + ActionQueue + 3 个 Action

**Files:**
- Create: `Assets/Scripts/Gameplay/Turn/GameAction.cs`（含 GameAction 抽象类、ActionQueue、ScanAction、DamageAction、MoveAction、DrawCardAction）

**Interfaces:**
- Consumes: `Gameplay.BattleField.BattleFieldModel`（`GetNode` / `CountCoresInNodes` / `AddScanArea` / `MoveCore`）、`Gameplay.BattleField.Node.NodeModel`（`IsDestroyed` / `SetDestroyed` / `FindCore`）、`Gameplay.BattleField.OverlayType`
- Produces:
  - `abstract class GameAction { abstract bool Validate(); abstract void Execute(); }`
  - `class ActionQueue { bool IsExecuting { get; } void Enqueue(GameAction) void InsertFront(GameAction) }`
  - `ScanAction(BattleFieldModel model, int[] nodeIds, OverlayType type)`
  - `DamageAction(BattleFieldModel model, int nodeId)`
  - `MoveAction(BattleFieldModel model, int fromNodeId, int toNodeId, int coreId)`
  - `DrawCardAction()`（空实现）

- [ ] **Step 1: 创建 GameAction.cs**

```csharp
using System.Collections.Generic;
using System.Linq;
using Gameplay.BattleField;
using UnityEngine;

namespace Gameplay.Turn
{
    public abstract class GameAction
    {
        public abstract bool Validate();
        public abstract void Execute();
    }

    public class ActionQueue
    {
        private readonly Queue<GameAction> _queue = new();
        private bool _isExecuting;

        public bool IsExecuting => _isExecuting;

        public void Enqueue(GameAction action)
        {
            _queue.Enqueue(action);
            if (_isExecuting) return;

            _isExecuting = true;
            try
            {
                while (_queue.Count > 0)
                {
                    var next = _queue.Dequeue();
                    if (next.Validate())
                        next.Execute();
                    else
                        Debug.LogWarning($"[ActionQueue] {next.GetType().Name} Validate 失败，已跳过");
                }
            }
            finally
            {
                _isExecuting = false;
            }
        }

        public void InsertFront(GameAction action)
        {
            // RelicManager 设计完成后实现：反应型效果插队执行
            Debug.LogWarning($"[ActionQueue] InsertFront 未实现，{action.GetType().Name} 被忽略");
        }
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
            _model.GetNode(_nodeId).SetDestroyed(true);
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
        // CardManager 未实现，方法体保持为空
        public override bool Validate() { return false; }
        public override void Execute() { }
    }
}
```

- [ ] **Step 2: 编译验证**

打开 Unity，等待导入完成，Console 无编译错误。

- [ ] **Step 3: Commit**

```bash
git add Assets/Scripts/Gameplay/Turn/GameAction.cs
git commit -m "Add GameAction system: ActionQueue, ScanAction, DamageAction, MoveAction"
```

---

### Task 3: BattleManager（门面 + 生命周期 + IsBattleOver）

**Files:**
- Create: `Assets/Scripts/Gameplay/BattleManager.cs`

**Interfaces:**
- Consumes: Task 2 的 `ActionQueue`；`Gameplay.BattleField.BattleFieldView`（`Model` 属性）、`Utils.EventBus`
- Produces（Task 4/5/6 依赖的确切签名）：
  - `static BattleManager Instance { get; }`
  - `ActionQueue ActionQueue { get; }`
  - `BattleFieldModel BattlefieldModel { get; }`
  - `bool IsBattleOver { get; }`
  - 门面方法：`InitializeBattle()` / `OnCoresDeployed()` / `RevealEnemyIntent()` / `StartPlayerTurn()` / `EndPlayerTurn()` / `ExecuteEnemyTurn()` / `CleanupTurn()` / `EndBattle()`

- [ ] **Step 1: 创建 BattleManager.cs**

```csharp
using Gameplay.BattleField;
using Gameplay.Turn;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay
{
    public class BattleManager : MonoBehaviour
    {
        public static BattleManager Instance { get; private set; }

        public ActionQueue ActionQueue { get; private set; }
        public BattleFieldModel BattlefieldModel { get; private set; }

        private bool _coresDeployed;

        public bool IsBattleOver =>
            _coresDeployed && BattlefieldModel != null &&
            (CountAliveRealCores(0) == 0 || CountAliveRealCores(1) == 0);

        private void Awake()
        {
            Instance = this;
            ActionQueue = new ActionQueue();
        }

        private void Start()
        {
            var view = FindFirstObjectByType<BattleFieldView>();
            if (view == null)
            {
                Debug.LogError("[BattleManager] 场景中未找到 BattleFieldView，战斗无法启动");
                return;
            }
            BattlefieldModel = view.Model;
            // Task 5 接入：TurnManager.StartBattle()
        }

        private void Update()
        {
            // Task 5 接入：TurnManager.Update()
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        #region 阶段门面
        public void InitializeBattle()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.CombatInit });
            Debug.Log("[BattleManager] CombatInit: 请部署双方核心后点击「部署完成」");
        }

        public void OnCoresDeployed()
        {
            _coresDeployed = true;
            Debug.Log("[BattleManager] 核心部署完成");
            // Task 5 接入：标记 CombatInitState.IsComplete
        }

        public void RevealEnemyIntent()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.Intent });
            Debug.Log("[BattleManager] Intent: AI 意图已锁定（AIManager 未实现，占位）");
        }

        public void StartPlayerTurn()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.PlayerTurn });
            Debug.Log("[BattleManager] PlayerTurn: 抽牌 + 子弹（CardManager 未实现，占位）");
        }

        public void EndPlayerTurn()
        {
            // Task 5 接入：标记 PlayerTurnState.IsComplete
        }

        public void ExecuteEnemyTurn()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.EnemyTurn });
            Debug.Log("[BattleManager] EnemyTurn: AI 行动序列（AIManager 未实现，占位）");
        }

        public void CleanupTurn()
        {
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.TurnEnd });
            Debug.Log("[BattleManager] TurnEnd: Ephemeral 清除 + 手牌上限检查（CardManager 未实现，占位）");
        }

        public void EndBattle()
        {
            bool playerWin = CountAliveRealCores(1) == 0;
            EventBus<TurnPhaseEvent>.Publish(new TurnPhaseEvent { Phase = TurnPhase.BattleEnd });
            EventBus<BattleEndedEvent>.Publish(new BattleEndedEvent { PlayerWin = playerWin });
            Debug.Log($"[BattleManager] BattleEnd: {(playerWin ? "胜利" : "失败")}");
        }
        #endregion

        private int CountAliveRealCores(int ownerPlayerId)
        {
            if (BattlefieldModel == null) return 0;
            int count = 0;
            foreach (var node in BattlefieldModel.NodeModels)
            {
                if (node.IsDestroyed) continue;
                foreach (var core in node.Cores)
                    if (core.OwnerPlayerId == ownerPlayerId && core.IsReal)
                        count++;
            }
            return count;
        }
    }

    // 临时脚手架：确保 Play 模式自动创建 BattleManager。
    // 正式 BattleScene 预放置 BattleManager 后删除本类。
    public static class BattleManagerBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBattleManagerExists()
        {
            if (Object.FindFirstObjectByType<BattleManager>() == null)
                new GameObject("BattleManager").AddComponent<BattleManager>();
        }
    }
}
```

- [ ] **Step 2: 编译验证**

打开 Unity，等待导入完成，Console 无编译错误。

- [ ] **Step 3: Play 冒烟验证**

Play 模式下 Console 应出现 `[BattleManager]` 开头的日志（证明 Bootstrap 自动创建成功）。

- [ ] **Step 4: Commit**

```bash
git add Assets/Scripts/Gameplay/BattleManager.cs
git commit -m "Add BattleManager facade with battle-over detection and runtime bootstrap"
```

---

### Task 4: BattleBaseState + 6 个战斗状态

**Files:**
- Create: `Assets/Scripts/Gameplay/Turn/States/BattleBaseState.cs`
- Create: `Assets/Scripts/Gameplay/Turn/States/CombatInitState.cs`
- Create: `Assets/Scripts/Gameplay/Turn/States/IntentState.cs`
- Create: `Assets/Scripts/Gameplay/Turn/States/PlayerTurnState.cs`
- Create: `Assets/Scripts/Gameplay/Turn/States/EnemyTurnState.cs`
- Create: `Assets/Scripts/Gameplay/Turn/States/TurnEndState.cs`
- Create: `Assets/Scripts/Gameplay/Turn/States/BattleEndState.cs`

**Interfaces:**
- Consumes: Task 3 的 BattleManager 门面方法；`Utils.StateMachine.IState`；UniTask
- Produces（Task 5 依赖）：
  - `abstract class BattleBaseState : IState { bool IsComplete { get; protected set; } BattleBaseState(BattleManager) }`
  - 6 个具体 State 类，构造函数均为 `(BattleManager bm)`

- [ ] **Step 1: 创建 BattleBaseState.cs**

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;
using Utils.StateMachine;

namespace Gameplay.Turn.States
{
    public abstract class BattleBaseState : IState
    {
        protected readonly BattleManager BM;
        private CancellationTokenSource _cts;

        public bool IsComplete { get; protected set; }

        protected BattleBaseState(BattleManager bm) => BM = bm;

        public virtual void OnEnter()
        {
            IsComplete = false;
            _cts = new CancellationTokenSource();
            ExecuteAsync(_cts.Token).Forget();
        }

        public virtual void OnExit()
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }

        public virtual void OnUpdate() { }
        public virtual void OnFixedUpdate() { }

        protected abstract UniTask ExecuteAsync(CancellationToken ct);
    }
}
```

- [ ] **Step 2: 创建 CombatInitState.cs**

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Gameplay.Turn.States
{
    public class CombatInitState : BattleBaseState
    {
        public CombatInitState(BattleManager bm) : base(bm) { }

        protected override UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.InitializeBattle();
            // 等待外部输入：测试面板「部署完成」→ BM.OnCoresDeployed() → IsComplete = true
            return UniTask.CompletedTask;
        }
    }
}
```

- [ ] **Step 3: 创建 IntentState.cs**

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Gameplay.Turn.States
{
    public class IntentState : BattleBaseState
    {
        public IntentState(BattleManager bm) : base(bm) { }

        protected override async UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.RevealEnemyIntent();
            await UniTask.Delay(1500, cancellationToken: ct);
            IsComplete = true;
        }
    }
}
```

- [ ] **Step 4: 创建 PlayerTurnState.cs**

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Gameplay.Turn.States
{
    public class PlayerTurnState : BattleBaseState
    {
        public PlayerTurnState(BattleManager bm) : base(bm) { }

        protected override UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.StartPlayerTurn();
            // 等待外部输入：玩家点击「回合结束」→ BM.EndPlayerTurn() → IsComplete = true
            return UniTask.CompletedTask;
        }
    }
}
```

- [ ] **Step 5: 创建 EnemyTurnState.cs**

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Gameplay.Turn.States
{
    public class EnemyTurnState : BattleBaseState
    {
        public EnemyTurnState(BattleManager bm) : base(bm) { }

        protected override async UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.ExecuteEnemyTurn();
            // 模拟 AI 行动耗时；AIManager 接入后改为等待其行动序列完成
            await UniTask.Delay(2000, cancellationToken: ct);
            IsComplete = true;
        }
    }
}
```

- [ ] **Step 6: 创建 TurnEndState.cs**

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Gameplay.Turn.States
{
    public class TurnEndState : BattleBaseState
    {
        public TurnEndState(BattleManager bm) : base(bm) { }

        protected override async UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.CleanupTurn();
            // 等待 Ephemeral 叠层淡出动画
            await UniTask.Delay(500, cancellationToken: ct);
            IsComplete = true;
        }
    }
}
```

- [ ] **Step 7: 创建 BattleEndState.cs**

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Gameplay.Turn.States
{
    public class BattleEndState : BattleBaseState
    {
        public BattleEndState(BattleManager bm) : base(bm) { }

        protected override async UniTask ExecuteAsync(CancellationToken ct)
        {
            BM.EndBattle();
            // 结算演出占位
            await UniTask.Delay(2000, cancellationToken: ct);
            // 终止状态：不设 IsComplete，FSM 不再流转
        }
    }
}
```

- [ ] **Step 8: 编译验证**

打开 Unity，等待导入完成，Console 无编译错误。

- [ ] **Step 9: Commit**

```bash
git add Assets/Scripts/Gameplay/Turn/States/
git commit -m "Add BattleBaseState and 6 battle phase states with UniTask flow"
```

---

### Task 5: TurnFSM + TurnManager + 接入 BattleManager

**Files:**
- Create: `Assets/Scripts/Gameplay/Turn/TurnFSM.cs`
- Create: `Assets/Scripts/Gameplay/Turn/TurnManager.cs`
- Modify: `Assets/Scripts/Utils/StateMachine/BaseStateMachine.cs`（新增 CurrentState 属性）
- Modify: `Assets/Scripts/Gameplay/BattleManager.cs`（Awake / Start / Update / OnCoresDeployed / EndPlayerTurn）

**Interfaces:**
- Consumes: Task 4 的 6 个 State；Task 3 的 BattleManager
- Produces（Task 6 依赖）：
  - `class TurnManager { BattleBaseState CurrentState { get; } void StartBattle() void Update() TurnManager(BattleManager) }`
  - `BattleManager.TurnManager { get; }`（Task 6 测试面板经 `BattleManager.Instance` 访问）
  - `BattleManager.EndPlayerTurn()` / `OnCoresDeployed()` 变为可驱动 FSM 的完整实现

- [ ] **Step 1: BaseStateMachine 新增 CurrentState 只读属性**

`Assets/Scripts/Utils/StateMachine/BaseStateMachine.cs`，在 `FixedUpdate()` 方法之后添加：

```csharp
        public IState CurrentState => current?.State;
```

- [ ] **Step 2: 创建 TurnFSM.cs**

```csharp
using Gameplay.Turn.States;
using Utils.StateMachine;

namespace Gameplay.Turn
{
    public class TurnFSM : BaseStateMachine
    {
        private readonly CombatInitState _combatInit;
        private readonly IntentState _intent;
        private readonly PlayerTurnState _playerTurn;
        private readonly EnemyTurnState _enemyTurn;
        private readonly TurnEndState _turnEnd;
        private readonly BattleEndState _battleEnd;

        public TurnFSM(BattleManager bm)
        {
            _combatInit = new CombatInitState(bm);
            _intent = new IntentState(bm);
            _playerTurn = new PlayerTurnState(bm);
            _enemyTurn = new EnemyTurnState(bm);
            _turnEnd = new TurnEndState(bm);
            _battleEnd = new BattleEndState(bm);

            // 主线循环
            At(_combatInit, _intent, new FuncPredicate(() => _combatInit.IsComplete));
            At(_intent, _playerTurn, new FuncPredicate(() => _intent.IsComplete));
            At(_playerTurn, _enemyTurn, new FuncPredicate(() => _playerTurn.IsComplete));
            At(_enemyTurn, _turnEnd, new FuncPredicate(() => _enemyTurn.IsComplete));
            At(_turnEnd, _intent, new FuncPredicate(() => _turnEnd.IsComplete));

            // 全局中断：任一方核心全灭 → BattleEnd
            Any(_battleEnd, new FuncPredicate(() => bm.IsBattleOver));
        }

        public void StartBattle() => SetState(_combatInit);
    }
}
```

- [ ] **Step 3: 创建 TurnManager.cs**

```csharp
using Gameplay.Turn.States;

namespace Gameplay.Turn
{
    public class TurnManager
    {
        private readonly TurnFSM _fsm;
        private bool _battleRunning;

        public BattleBaseState CurrentState => _fsm.CurrentState as BattleBaseState;

        public TurnManager(BattleManager bm)
        {
            _fsm = new TurnFSM(bm);
        }

        public void StartBattle()
        {
            _battleRunning = true;
            _fsm.StartBattle();
        }

        public void Update()
        {
            if (_battleRunning) _fsm.Update();
        }
    }
}
```

- [ ] **Step 4: 接入 BattleManager — 字段与生命周期**

`Assets/Scripts/Gameplay/BattleManager.cs` 中：

添加 using（若尚无）`using Gameplay.Turn;` 与 `using Gameplay.Turn.States;`。

在 `ActionQueue` 属性旁新增：

```csharp
        public TurnManager TurnManager { get; private set; }
```

`Awake()` 改为：

```csharp
        private void Awake()
        {
            Instance = this;
            ActionQueue = new ActionQueue();
            TurnManager = new TurnManager(this);
        }
```

`Start()` 中，在 `BattlefieldModel = view.Model;` 之后添加：

```csharp
            TurnManager.StartBattle();
```

`Update()` 改为：

```csharp
        private void Update()
        {
            TurnManager.Update();
        }
```

- [ ] **Step 5: 接入 BattleManager — 两个状态标记点**

`OnCoresDeployed()` 改为：

```csharp
        public void OnCoresDeployed()
        {
            _coresDeployed = true;
            if (TurnManager.CurrentState is CombatInitState s)
                s.IsComplete = true;
            Debug.Log("[BattleManager] 核心部署完成");
        }
```

`EndPlayerTurn()` 改为：

```csharp
        public void EndPlayerTurn()
        {
            if (TurnManager.CurrentState is PlayerTurnState s)
            {
                s.IsComplete = true;
                Debug.Log("[BattleManager] 玩家回合结束");
            }
            else
            {
                Debug.LogWarning("[BattleManager] 当前不在 PlayerTurn 阶段，忽略回合结束请求");
            }
        }
```

- [ ] **Step 6: 编译验证**

打开 Unity，等待导入完成，Console 无编译错误。

- [ ] **Step 7: Play 流程验证**

Play 模式，Console 应依次出现：
1. `CombatInit: 请部署双方核心后点击「部署完成」`（Start 后立即）
2. 此阶段点击测试面板任何按钮不应推进阶段（除 Task 6 的部署按钮外，当前无入口——预期停在 CombatInit）

- [ ] **Step 8: Commit**

```bash
git add Assets/Scripts/Gameplay/Turn/TurnFSM.cs Assets/Scripts/Gameplay/Turn/TurnManager.cs Assets/Scripts/Utils/StateMachine/BaseStateMachine.cs Assets/Scripts/Gameplay/BattleManager.cs
git commit -m "Add TurnFSM and TurnManager, wire into BattleManager lifecycle"
```

---

### Task 6: 测试面板集成 + 端到端验证

**Files:**
- Modify: `Assets/Scripts/Test/BattleFieldTestInitiator.cs`

**Interfaces:**
- Consumes: `BattleManager.Instance`（`OnCoresDeployed` / `EndPlayerTurn` / `ActionQueue` / `BattlefieldModel`）；Task 2 的三个 Action 构造签名；`BattleFieldView.RefreshNodeOverlay(int)`

- [ ] **Step 1: 添加字段与订阅**

`Assets/Scripts/Test/BattleFieldTestInitiator.cs` 中：

添加 using：`using Gameplay;`、`using Gameplay.Turn;`

在 `_turnPhaseBinding` 同级（文件内无此字段，在 `private int _currentOutlinedGroupId` 处）——在类字段区添加：

```csharp
        private BattleManager _battleManager;
        private string _currentPhaseLabel = "—";
        private EventBinding<TurnPhaseEvent> _turnPhaseBinding;
```

`Awake()` 末尾添加：

```csharp
            _turnPhaseBinding = new EventBinding<TurnPhaseEvent>(OnTurnPhaseChanged);
            EventBus<TurnPhaseEvent>.Subscribe(_turnPhaseBinding);
```

`OnDestroy()` 中添加：

```csharp
            EventBus<TurnPhaseEvent>.Unsubscribe(_turnPhaseBinding);
```

新增 `Start()`：

```csharp
        private void Start()
        {
            _battleManager = FindFirstObjectByType<BattleManager>();
        }

        private void OnTurnPhaseChanged(TurnPhaseEvent e)
        {
            _currentPhaseLabel = e.Phase.ToString();
        }
```

- [ ] **Step 2: 回合系统面板 UI**

在 `DrawOverlayPanel` 的 `// ── Turn / Reset ──` 区块之后（"清零初始化"按钮后）、"── 状态 ──"之前，插入：

```csharp
            GUILayout.Space(10);

            // ── 回合系统 ──
            GUILayout.Label("── 回合系统 ──");
            GUILayout.Label($"当前阶段: {_currentPhaseLabel}");
            GUI.backgroundColor = Color.cyan;
            if (GUILayout.Button("部署完成 → Intent", GUILayout.Height(28)))
                _battleManager?.OnCoresDeployed();
            if (GUILayout.Button("玩家回合结束 → EnemyTurn", GUILayout.Height(28)))
                _battleManager?.EndPlayerTurn();
            GUI.backgroundColor = oldBg;

            GUILayout.Space(10);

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

- [ ] **Step 3: 三个 Enqueue 辅助方法**

在 `#region Turn / Reset` 区域中新增：

```csharp
        private void EnqueueDamageAction()
        {
            if (_battleManager == null || _selectedNodeIds.Count == 0) return;
            int nodeId = _selectedNodeIds.First();
            _battleManager.ActionQueue.Enqueue(
                new DamageAction(_battleManager.BattlefieldModel, nodeId));
            RefreshAfterAction();
            _lastAction = $"DamageAction → 节点 {nodeId}";
        }

        private void EnqueueScanAction()
        {
            if (_battleManager == null || _selectedNodeIds.Count == 0) return;
            _battleManager.ActionQueue.Enqueue(
                new ScanAction(_battleManager.BattlefieldModel,
                    _selectedNodeIds.ToArray(), _selectedOverlayType));
            RefreshAfterAction();
            _lastAction = $"ScanAction → {_selectedNodeIds.Count} 节点";
        }

        private void EnqueueMoveAction()
        {
            if (_battleManager == null || _selectedNodeIds.Count < 2) return;
            var ids = _selectedNodeIds.Take(2).ToArray();
            var from = _battleManager.BattlefieldModel.GetNode(ids[0]);
            if (from.TotalCoreCount == 0) { _lastAction = "起始节点无核心"; return; }
            var core = from.Cores.First();
            _battleManager.ActionQueue.Enqueue(
                new MoveAction(_battleManager.BattlefieldModel, ids[0], ids[1], core.CoreId));
            RefreshAfterAction();
            _lastAction = $"MoveAction → Core#{core.CoreId}";
        }

        private void RefreshAfterAction()
        {
            RefreshAllViews();
            foreach (var nodeView in _battleFieldView.NodeViews)
                _battleFieldView.RefreshNodeOverlay(nodeView.Model.NodeId);
        }
```

- [ ] **Step 4: 替换旧"回合结束"按钮逻辑**

`EndTurn()` 方法改为：

```csharp
        private void EndTurn()
        {
            _battleManager?.EndPlayerTurn();
            _lastAction = "请求回合结束";
        }
```

- [ ] **Step 5: 编译验证**

打开 Unity，等待导入完成，Console 无编译错误。

- [ ] **Step 6: 端到端 Play 验证**

按顺序执行，全部通过才算完成：

1. **启动**：Play → Console 出现 `CombatInit` 日志；面板"当前阶段"显示 `CombatInit`
2. **部署核心**：Core 放置模式，OwnerPlayer 0（玩家）放 3 个 Real 核心，OwnerPlayer 1（敌方）放 3 个 Real 核心（分布在不同节点）
3. **部署完成**：点击"部署完成 → Intent" → 阶段显示 `Intent` → 1.5 秒后自动进入 `PlayerTurn`
4. **PlayerTurn 行动**：Scan 选择模式选中若干节点 → "ScanAction"按钮 → 节点颜色变化（Detected 色）；选中一个节点 → "DamageAction"按钮 → 节点变红（Destroyed）
5. **回合结束**：点击"玩家回合结束 → EnemyTurn" → 阶段显示 `EnemyTurn` → 2 秒后 `TurnEnd`（Ephemeral 叠层淡出）→ 0.5 秒后回到 `Intent`（循环正常）
6. **循环验证**：不点击任何按钮，观察 Intent → PlayerTurn → (点击回合结束) → EnemyTurn → TurnEnd → Intent 完整循环至少 2 轮
7. **胜负中断**：在任意阶段（如 PlayerTurn）用 DamageAction 摧毁敌方全部 3 个 Real 核心所在节点 → 下一帧阶段变为 `BattleEnd`，Console 显示"胜利"；FSM 停止流转
8. **负向用例**：在 CombatInit 阶段点击"玩家回合结束" → Console 出现警告"当前不在 PlayerTurn 阶段"，阶段不变化

- [ ] **Step 7: Commit**

```bash
git add Assets/Scripts/Test/BattleFieldTestInitiator.cs
git commit -m "Add turn system test panel to BattleFieldTestInitiator"
```

---

### Task 7: 架构文档落档

**Files:**
- Create: `Docs/architecture/turn/turn-system-architecture.md`

**Interfaces:**
- Consumes: 本计划实现的全部代码与 `Docs/plan/2026-08-10-turn-system-design.md`

- [ ] **Step 1: 创建架构文档**

按 `Docs/README.md` 命名规范创建 `Docs/architecture/turn/turn-system-architecture.md`，frontmatter 为：

```yaml
---
title: "回合系统架构"
status: approved
last_updated: 2026-08-13
last_published: null
related: ["../../plan/2026-08-10-turn-system-design.md", "../code-module-architecture.html"]
---
```

正文内容：类图（BattleManager / TurnManager / TurnFSM / BattleBaseState / ActionQueue）、6 阶段流转图、门面方法表、与设计文档的差异记录（如有）、待接入系统清单（CardManager 抽牌、AIManager 意图与行动、RelicManager InsertFront）。

- [ ] **Step 2: 更新 Docs/README.md 索引**

运行 `/update-docs` 命令，按提示确认新增文档的索引更新。

- [ ] **Step 3: Commit**

```bash
git add Docs/architecture/turn/turn-system-architecture.md Docs/README.md
git commit -m "Docs: add turn system architecture"
```

---

## Self-Review 记录

- **Spec 覆盖**：设计文档 10 节——总体架构（T3/T5）、BM 门面（T3/T5）、TurnFSM 状态转换（T4/T5）、BattleBaseState（T4）、转换注册（T5）、TurnPhase 枚举（T1）、GameAction 范围（T2）、文件结构（各 Task Files）、数据流（T6 端到端验证）、实现阶段（T1-T7）
- **占位符扫描**：无 TBD；AIManager/CardManager 占位均为 Debug.Log + 注释说明，属有意为之（Global Constraints 已声明）
- **类型一致性**：`ScanAction(BattleFieldModel, int[], OverlayType)` / `DamageAction(BattleFieldModel, int)` / `MoveAction(BattleFieldModel, int, int, int)` 在 T2 定义、T6 使用，签名一致；`BattleBaseState.IsComplete` 在 T4 定义、T5 谓词使用；`TurnPhase.TurnEnd` 在 T1 定义、BattleFieldView 与 T5 使用
- **风险点**：UniTask `Forget()` 对 OperationCanceledException 默认不记录错误日志，`OnExit()` 的 Cancel 不会刷屏；若实际运行出现取消异常日志，在 `BattleBaseState.ExecuteAsync` 调用处补充 catch 即可（暂不预写）
