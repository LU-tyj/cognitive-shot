---
title: 回合系统实现方案
status: reviewing
last_updated: 2026-09-18
last_published: null
related:
  - turn-system-architecture.md
  - ../battlefield/battlefield-architecture.md
  - ../target/target-system-architecture.md
  - ../infrastructure/random-manager-system.md
  - ../../gdd/core/02-core-rules.md
  - ../../gdd/systems/03-battlefield-node-system.md
  - ../../gdd/systems/05-combat-system.md
---

# 回合系统实现方案

**项目：** Cognitive Shot

本文档定义回合制流程的完整实现方案：CombatInit 核心部署、玩家回合结束 UI、敌方回合与 IntentState 占位。回合系统骨架（TurnFSM / TurnManager / 五状态 / BattleManager 门面）已实现，见 `turn-system-architecture.md`；本文档在其基础上给出各缺口的确切接口设计与数据流。

## 1. 范围

| 模块 | 内容 | 状态 |
|------|------|------|
| CombatInit 部署流程 | 敌方 3 核心纯随机放置 + 玩家选择会话放置 3 核心 → 自动进入 Intent | 待实现 |
| 玩家回合结束 UI | `TurnEndButton` 组件（Editor 接线）；点击=广播 `PlayerTurnEndRequestedEvent` | 待实现 |
| 敌方回合 / IntentState | `UniTask.Delay` 占位不变（2s / 1.5s）；移除 `TurnPhaseEvent` 广播（D8） | 待实现 |
| 事件语义化（D8） | 移除 `TurnPhaseEvent`/`TurnPhase` 枚举/`BattleEndedEvent`；新增 `PlayerTurnStartedEvent`/`PlayerTurnEndedEvent`；无订阅者不广播 | 待实现 |

不实现：AIManager（意图生成与行动序列）、正式 BattleScene、弹窗系统（部署取消走随机兜底，见 §2 决策 D4）。

## 2. 设计决策（已确认）

| 编号 | 决策 | 理由 |
|------|------|------|
| D1 | 部署数量参数化：BM 提供 `InitCore(int count)`，本次双方各 3 | 未来精英战 4 核 / BOSS 4-5 核只需改调用点（`CoreCountPerSide` 常量） |
| D2 | 敌方核心随机放置用**纯随机**（`RandomManager.GetPureInt`，不登记 RngSystem、不可重放） | 若可重放，玩家探查到位置后 SL 重开即可精准打击，破坏博弈 |
| D3 | `TargetingReason` 新增 `Deploy` 枚举值 | 部署会话语义独立（无箭头、无 Mask、点选空节点）；两个显示方案纯函数对 Deploy 自然返回 false，TargetSelector 零改动 |
| D4 | 部署会话取消（右键）→ 自动随机分配剩余核心 | GDD §5.1「是否随机分配剩下的核心」弹窗的无弹窗简化版 |
| D5 | 部署编排全部收敛在 `BattleManager` 门面内；`CombatInitState` 保持「订阅 `CoresDeployedEvent` 自完成」模式不变 | 符合 turn-system-architecture.md §2 规则 1/3：State 只调门面方法，门面广播事件，BM 不触碰状态标志 |
| D6 | 玩家核心 `OwnerPlayerId = LocalPlayerId`（Controller 注入），敌方 = `1 - LocalPlayerId` | 与现有 `IsBattleOver` 判定一致（当前场景 LocalPlayerId=0，敌方=1） |
| D7 | BattleFieldController 初始化时机由 BattleManager 驱动：移除 Controller.Awake 自初始化，改为公开 `Initialize()`，由 BM.Start 显式调用后再绑定并 StartBattle | 显式组合根顺序取代「Awake 自初始化 + Start 场景搜索绑定」的隐式顺序依赖；BM 是 Battle 作用域根且与 BattleField 强耦合，初始化链应收敛到一处 |
| D8 | 事件语义化：不广播内部相位状态——移除 `TurnPhaseEvent` 与 `TurnPhase` 枚举（相位由 FSM 状态本身表达），BM 不记录当前相位；对外只广播语义事件 `PlayerTurnStartedEvent`（BM.StartPlayerTurn 发布）与 `PlayerTurnEndedEvent`（PlayerTurnState.OnExit → BM.OnPlayerTurnExited 发布）；无订阅者的事件不广播（`BattleEndedEvent` 当前无订阅者，一并移除） | 事件应携带「发生了什么」而非「内部变量变成了什么」；订阅方（CardManager/EmberManager/TurnEndButton）只关心语义事实，不解析相位枚举；「非 PlayerTurn 无效」由订阅拓扑结构性保证（`PlayerTurnEndRequestedEvent` 仅 PlayerTurnState 监听） |

