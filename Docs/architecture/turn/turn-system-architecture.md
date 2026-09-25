---
title: 回合系统架构
status: approved
last_updated: 2026-08-19
last_published: null
related:
  - Docs/plan/2026-08-10-turn-system-design.md
  - Docs/plan/2026-08-13-turn-system-implementation.md
  - Docs/architecture/battlefield/battlefield-architecture.md
  - Docs/architecture/infrastructure/event-bus-system.md
---

# 回合系统架构

**项目：** Cognitive Shot
**版本：** v1.1

## 1. 总体架构

回合系统采用「门面 + FSM」分层：所有子系统调用都汇聚到 `BattleManager`（门面），状态机只负责阶段流转与广播，不直接访问任何子系统。

```
GameManager（场景根，未实现）
        │
        ▼
BattleManager（MonoBehaviour，Battle 作用域根，单例）
  ├─ ActionQueue        （共享效果顺序执行器）
  ├─ BattlefieldModel   （引用自 BattleFieldController.Model）
  └─ TurnManager（纯 C#，私有）
        │
        ▼
     TurnFSM : BaseStateMachine
        ├─ CombatInitState   （一次性：等待双方部署核心）
        ├─ IntentState       （1.5s：AI 意图揭示，自动过渡）
        ├─ PlayerTurnState   （等待「回合结束」请求事件）
        ├─ EnemyTurnState    （广播敌方行动阶段，等待行动队列排空）
        └─ BattleEndState    （终止状态：不设 IsComplete）
```

### 1.1 属性可见性

| 属性 | 可见性 | 理由 |
|------|--------|------|
| `ActionQueue` | public | 唯一允许跨系统直接调用的入口（§2 规则 4），CardManager / EnemyController 经它入队效果 |
| `BattlefieldModel` | public get | 胜负判定 + 注入 GameAction；**外部只读——写操作只经 BM 门面或 ActionQueue** |
| `TurnManager` | private | 无外部消费者：BM 仅在 Start/Update 驱动其生命周期；阶段显示走 `TurnPhaseEvent` 订阅 |

## 2. 数据流规则

1. **State → 门面**：状态只调用 `BM.XXX()` 门面方法，不持有任何子系统引用（唯一的 `BattleManager BM` 引用由 `BattleBaseState` 提供）。
2. **门面 → 外部**：门面方法通过 EventBus 广播阶段事件；子系统（CardManager / EnemyController）订阅后响应。
3. **外部 → FSM（请求事件模式）**：外部输入（按钮 / 部署完成）调用门面方法，门面广播请求事件（`CoresDeployedEvent` / `PlayerTurnEndRequestedEvent`）。等待外部输入的 State 在 `OnEnter` 订阅、`OnExit` 退订，回调中自设 `IsComplete = true`；FSM 在 `Update()` 中评估 `FuncPredicate` 完成流转。**门面不得触碰状态的 `IsComplete` 标志**——依赖方向严格为 FSM → BM 单向。
4. **例外**：`BattleManager.ActionQueue.Enqueue(GameAction)` 是唯一允许跨系统直接调用的入口（效果顺序执行）。
5. **Model 写入口**：`BattleFieldModel` 的写操作只发生在 BM 门面方法和 ActionQueue 中的 GameAction 内；Model 变更通过自身 C# 事件驱动 View 同步（见 battlefield-architecture.md）。

## 3. 五阶段流转

```
CombatInit ──(部署完成)──▶ Intent ──(1.5s 自动)──▶ PlayerTurn
     ▲                                              │（玩家回合结束）
     │                                              ▼
     └─────────────────────────── EnemyTurn ◀───────┘
                          (行动队列排空自动，循环回 Intent)

   任意状态 ──(双方任一真实核心全灭)──▶ BattleEnd（终止）
```

| 阶段 | 进入时执行 | 完成条件 | 持续时间 |
|------|-----------|---------|---------|
| CombatInit | `InitBattle()` | 收到 `CoresDeployedEvent` | 等待外部 |
| Intent | `RevealEnemyIntent()` | 延时结束 | 1.5s |
| PlayerTurn | `StartPlayerTurn()` | 收到 `PlayerTurnEndRequestedEvent` | 等待外部 |
| EnemyTurn | `ExecuteEnemyTurn(ct)` | 行动队列排空 | 敌方行动序列时长 |
| BattleEnd | `EndBattle()` | 不流转（终止） | 2s 结算演出 |

### 3.1 回合边界职责（原 TurnEndState 职责的重新分配）

TurnEndState 已移除：其唯一剩余工作是 0.5s 动画等待，而 Ephemeral 淡出是 DOTween 异步动画，可与 EnemyTurn 并行，无需状态机专门等待。GDD §5.1 的「回合结束」职责本就定义在 Play / Enemy Turn 阶段内部。

| 职责 | 归属 | 时机 |
|------|------|------|
| 清除 Ephemeral 扫描约束 | `BM.EndPlayerTurn()`（写 Model → Model 事件 → View 淡出） | 玩家回合结束 |
| 子弹跨回合积攒 | 无需回合边界处理——子弹是一张普通卡牌，回合结束不清零（GDD §2.4.1 [v2.10 修订]） | — |
| 手牌上限 / 牌库耗尽检查 | `BM.StartPlayerTurn()`（抽牌时机；加速终结 §5.7） | 下回合开始 |
| 敌方临时效果清除 | EnemyTurn 完成边界（接入点） | 敌方回合结束 |
| 胜负判定 | `Any()` 全局中断，每帧评估 | 不受影响 |

## 4. BattleManager 门面方法

