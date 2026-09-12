---
title: "回合系统架构设计"
status: reviewing
last_updated: 2026-08-10
last_published: null
related: ["Docs/architecture/code-module-architecture.html", "Docs/gdd/systems/05-combat-system.md", "Docs/gdd/core/02-core-rules.md"]
---

## 回合系统架构设计

### 1. 总体架构

```
BattleManager (MonoBehaviour, Battle 作用域根, DI 枢纽 + 门面)
├─ ActionQueue (纯 C#，Battle 作用域共享基础设施)
├─ TurnManager (纯 C#)
│   └─ TurnFSM : BaseStateMachine
│       ├─ CombatInitState     (一次性，部署核心)
│       ├─ IntentState          (循环起点，自动过渡)
│       ├─ PlayerTurnState      (Draw + Play)
│       ├─ EnemyTurnState       (AI 行动)
│       ├─ TurnEndState         (清理)
│       └─ BattleEndState       (Any() 全局中断，终止状态)
├─ CardManager
├─ BattlefieldManager
└─ AIManager
```

**核心关系：**

| 组件 | 类型 | 职责 |
|------|------|------|
| `BattleManager` | MonoBehaviour | Battle 作用域根，DI 枢纽，对外暴露阶段门面方法 |
| `TurnManager` | 纯 C# | 持有 TurnFSM，驱动回合循环 |
| `TurnFSM` | `BaseStateMachine` 子类 | 注册 6 个状态 + 转换，声明主线流和全局中断 |
| `BattleBaseState` | 抽象类，实现 `IState` | UniTask 异步驱动，`IsComplete` 标志，CancelToken 保护 |
| `ActionQueue` | 纯 C# | `Enqueue()` / `InsertFront()`，BattleManager 持有，注入给各系统 |

**决策记录：**

- **ActionQueue 归属 BattleManager 而非 TurnManager。** ActionQueue 是所有效果（Card/AI/Relic）的共享基础设施，与 EventBus 同级属于 L1 工具，但生命周期绑定 Battle 作用域。BattleManager 持有并注入给 CardManager / AIManager。
- **BattleManager 作为门面。** State 不直接访问子系统 API，而是调用 BM 的阶段门面方法（如 `BM.RevealEnemyIntent()`）。业务逻辑集中在 BM 中，State 只关心时序。
- **UniTask 替代协程。** 纯 C# 类中无法使用 `MonoBehaviour.StartCoroutine()`，使用 UniTask + `CancellationToken` 实现异步等待和取消保护。

---

### 2. BattleManager 门面方法

BattleManager 的公共方法即为"战斗流程 API"，每个方法对应 GDD 中的一个阶段操作：

| 方法 | 调用方 | 内部操作 |
|------|--------|---------|
| `StartBattle()` | 外部（开始战斗按钮） | 触发 CombatInit → 初始化战场、等待部署核心 |
| `OnCoresDeployed()` | CombatInitState | 玩家部署完成 → 进入 Intent |
| `RevealEnemyIntent()` | IntentState | AI 锁定决策 → 广播 TurnPhaseEvent(Intent, intentData) |
| `StartPlayerTurn()` | PlayerTurnState | 抽牌 + 子弹、启用出牌输入、广播 TurnPhaseEvent(PlayerTurn) |
| `EndPlayerTurn()` | 外部（回合结束按钮） | 标记 PlayerTurnState.IsComplete = true |
| `ExecuteEnemyTurn()` | EnemyTurnState | AI 执行行动循环 → 通过 ActionQueue 结算 |
| `CleanupTurn()` | TurnEndState | 清 Ephemeral、手牌上限检查、加速终结检查、广播 TurnPhaseEvent(End) |
| `EndBattle(bool isWin)` | BattleEndState | 广播 BattleEndedEvent → 触发结算 → 销毁 Battle 作用域 |

**属性：**
- `IsBattleOver` — 供 `Any()` 转换谓词使用（双方任一方 3 核心全灭）
- `ActionQueue` — 供各系统注入使用

---

### 3. TurnFSM 状态与转换

```
CombatInit ──→ Intent ──→ PlayerTurn ──→ EnemyTurn ──→ TurnEnd
  (一次性)       ↑                                        │
                └────────────────────────────────────────┘
                            (循环)

任意状态 ──(IsBattleOver)──→ BattleEnd (终止)
```

| 状态 | OnEnter 调用 BM 方法 | 转换条件 |
|------|---------------------|---------|
| **CombatInit** | 初始化 25 节点，等待双方部署核心 | 玩家部署完成 (`BM.OnCoresDeployed()`) |
| **Intent** | `BM.RevealEnemyIntent()` → 自动展示 1.5s | `IsComplete = true`（自动） |
| **PlayerTurn** | `BM.StartPlayerTurn()` → 抽牌+子弹，启用输入 | 玩家点"回合结束" (`BM.EndPlayerTurn()`) |
| **EnemyTurn** | `BM.ExecuteEnemyTurn()` → AI 行动序列 | `IsComplete = true`（所有行动完成） |
| **TurnEnd** | `BM.CleanupTurn()` → 清理 + 检查 | `IsComplete = true`（自动） |
| **BattleEnd** | `BM.EndBattle(isWin)` → 结算演出 | 无后续转换（终止状态） |

**Any 全局中断：** `Any(battleEnd, () => BM.IsBattleOver)` — 任意状态下，一方核心全灭即刻进入 BattleEnd。`OnExit()` 中 `_cts.Cancel()` 会取消当前状态的异步流程。

---

### 4. BattleBaseState 设计

```csharp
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

    /// <summary>子类实现本状态的异步流程。完成时设置 IsComplete = true。</summary>
    protected abstract UniTask ExecuteAsync(CancellationToken ct);
}
```