## 3. CombatInit 部署流程

### 3.1 时序

```
场景加载 → 各组件 Awake（TargetSelector / CardManager 完成单例注册与订阅）
BM.Start（战斗引导唯一入口，见 §3.7）：
  controller.Initialize()                    // Controller 不再自初始化（D7）
  → BattlefieldModel / _context.BattleField / LocalPlayerId 绑定
  → _turnManager.StartBattle()

CombatInitState.OnEnter
  ├─ 订阅 CoresDeployedEvent（回调中 IsComplete = true）
  └─ ExecuteAsync → BM.InitBattle()

BM.InitBattle()
  └─ InitCore(CoreCountPerSide)          // 本次 = 3（仅日志，不广播——D8 无订阅者）
       ├─ PlaceEnemyCores(3)：纯随机取 3 个互异空节点 → Model.PlaceCore ×3
       │     └─ Model.NodesChanged → Controller → NodeView.RefreshVisuals（敌方核心对玩家不可见，见 §3.6）
       └─ RunPlayerDeploymentAsync(3).Forget()
             ├─ 构造 TargetingSessionRequest（CoreDeploymentSource，Reason=Deploy）
             ├─ await TargetSelector.Instance.BeginTargetingAsync(request)
             │     └─ 玩家点选 3 个空节点（高亮点选，右键取消；无箭头无 Mask）
             ├─ 成功 → 按返回的 TargetIds PlaceCore ×3
             ├─ 取消/会话不可用 → 纯随机补足剩余空节点
             └─ BM.OnCoresDeployed()
                   ├─ _coresDeployed = true；EmberManager.Reset()
                   └─ 发布 CoresDeployedEvent
                         ├─ CombatInitState.IsComplete = true → FSM → IntentState
                         └─ CardManager.OnCoresDeployed → InitBattle（回洗 + 洗牌 + 抽初始手牌）
```

### 3.2 BattleManager 变更

```csharp
// Assets/Scripts/Managers/BattleManager.cs
private const int CoreCountPerSide = 3;   // 本次战斗双方核心数（D1 改动入口）
private int _nextCoreId = 1;

public void InitBattle()
{
    InitCore(CoreCountPerSide);   // 不广播——CombatInit 无订阅者（D8）
}

private void InitCore(int count)
{
    PlaceEnemyCores(count);
    RunPlayerDeploymentAsync(count).Forget();
}

private void PlaceEnemyCores(int count)
{
    int enemyId = 1 - LocalPlayerId;
    foreach (var nodeId in PickDistinctEmptyNodes(count))
        BattlefieldModel.PlaceCore(nodeId, new CoreInfo
            { OwnerPlayerId = enemyId, CoreId = _nextCoreId++, IsReal = true });
}

private async UniTask RunPlayerDeploymentAsync(int count)
{
    int placed = 0;
    try
    {
        TargetResult result;
        if (TargetSelector.Instance == null)
            throw new OperationCanceledException();   // 会话不可用 → 走随机兜底
        result = await TargetSelector.Instance.BeginTargetingAsync(new TargetingSessionRequest
        {
            Source = new CoreDeploymentSource(LocalPlayerId, count),
            Reason = TargetingReason.Deploy,
            HasCost = false,
            ArrowOrigin = null,
        });
        foreach (var id in result.TargetIds)
        {
            BattlefieldModel.PlaceCore(id, new CoreInfo
                { OwnerPlayerId = LocalPlayerId, CoreId = _nextCoreId++, IsReal = true });
            placed++;
        }
    }
    catch (OperationCanceledException) { }   // 右键取消 → 随机补足（D4）

    if (placed < count)
        foreach (var nodeId in PickDistinctEmptyNodes(count - placed))
            BattlefieldModel.PlaceCore(nodeId, new CoreInfo
                { OwnerPlayerId = LocalPlayerId, CoreId = _nextCoreId++, IsReal = true });

    OnCoresDeployed();
}

/// <summary>Fisher-Yates 洗牌空节点索引后取前 count 个。纯随机（D2），不可重放。</summary>
private List<int> PickDistinctEmptyNodes(int count)
{
    var pool = new List<int>();
    foreach (var node in BattlefieldModel.NodeModels)
        if (!node.IsDestroyed && !node.HasAnyCore)
            pool.Add(node.NodeId);
    for (int i = pool.Count - 1; i > 0; i--)
    {
        int j = RandomInt(0, i + 1);
        (pool[i], pool[j]) = (pool[j], pool[i]);
    }
    return pool.GetRange(0, count);   // 开局空棋盘 pool.Count=25 ≥ count 恒成立
}

private static int RandomInt(int min, int max)
    => RandomManager.Instance != null
        ? RandomManager.Instance.GetPureInt(min, max)
        : UnityEngine.Random.Range(min, max);
```