| 方法 | 职责 | 广播 |
|------|------|------|
| `InitBattle()` | 放置敌方核心 + 重建 ProbabilityManager + 启动玩家部署 | —（CombatInitState 同步调用） |
| `OnCoresDeployed()` | 记录 `_coresDeployed`（供 `IsBattleOver` 判定）+ 重置 Ember | `CoresDeployedEvent` |
| `RevealEnemyIntent()` | 广播意图阶段事件（EnemyController 揭示并锁定意图） | `EnemyIntentPhaseEvent` |
| `StartPlayerTurn()` | 广播玩家回合开始（CardManager 订阅抽牌） | `PlayerTurnStartedEvent` |
| `EndPlayerTurn()` | 广播回合结束请求 | `PlayerTurnEndRequestedEvent` |
| `OnPlayerTurnExited()` | 清除 Ephemeral（写 Model）+ 广播回合结束事实 | `PlayerTurnEndedEvent` |
| `ExecuteEnemyTurn(ct)` | 广播敌方行动阶段事件 + 等待行动队列排空 | `EnemyTurnPhaseEvent` |
| `EndBattle()` | 胜负结算日志 | —（占位） |

`IsBattleOver`：`_coresDeployed && (玩家真实核心 == 0 || 敌方真实核心 == 0)`，由 TurnFSM 的 `Any()` 全局中断每帧评估。

## 5. GameAction / ActionQueue

- `GameAction` 抽象基类：`Validate()` + `Execute()`，纯 C#、同步执行、无动画。
- `ActionQueue`：`Enqueue()` 即时执行（带 `_isExecuting` 重入保护）；`InsertFront()` 占位（Relic 插入需求，仅警告）。
- 本期实现：`ScanAction` / `DamageAction` / `MoveAction`（供测试面板验证）。
- `DrawCardAction`：方法为空（`Validate() => false`），待 CardManager 接入。

## 6. 状态实现模式（UniTask）

每个状态继承 `BattleBaseState`：

- `OnEnter`：重置 `IsComplete = false`，启动 `ExecuteAsync(_cts.Token).Forget()`。
- `OnExit`：`_cts.Cancel()` + `Dispose()`，取消未完成的异步流程。
- `ExecuteAsync`：执行门面调用 + `await UniTask.Delay(..., cancellationToken: ct)`，最后置 `IsComplete = true`（BattleEndState 除外）。

**自动完成与请求事件两种模式：**

```csharp
// 自动完成：IntentState — 展示意图后自动过渡
protected override async UniTask ExecuteAsync(CancellationToken ct)
{
    BM.RevealEnemyIntent();
    await UniTask.Delay(1500, cancellationToken: ct);
    IsComplete = true;
}

// 请求事件：PlayerTurnState — 订阅门面广播的请求事件，回调中自完成
private EventBinding<PlayerTurnEndRequestedEvent> _binding;

public override void OnEnter()
{
    _binding = new EventBinding<PlayerTurnEndRequestedEvent>(_ => IsComplete = true);
    EventBus<PlayerTurnEndRequestedEvent>.Subscribe(_binding);
    base.OnEnter();  // 启动 ExecuteAsync
}

public override void OnExit()
{
    EventBus<PlayerTurnEndRequestedEvent>.Unsubscribe(_binding);
    base.OnExit();
}
```

CombatInitState 同模式订阅 `CoresDeployedEvent`。状态实例跨循环复用，每次 OnEnter 重新订阅、OnExit 退订。

## 7. 测试脚手架（临时）

- `BattleManagerBootstrap`：`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` 在场景无 BattleManager 时自动创建，正式 BattleScene 预放置后删除。
- `BattleFieldTestInitiator` OnGUI 面板：阶段显示、部署/回合结束按钮、三个 Action 测试按钮（走 `ActionQueue.Enqueue`）。

## 8. 待接入系统清单

| 系统 | 接入点 | 状态 |
|------|--------|------|
| CardManager | `StartPlayerTurn()` 内抽牌 + 子弹加入手牌 + 手牌上限检查；`EndPlayerTurn()` 内**不**清子弹（跨回合积攒，GDD §2.4.1 [v2.10 修订]） | 未实现 |
| EnemyController | `RevealEnemyIntent()` 揭示并锁定意图；`ExecuteEnemyTurn()` 生成行动序列入队（敌方临时扫描经玩家回合出口的 `ClearEphemeralAreas` 统一清除） | 已实现（见 enemy-ai-system-architecture.md） |
| RelicManager | `ActionQueue.InsertFront()` 实际实现 | 未实现 |
| 正式 BattleScene | 预放置 BattleManager，移除 Bootstrap | 未实现 |

## 9. 与设计文档的差异

| 差异点 | 设计文档 | 实际实现 |
|--------|---------|---------|
| TurnPhase 枚举位置 | `Utils/EventBus/Events.cs` 原位 | `TurnManager.cs` 内（用户指示，Events.cs 全限定引用） |
| 状态数量 | 6 状态（含 TurnEndState） | 5 状态（TurnEndState 移除，职责分配到回合边界，见 §3.1） |
| 外部完成机制 | BM 置 `CurrentState.IsComplete = true` | 请求事件模式：BM 广播 `CoresDeployedEvent` / `PlayerTurnEndRequestedEvent`，State 自完成（用户指示，BM 不碰状态标志） |
| ActionQueue 归属 | TurnManager | BattleManager（用户指示） |
| Intent 转换条件 | GDD：玩家确认 | 实现：1.5s 自动过渡（未决，待 GDD 对齐） |
| Draw / Play 阶段 | GDD：独立两阶段 | 实现：合并为 PlayerTurn（子步骤保留在 GDD §5.1） |