**两种使用模式：**

```csharp
// 自动完成：IntentState — 展示意图后自动过渡
protected override async UniTask ExecuteAsync(CancellationToken ct)
{
    BM.RevealEnemyIntent();
    await UniTask.Delay(1500, cancellationToken: ct);
    IsComplete = true;
}

// 等待外部输入：PlayerTurnState — 等待玩家点击"回合结束"
protected override async UniTask ExecuteAsync(CancellationToken ct)
{
    BM.StartPlayerTurn();
    // 不设 IsComplete，由外部按钮 → BM.EndPlayerTurn() → IsComplete = true 触发
}
```

**Cancel 安全保障：** `Any()` 转换触发时 `OnExit()` → `_cts.Cancel()` → `ExecuteAsync` 中所有 `await` 收到 `OperationCanceledException`，不会继续执行。

---

### 5. TurnFSM 转换注册

```csharp
public class TurnFSM : BaseStateMachine
{
    public TurnFSM(BattleManager bm)
    {
        var combatInit  = new CombatInitState(bm);
        var intent      = new IntentState(bm);
        var playerTurn  = new PlayerTurnState(bm);
        var enemyTurn   = new EnemyTurnState(bm);
        var turnEnd     = new TurnEndState(bm);
        var battleEnd   = new BattleEndState(bm);

        // 主线流程
        At(combatInit, intent,     () => combatInit.IsComplete);
        At(intent,     playerTurn, () => intent.IsComplete);
        At(playerTurn, enemyTurn,  () => playerTurn.IsComplete);
        At(enemyTurn,  turnEnd,    () => enemyTurn.IsComplete);
        At(turnEnd,    intent,     () => turnEnd.IsComplete);    // 循环回 Intent

        // 全局中断
        Any(battleEnd, () => bm.IsBattleOver);

        SetState(combatInit);
    }
}
```

---

### 6. TurnPhase 枚举更新

废弃原有 5 阶段枚举，替换为与 TurnFSM 一致的 6 阶段：

```csharp
public enum TurnPhase
{
    CombatInit,   // 一次性：部署核心
    Intent,       // 循环：AI 揭示意图
    PlayerTurn,   // 循环：抽牌 + 玩家行动
    EnemyTurn,    // 循环：AI 执行行动
    TurnEnd,      // 循环：清理结算
    BattleEnd     // 终止：战斗结束
}
```

**变更：** 原 `Draw` / `Play` 合并为 `PlayerTurn`，新增 `CombatInit` / `BattleEnd`。

---

### 7. GameAction 本期范围

只实现 3 个 Action 类型用于验证流程，`DrawCardAction` 留空骨架：

```csharp
public abstract class GameAction
{
    public abstract bool Validate();
    public abstract void Execute();
}

public class ScanAction : GameAction { /* 侦察指定节点 */ }
public class DamageAction : GameAction { /* 攻击指定节点 */ }
public class MoveAction : GameAction { /* 移动核心 */ }
public class DrawCardAction : GameAction { /* TODO: 待 CardManager 实现后填充 */ }
```

`ActionQueue` 本期实现基本入队/出队/顺序执行，`InsertFront()` 定义接口但暂不实现（遗物系统未就绪）。

---

### 8. 文件结构

```
Assets/Scripts/Gameplay/Turn/
├── TurnManager.cs          // 纯 C#，持有 TurnFSM
├── TurnFSM.cs              // BaseStateMachine 子类，注册转换
├── States/
│   ├── BattleBaseState.cs  // 抽象基类（UniTask + CancellationToken）
│   ├── CombatInitState.cs
│   ├── IntentState.cs
│   ├── PlayerTurnState.cs
│   ├── EnemyTurnState.cs
│   ├── TurnEndState.cs
│   └── BattleEndState.cs
└── GameAction.cs           // GameAction 抽象基类 + ActionQueue + ScanAction/DamageAction/MoveAction/DrawCardAction
```

还需修改的现有文件：
- `Assets/Scripts/Utils/EventBus/Events.cs` — 更新 `TurnPhase` 枚举
- `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs` — 适配新 `TurnPhase` 枚举值（`End` → `TurnEnd`）

---

### 9. 关键数据流：玩家出一张扫描牌

```
CardView 拖拽卡牌至目标
  → CardManager.ValidateCost(card)                     // 校验代价
  → CardManager.TranslateEffect(card, target)           // 翻译为 ScanAction
  → BM.ActionQueue.Enqueue(scanAction)                  // 推入队列
  → ActionQueue.Execute()
      → scanAction.Validate()                           // 校验目标合法
      → scanAction.Execute()                            // 修改 BattlefieldModel
      → EventBus<ScanActionCompletedEvent>.Publish()    // 广播结果
  → BattleFieldView 收到事件 → 更新叠层显示
  → AIManager 收到事件 → 更新概率矩阵
```

---

### 10. 实现阶段

| 阶段 | 内容 | 依赖 |
|------|------|------|
| **Phase 1** | 更新 `TurnPhase` 枚举 + 适配 `BattleFieldView` | 无 |
| **Phase 2** | `BattleBaseState` + `TurnFSM` + `TurnManager` | Phase 1 |
| **Phase 3** | `GameAction` 基类 + `ActionQueue` + 3 个 Action | Phase 2 |
| **Phase 4** | `BattleManager`（门面方法 + DI 装配） | Phase 2, 3 |

---

### 11. 未决事项

- `ScanAction` / `DamageAction` / `MoveAction` 的具体参数结构在代码实现时细化
- `DrawCardAction` 待 CardManager 实现后填充
- `InsertFront()` 待 RelicManager 设计完成后实现
- 加速终结机制（GDD §5.7）在 TurnEndState 中预留调用点