门面方法事件发布按 D8 收敛（详见 §4.2）：`StartPlayerTurn` 发布 `PlayerTurnStartedEvent`；`EndPlayerTurn` 纯广播 `PlayerTurnEndRequestedEvent`；新增 `OnPlayerTurnExited`（清理 Ephemeral + 发布 `PlayerTurnEndedEvent`）。`RevealEnemyIntent` / `ExecuteEnemyTurn` / `EndBattle` 不广播（占位阶段无订阅者，仅日志）。

`OnCoresDeployed()` 签名与行为不变（置 `_coresDeployed`、重置 Ember、广播 `CoresDeployedEvent`）。

### 3.3 CoreDeploymentSource / EmptyNodeFilter

**新文件：** `Assets/Scripts/Gameplay/Battle/CoreDeploymentSource.cs`（命名空间 `Gameplay.Battle`）

```csharp
public sealed class CoreDeploymentSource : ITargetSource
{
    public int SourcePlayerId { get; }
    public TargetType TargetType => TargetType.AnyNode;
    public int RequiredCount { get; }
    public ITargetExpander Expander => null;
    public IReadOnlyList<ITargetFilter> Filters { get; }

    public CoreDeploymentSource(int sourcePlayerId, int requiredCount)
    {
        SourcePlayerId = sourcePlayerId;
        RequiredCount = requiredCount;
        Filters = new[] { new EmptyNodeFilter() };
    }
}

/// <summary>仅空节点合法（开局不允许同节点双核心，GDD §3.1）。</summary>
public sealed class EmptyNodeFilter : ITargetFilter
{
    public bool IsValid(int candidateEntityId, IReadOnlyCollection<int> selectedIds)
    {
        var node = BattleManager.Instance?.BattlefieldModel?.GetNode(candidateEntityId);
        return node != null && !node.HasAnyCore;
    }

    public ITargetFilter Clone() => new EmptyNodeFilter();
}
```

选择交互完全复用 TargetSelector：25 个空节点初始全部 `Highlighted`，点选 3 个后自动完成会话。`EmptyNodeFilter` 只依赖 Model 核心状态（与已选集无关），会话期间 ValidIds 不随点选变化，`BattleFieldTargetingAdapter` 的初始高亮集即全程正确。

### 3.4 TargetingReason.Deploy

```csharp
// Assets/Scripts/Gameplay/Target/TargetingReason.cs
public enum TargetingReason
{
    Cost,     // 代价支付选择：高亮手牌合法卡、无箭头、Mask 暗化背景
    Effect,   // 效果目标选择：RequiredCount==1 → 箭头；>1 → 直接点选
    Deploy,   // 核心部署选择：无箭头、无 Mask、点选空节点
}
```

`ShouldShowArrow`（要求 Effect）与 `ShouldEnableMask`（要求 Cost 或 HasCost）对 Deploy 自然返回 false，**TargetSelector 无需任何改动**。取消入口为右键（`TargetSelector.Update` 轮询），无 Mask 时不提供空白点击取消。

### 3.5 取消 / 异常兜底

| 场景 | 处理 |
|------|------|
| 会话中右键 | `OperationCanceledException` → 纯随机补足全部剩余（`PickDistinctEmptyNodes` 排除已占节点，不会堆核） |
| TargetSelector.Instance 为 null / 适配器未注册 | `BeginTargetingAsync` 不可用 → 走同一随机兜底路径 |
| 部署中场景卸载 | 不可达：部署完成前 `IsBattleOver` 恒为 false，战斗不会提前结束；场景卸载仅发生在 BattleEnd 之后 |

### 3.6 CoreId 与视觉

- `CoreId` 由 BM 的 `_nextCoreId` 统一递增分配（敌方 1-3、玩家 4-6），全战斗唯一。
- 玩家核心放置后 `NodesChanged` 事件自动驱动 NodeView 刷新；`NodeView.RefreshVisuals` 仅显示 `_viewingPlayerId` 的真核心，敌方核心天然对玩家隐藏。

### 3.7 BattleFieldController 初始化链（D7）

```csharp
// Assets/Scripts/Gameplay/BattleField/BattleFieldController.cs
// Awake 移除——初始化仅在 BattleManager 显式调用时发生。
public void Initialize()
{
    Model = new BattleFieldModel(_config);

    Model.ScanAreaAdded += OnScanAreaAdded;
    Model.ScanAreasCleared += OnScanAreasCleared;
    Model.NodesChanged += OnNodesChanged;

    _view.Initialize(Model, _localPlayerId);
}

// Assets/Scripts/Managers/BattleManager.cs
private void Start()
{
    var controller = FindFirstObjectByType<BattleFieldController>();
    if (controller == null)
    {
        Debug.LogError("[BattleManager] 场景中未找到 BattleFieldController，战斗无法启动");
        return;
    }

    controller.Initialize();                    // 显式初始化链（D7）
    BattlefieldModel = controller.Model;
    _context.BattleField = controller.Model;
    LocalPlayerId = controller.LocalPlayerId;
    _turnManager.StartBattle();
}
```

**设计要点：**

- **BM 驱动「何时」，Controller 保留「如何」**：Model 创建、Config/View 接线仍在 Controller 内部（BM 不持有 `BattleFieldConfig` 或 View 引用），BM 只决定初始化时机并读取 `Model` / `LocalPlayerId`。
- **调用点在 Start 而非 Awake**：`SceneSingleton` 不懒创建，Awake 阶段（顺序任意）`TargetSelector.Instance` 可能仍为 null；若在 BM.Awake 内就 StartBattle，部署会话会命中「会话不可用 → 随机兜底」而静默退化。Start 保证所有 Awake 已完成。
- **显式失败**：BM 缺失时战场不再初始化（LogError），优于现状「战场渲染完成但战斗永不开始」的静默失效。

## 4. 玩家回合结束 UI

### 4.1 TurnEndButton

**新文件：** `Assets/Scripts/Gameplay/Battle/Turn/TurnEndButton.cs`（命名空间 `Gameplay.Battle.Turn`）

```csharp
public class TurnEndButton : MonoBehaviour
{
    [SerializeField] private Button _button;
    private EventBinding<PlayerTurnStartedEvent> _onStarted;
    private EventBinding<PlayerTurnEndedEvent> _onEnded;

    private void Awake()
    {
        if (_button == null) _button = GetComponent<Button>();
        _button.interactable = false;   // 战斗恒从 CombatInit 启动，初始非玩家回合恒正确
    }

    private void OnEnable()
    {
        _onStarted = new EventBinding<PlayerTurnStartedEvent>(_ => _button.interactable = true);
        _onEnded = new EventBinding<PlayerTurnEndedEvent>(_ => _button.interactable = false);
        EventBus<PlayerTurnStartedEvent>.Subscribe(_onStarted);
        EventBus<PlayerTurnEndedEvent>.Subscribe(_onEnded);
        _button.onClick.AddListener(OnClicked);
    }

    private void OnDisable()
    {
        EventBus<PlayerTurnStartedEvent>.Unsubscribe(_onStarted);
        EventBus<PlayerTurnEndedEvent>.Unsubscribe(_onEnded);
        _button.onClick.RemoveListener(OnClicked);
    }

    private void OnClicked() => BattleManager.Instance?.EndPlayerTurn();
}
```

**设计要点：**

- **只在自己的回合可点击**：订阅 `PlayerTurnStartedEvent` / `PlayerTurnEndedEvent` 控制 `interactable`；`Awake` 初始 `false` 恒正确（战斗从 CombatInit 启动，非玩家回合）。若组件恰在玩家回合中途才启用，需等下一次回合开始事件才恢复可点——本按钮常驻场景，不构成实际风险。
- **事件驱动完成**：点击只调 `BM.EndPlayerTurn()`，由 BM 广播 `PlayerTurnEndRequestedEvent`，`PlayerTurnState` 自完成——维持既有请求事件模式，BM 不触碰状态标志。

### 4.2 回合结束事件链（D8）

```csharp
// BM：纯广播。非 PlayerTurn 时该事件无监听者，天然无操作
public void EndPlayerTurn()
{
    EventBus<PlayerTurnEndRequestedEvent>.Publish(new PlayerTurnEndRequestedEvent());
    Debug.Log("[BattleManager] 玩家回合结束请求已广播");
}

/// <summary>玩家回合出口（PlayerTurnState.OnExit 调用）：清理回合级 Ephemeral + 广播回合结束事实。</summary>
public void OnPlayerTurnExited()
{
    BattlefieldModel?.ClearEphemeralAreas();
    EventBus<PlayerTurnEndedEvent>.Publish(new PlayerTurnEndedEvent());
}
```

```csharp
// PlayerTurnState（Modify）
public override void OnExit()
{
    BM.OnPlayerTurnExited();
    EventBus<PlayerTurnEndRequestedEvent>.Unsubscribe(_binding);
    base.OnExit();
}
```

无相位守卫：`PlayerTurnEndRequestedEvent` 仅 PlayerTurnState 订阅，非 PlayerTurn 广播即无操作——守卫由订阅拓扑结构性保证，BM 无需记录相位。`ClearEphemeralAreas` 与 `PlayerTurnEndedEvent` 的发布点收敛到 PlayerTurnState.OnExit：状态出口 = 玩家回合真正结束的唯一时刻（正常结束与战斗中断退出均覆盖），Ephemeral 清理、余烬取回窗口关闭、按钮禁用都不会发生在错误时机。

### 4.3 Editor 接线步骤（手动完成）

1. 在 Canvas 下创建 Button，文本改为「回合结束」。
2. 为该 Button 添加 `TurnEndButton` 组件；`_button` 字段留空则自动 `GetComponent<Button>()`，也可手动拖入。
3. 无需在 Button 的 onClick 列表配置任何 UnityEvent——脚本在 OnEnable 自行订阅。
4. Play 验证：CombatInit / Intent / EnemyTurn 阶段按钮灰色不可点，PlayerTurn 阶段恢复可点。

## 5. 敌方回合与 IntentState 占位

延时占位行为不变，仅按 D8 移除事件广播：`RevealEnemyIntent()` / `ExecuteEnemyTurn()` 删除 `TurnPhaseEvent` 发布行、保留占位日志（Intent / EnemyTurn 阶段无订阅者，不广播）。

| 状态 | 行为 | 完成条件 |
|------|------|---------|
| IntentState | `BM.RevealEnemyIntent()`（占位日志）→ `UniTask.Delay(1500, ct)` | 延时结束 |
| EnemyTurnState | `BM.ExecuteEnemyTurn()`（占位日志）→ `UniTask.Delay(2000, ct)` | 延时结束 |

AIManager 接入后替换点：`RevealEnemyIntent()` 内锁定意图并暴露显示；`ExecuteEnemyTurn()` 内生成行动序列（见 turn-system-architecture.md §8）。

## 6. 完整数据流总览

```
CombatInit ──(部署会话 + CoresDeployedEvent)──▶ Intent ──(1.5s 自动)──▶ PlayerTurn
     ▲                                              ▲  │（回合结束按钮 → EndPlayerTurn 广播 → PlayerTurnState 自完成）
     │                                              │  ▼
     └─────────────────────────── EnemyTurn ◀───────┘
                                (2s 自动，循环回 Intent)

   任意状态 ──(IsBattleOver，部署后生效)──▶ BattleEnd（终止）
```

事件链（本次实现涉及）：

| 事件 | 发布方 | 订阅方 |
|------|--------|--------|
| `CoresDeployedEvent` | `BM.OnCoresDeployed()` | CombatInitState（自完成）、CardManager（回洗+洗牌+初始手牌） |
| `PlayerTurnStartedEvent` | `BM.StartPlayerTurn()` | CardManager（抽牌+子弹）、EmberManager（开启余烬取回窗口）、TurnEndButton（启用） |
| `PlayerTurnEndRequestedEvent` | `BM.EndPlayerTurn()` | PlayerTurnState（自完成） |
| `PlayerTurnEndedEvent` | `BM.OnPlayerTurnExited()`（PlayerTurnState.OnExit 调用） | EmberManager（关闭取回窗口）、TurnEndButton（禁用） |

## 7. 文件清单

| Action | File | 变更 |
|--------|------|------|
| **New** | `Assets/Scripts/Gameplay/Battle/CoreDeploymentSource.cs` | CoreDeploymentSource + EmptyNodeFilter |
| **New** | `Assets/Scripts/Gameplay/Battle/Turn/TurnEndButton.cs` | 回合结束按钮组件（订阅 PlayerTurnStarted/EndedEvent） |
| **Modify** | `Assets/Scripts/Managers/BattleManager.cs` | InitBattle 编排、InitCore/PlaceEnemyCores/RunPlayerDeploymentAsync/PickDistinctEmptyNodes、门面事件按 D8 收敛（StartPlayerTurn/EndPlayerTurn/OnPlayerTurnExited）、_nextCoreId、Start 显式初始化链（D7） |
| **Modify** | `Assets/Scripts/Gameplay/BattleField/BattleFieldController.cs` | Awake 自初始化移除，改为公开 `Initialize()`（D7） |
| **Modify** | `Assets/Scripts/Gameplay/Target/TargetingReason.cs` | 新增 Deploy 枚举值 |
| **Modify** | `Assets/Scripts/Utils/EventBus/Events.cs` | 移除 `TurnPhaseEvent`、`BattleEndedEvent`；新增 `PlayerTurnStartedEvent`、`PlayerTurnEndedEvent`（D8） |
| **Modify** | `Assets/Scripts/Gameplay/Battle/Turn/TurnManager.cs` | 移除 `TurnPhase` 枚举（D8，仅事件使用过） |
| **Modify** | `Assets/Scripts/Gameplay/Battle/Turn/States/PlayerTurnState.cs` | OnExit 增加 `BM.OnPlayerTurnExited()`（D8） |
| **Modify** | `Assets/Scripts/Managers/CardManager.cs` | 订阅 `TurnPhaseEvent` → `PlayerTurnStartedEvent`（回调无需相位判断） |
| **Modify** | `Assets/Scripts/Gameplay/Battle/EmberManager.cs` | 订阅 `TurnPhaseEvent` → `PlayerTurnStartedEvent`/`PlayerTurnEndedEvent`（取回窗口开合） |
| **Modify** | `Assets/Scripts/Test/BattleFieldTestInitiator.cs` | 移除「部署完成 → Intent」按钮（部署已自动化）；阶段显示改订阅语义事件；OnGUI 增加 Model null 守卫 |
| — | 其余 `States/*` | 无改动（CombatInitState 保持事件等待模式） |

## 8. 测试面板调整（BattleFieldTestInitiator）

- **移除**「部署完成 → Intent」按钮及其 `BM.OnCoresDeployed()` 调用——部署流程由 CombatInit 自动驱动，手动调用会与真实流程冲突（重复部署 / 提前置 `_coresDeployed`）。
- **保留**「玩家回合结束 → EnemyTurn」按钮——真实按钮接线前的调试备胎。非 PlayerTurn 点击为无操作（`PlayerTurnEndRequestedEvent` 仅 PlayerTurnState 监听，D8）。
- **阶段显示改语义事件**：`TurnPhaseEvent` 移除后，「当前阶段」标签改由 `PlayerTurnStartedEvent`（显示「玩家回合」）/ `PlayerTurnEndedEvent`（显示「非玩家回合」）驱动；Intent / EnemyTurn 的区分经 Console 占位日志观察。
- **保留** Core 放置模式（调试用）。注意其 `_nextCoreId` 与 BM 计数器相互独立，两者放置的核心 CoreId 可能重复，仅影响 MoveCore/RemoveCore 类调试操作；「清零初始化」（`ResetAll`）不清 BM 的 `_coresDeployed` 与计数器，中途清零后流程不可预期——均为调试工具的已知边界。
- **OnGUI 增加 Model null 守卫**：D7 后 `Controller.Model` 在 BM.Start 之前为 null，`OnGUI` 开头改为 `if (_battleFieldController == null || _battleFieldView == null || _battleFieldController.Model == null) return;`。

## 9. 验收清单（Play 手动验证）

1. **启动**：Console 出现 CombatInit 日志；测试面板 Total Cores = 3（敌方核心已放置）；棋盘无可见图标（敌方核心对玩家隐藏）。
2. **初始化链负向（D7）**：临时移除场景中的 BattleFieldController 组件 → Play → Console 出现「未找到 BattleFieldController」LogError，且棋盘不初始化（显式失败）；恢复组件。
3. **部署会话**：全部 25 个空节点高亮；点选第 1、2 个节点保持高亮可继续选；第 3 个点击后会话结束，3 个己方核心图标出现在对应节点。
4. **流转**：阶段自动进入 Intent（1.5s）→ PlayerTurn；CardManager 日志出现抽牌 + 子弹；回合结束按钮变为可点。
5. **回合循环**：点击回合结束 → EnemyTurn（2s）→ Intent → PlayerTurn，完整循环 ≥ 2 轮；非 PlayerTurn 阶段按钮不可点。
6. **取消兜底**：重新 Play，部署会话中右键 → 3 个核心自动随机放置 → 流程正常进入 Intent。
7. **守卫负向（D8）**：EnemyTurn 阶段经测试面板点击「玩家回合结束」→ 阶段不变，Ephemeral 叠层不被清除（事件无监听者即无操作）。
8. **事件收敛（D8）**：Intent / EnemyTurn 阶段 Console 无事件广播（仅占位日志）；测试面板阶段标签在玩家回合显示「玩家回合」、回合结束按钮随之开合。
9. **胜负中断**：测试面板摧毁敌方 3 个真核心所在节点 → 阶段变 BattleEnd，Console 显示胜负；FSM 停止流转。
10. **回归**：玩家回合内出牌（扫描/攻击）与 Ephemeral 回合结束清除链路不回归（既有功能）。

## 10. 实施后同步事项

- 更新 `turn-system-architecture.md`：CombatInit 部署流程、门面方法表（InitBattle/InitCore/EndPlayerTurn 纯广播/OnPlayerTurnExited）、事件表（`TurnPhaseEvent`/`BattleEndedEvent` 移除 → `PlayerTurnStartedEvent`/`PlayerTurnEndedEvent`）、§8 待接入清单（移除「测试面板部署按钮」类描述）。
- 更新 `battlefield-architecture.md` §10.3 / §10.7：BattleFieldController 由「模块自包含初始化（Awake）」改为「初始化时机由 BattleManager 驱动」（D7），与本文档 §3.7 保持一致。
- 运行 `/update-docs` 刷新 Docs/README.md 索引。
- 本文档中的 `InitCore(int count)` 已为精英/BOSS 战预留参数化入口；后续每侧核心数不同时再拆分签名。

## 11. 边界条件汇总

| 场景 | 行为 |
|------|------|
| 部署会话取消 / TargetSelector 缺失 / 适配器未注册 | 纯随机补足，流程不阻塞（D4） |
| 回合结束按钮在非 PlayerTurn 被点击 | UI 层 `interactable=false` + 事件无监听者（`PlayerTurnEndRequestedEvent` 仅 PlayerTurnState 订阅）双保险（D8） |
| 牌库为空时 PlayerTurn 抽牌 | 既有链路：`DrawFailedEvent`（加速终结为后续任务） |
| 战斗结束判定 | `IsBattleOver` 含 `_coresDeployed` 守卫，部署完成前不误判 |
| 玩家回合中战斗结束（胜负判定中断） | PlayerTurnState.OnExit 照常执行：Ephemeral 清理 + `PlayerTurnEndedEvent`（按钮禁用、余烬取回窗口关闭） |
| BattleManager 未在场景/未接线 | `Start` 中 LogError，战场不初始化、不启动战斗（显式失败，D7） |
