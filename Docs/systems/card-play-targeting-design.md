# 卡牌打出与目标选择系统规格文档

**项目：** Cognitive Shot
**版本：** v2.0（架构重构）
**状态：** Draft
**最后更新：** 2026-06-11

---

## 1. 概述

本文档定义卡牌从手牌打出到效果执行的完整流程。V2 对 V1 进行了架构重构，解决三个核心问题：

| # | 问题 | 根因 | 解决 |
|---|------|------|------|
| 1 | ChoosingState 管了射线检测+目标验证+箭头控制 | CardView 越界做了逻辑层的事 | ChoosingState 仅管自身视觉，选目标委托 TargetSelector |
| 2 | TargetResult 写死 NodeIds/CoreIds，INodeTarget 限定节点 | 数据层与实体类型耦合 | ITarget + ITargetSource 双接口抽象 |
| 3 | HandManager 集手牌管理+出牌调度于一身 | 一个类四个职责 | 拆为 HandManager（手牌生命周期）+ CardPlayer（出牌调度） |

核心原则：
- **CardView 是"操作转请求"的翻译层**，不做裁决
- **TargetSelector 独立于发起者**，卡牌/英雄技能/被动触发都可以用
- **全 EventBus 通信**，组件间无直接依赖

---

## 2. 核心抽象

### 2.1 ITargetSource — 谁想选目标

```csharp
public interface ITargetSource
{
    int SourcePlayerId { get; }
    TargetType TargetType { get; }
    int RequiredCount { get; }
    IEnumerable<ITargetFilter> ExtraFilters { get; }  // 可空
}
```

### 2.2 ITarget — 谁可以被选

```csharp
public interface ITarget
{
    int EntityId { get; }
    int OwnerPlayerId { get; }
    bool IsImmune { get; }
    bool IsStealth { get; }
    TargetView View { get; }  // 纯视觉句柄
}
```

### 2.3 ITargetFilter — 过滤规则（纯函数，可组合）

```csharp
public interface ITargetFilter
{
    bool Allows(ITarget target);
}
```

### 2.4 TargetResult

```csharp
public record TargetResult(ITargetSource Source, IReadOnlyList<ITarget> Targets);
```

### 2.5 TargetType — 描述关系，不绑定实体

```csharp
public enum TargetType
{
    None,
    EnemyNode,
    FriendlyNode,
    AnyNode,
    EnemyCore,
    SelfCore,
    AnyCore,
    // 以下为未来扩展预留
    CardInHand,
    CardOnField,
}
```

---

## 3. 组件职责

### 3.1 总览

```
CardPlayer (出牌调度，L3)
  └─ 手牌出牌的唯一调度入口

TargetSelector (目标选择中心，L3)
  └─ 管理一次选目标会话的全部状态，不关心发起者是谁

TargetView (挂在可被选中的 GO 上，L6)
  └─ 接收 Pointer 事件上报，响应高亮指令

BackgroundClickHandler (场景背景，L6)
  └─ 背景区域被点击时上报

TargetingFilter (纯函数)
  └─ 给定 source + allTargets，返回合法目标列表

HandManager (手牌生命周期，L3)
  └─ AddCard / RemoveCard / 管理 CardView 创建与回收

CardViewPool (对象池)
  └─ CardView 的 Get / Release / 预实例化

ChoosingState (CardView FSM 状态)
  └─ 仅卡牌自身视觉：微浮 + 放大。不做任何目标选择逻辑

BezierArrows (单例，L6)
  └─ 纯视觉：显示/隐藏/跟随鼠标的箭头
```

### 3.2 各组件详情

**TargetSelector** — 选目标会话状态管理：
- 订阅 `BeginTargeting` / `TargetHovered` / `TargetExited` / `TargetClicked` / `BackgroundClicked` 事件
- `BeginTargeting(source, allTargets)` → 算合法目标 → 发布高亮
- 管理 hover/selected 状态，选满后发布 `TargetConfirmed`
- `Cancel()` → 清理高亮 + 箭头 → 发布 `TargetCancelled`
- 不依赖 CardView / ChoosingState / CardPlayer

**TargetView** — 被选实体的视图：
- 上报：`IPointerEnter/Exit/Click` → 发布 `TargetHovered` / `TargetExited` / `TargetClicked` 事件
- 响应：订阅 `HighlightTarget` / `ClearAllHighlights`，调用 `SetHighlight(HighlightState)`
- 不做任何决策

**BackgroundClickHandler** — 背景拦截：
- 场景中透明 BoxCollider（Background 层），挂在战场/空白区域
- `IPointerClickHandler` → 发布 `BackgroundClicked` 事件
- TargetSelector 收到后调 `Cancel()`

**CardPlayer** — 手牌出牌调度：
- 订阅 `EnterTargetMode` → 发 `BeginTargeting` 事件（或直接调 TargetSelector）
- 订阅 `TargetConfirmed` → `ExecuteCard(source, targets)`
- 订阅 `CardUseAnimationFinished` → `HandManager.RemoveCard` → `CardViewPool.Release`
- 订阅 `TargetCancelled` → 不做额外处理（CardView 自己退 Idle）
- 无目标牌：直接 `ExecuteCard`

**HandManager** — 仅手牌生命周期：
- `AddCard(model)` → 从 CardViewPool 取出 CardView → 绑定 model → HandView.AddCard → 重排
- `RemoveCard(model)` → HandView.RemoveCard → 重排（CardView 回收由 CardPlayer 在动画结束后触发）
- 发 `HandChanged`
- 不管打牌验证、目标选择、效果执行
- 持有 `CardViewPool` 实例

**CardViewPool** — 对象池：

```csharp
public class CardViewPool
{
    private readonly Queue<CardView> _pool = new();
    private readonly CardView _prefab;
    private readonly Transform _parent;

    public CardViewPool(CardView prefab, int initialCapacity, Transform parent)
    {
        _prefab = prefab;
        _parent = parent;
        for (int i = 0; i < initialCapacity; i++)
            CreateNew().Release();
    }

    public CardView Get(CardModel model)
    {
        var view = _pool.Count > 0 ? _pool.Dequeue() : CreateNew();
        view.gameObject.SetActive(true);
        view.Initialize(model);
        return view;
    }

    public void Release(CardView view)
    {
        view.Reset();
        view.gameObject.SetActive(false);
        _pool.Enqueue(view);
    }

    private CardView CreateNew()
    {
        var view = Object.Instantiate(_prefab, _parent);
        view.gameObject.SetActive(false);
        return view;
    }
}
```

**ChoosingState** — 仅卡牌自身视觉，对池无感知：
- `OnEnter`：`Owner.SetChoosing()`（微浮+放大）+ 发 `EnterTargetMode`
- `OnUpdate`：空
- `OnExit`：`Owner.ClearChoosing()` + 发 `ExitTargetMode`
- 不做射线检测，不调 BezierArrows，不调 TargetSelector

**CardView** — 池生命周期 + FSM 标志位：

```csharp
// ═══ 标志位 ═══

// ②组（外部 / Initialize 写入）——
public ITargetSource TargetSource { get; set; }
public bool RequiresTarget { get; set; }

// ③组（状态回调 / EventBus 订阅写入）——
public bool ChooseCancelled { get; set; }   // TargetCancelled 事件 → true
public bool CardUsed { get; set; }          // TargetConfirmed 事件 → true

// ═══ 池生命周期 ═══

public void Initialize(CardModel model)
{
    TargetSource = model.AsTargetSource();
    RequiresTarget = model.RequiresTarget;

    IsDisabled = false;
    IsDragging = false;
    IsPointerOver = false;
    IsSelected = false;
    ChooseCancelled = false;
    CardUsed = false;

    _fsm.ForceSetState(_idleState);
}

public void Reset()
{
    _handler.KillAll();
    _handler.SetColor(Color.white);
    _handler.SetOperating(false);

    IsDisabled = false;
    IsDragging = false;
    IsPointerOver = false;
    IsSelected = false;
    ChooseCancelled = false;
    CardUsed = false;
    TargetSource = null;
}

// ═══ 消失动画（MVP: Debug）═══

public void PlayUseAnimation()
{
    Debug.Log($"[CardView] Use animation: {name} disappears at current position");
    // 后续：DOTween 缩放+淡出，动画结束回调：
    //   EventBus.Publish(new CardUseAnimationFinished { CardView = this });
}
```

**FSM 转换：**

```csharp
// Hover → Choosing
At(_hoverState, _choosingState, () => _view.IsSelected);

// Choosing → Idle（仅取消，卡牌回到手牌位置）
At(_choosingState, _idleState, () => _view.ChooseCancelled || !_view.IsSelected);

// CardUsed 不进 Idle —— 卡在原地播消失动画，动画结束交 HandManager 回收
// FSM 不需要 Used 转换：SetActive(false) 后 FSM 自然停转，
// 下次 Initialize() 时 ForceSetState(Idle)
```

**DropZone 检测**（CardView 静态方法）：

```csharp
public static bool IsPointerInPlayZone()
{
    var ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
    return Physics.Raycast(ray, out _, float.MaxValue, LayerMask.GetMask("PlayZone"));
}
```

---

## 4. 交互流程

### 4.1 打出有目标牌（点击选择 → 确认）

```
玩家点击手牌
  → CardView.IsSelected = true
  → FSM: Hover → Choosing
  → ChoosingState.OnEnter:
      Owner.SetChoosing()                          // 微浮 + 放大
      EventBus.Publish(EnterTargetMode { Source })

  → CardPlayer 订阅 EnterTargetMode:
      TargetSelector.BeginTargeting(source, AllTargets)
        ├─ GetValidTargets(source, AllTargets)
        ├─ EventBus.Publish(ClearAllHighlights)
        ├─ 遍历合法 Target:
        │    EventBus.Publish(HighlightTarget { Target, State = Valid })
        └─ EventBus.Publish(ArrowShowRequest { StartPos })

  玩家滑过节点:
      TargetView → EventBus.Publish(TargetHovered)
      TargetSelector 收到:
        └─ EventBus.Publish(HighlightTarget { Target, State = Focused })

  玩家滑出节点:
      TargetView → EventBus.Publish(TargetExited)
      TargetSelector 收到:
        └─ EventBus.Publish(HighlightTarget { Target, State = Valid })

  玩家左键点击合法节点:
      TargetView → EventBus.Publish(TargetClicked)
      TargetSelector 收到 → Finish():
        ├─ EventBus.Publish(ClearAllHighlights)
        ├─ EventBus.Publish(ArrowHideRequest)
        └─ EventBus.Publish(TargetConfirmed { Result })

  → CardView 订阅 TargetConfirmed:
      _cardUsed = true
      PlayUseAnimation()  // 卡停在 ChoosingState 的微浮位置，不进 Idle

  → CardPlayer 订阅 TargetConfirmed:
      ExecuteCard(result)

  → CardView 动画结束:
      EventBus.Publish(CardUseAnimationFinished { CardView })

  → CardPlayer 订阅 CardUseAnimationFinished:
      HandManager.RemoveCard(cardModel) → CardViewPool.Release(cardView)
      // MVP: 动画瞬时，可直接在 TargetConfirmed 后立即回收
```

### 4.2 取消

```
右键:
  CardView.ChooseCancelled = true → FSM: Choosing → Idle
  ChoosingState.OnExit → EventBus.Publish(ExitTargetMode)

空白处:
  BackgroundClickHandler → EventBus.Publish(BackgroundClicked)
  TargetSelector 收到 → Cancel()

不合法目标:
  TargetView → EventBus.Publish(TargetClicked)
  TargetSelector 收到 → 不在 _validTargets 中 → Cancel()

TargetSelector.Cancel():
  ├─ EventBus.Publish(ClearAllHighlights)
  ├─ EventBus.Publish(ArrowHideRequest)
  └─ EventBus.Publish(TargetCancelled)

→ CardView 订阅 TargetCancelled:
    ChooseCancelled = true → FSM 转 Idle（卡留在手牌）

→ CardPlayer 订阅 TargetCancelled:
    无需额外处理
```

### 4.3 打出无目标牌（拖拽）

```
玩家拖拽无目标牌到 PlayZone 松手
  → DragState.OnExit:
      if (CardView.IsPointerInPlayZone())
          EventBus.Publish(CardPlayRequested { CardId })
  → CardPlayer 订阅 CardPlayRequested:
      ExecuteCard → HandManager.RemoveCard → CardViewPool.Release(cardView)
```

### 4.4 ChoosingState 期间其他 ITarget 交互静止

由现有机制覆盖：`CardViewHandler.IsOperating` 全局静态锁。ChoosingState 进入时设为 true，其他卡的 Collider 在 `CardView.Update()` 中被禁用。

---

## 5. 事件定义

在 `Events.cs` 中新增：

```csharp
// —— TargetView 上报（View → 逻辑层）——
public struct TargetHovered : IEvent  { public ITarget Target; }
public struct TargetExited : IEvent   { public ITarget Target; }
public struct TargetClicked : IEvent  { public ITarget Target; }
public struct BackgroundClicked : IEvent { }

// —— TargetSelector 决策结果 ——
public struct BeginTargeting : IEvent
{
    public ITargetSource Source;
    public ITarget[] AllTargets;
}

public struct HighlightTarget : IEvent
{
    public ITarget Target;
    public HighlightState State;
}

public struct ClearAllHighlights : IEvent { }

public struct TargetConfirmed : IEvent
{
    public TargetResult Result;
}

public struct TargetCancelled : IEvent { }

// —— 箭头（纯视觉，BezierArrows 自己订阅）——
public struct ArrowShowRequest : IEvent   { public Vector3 StartPos; }
public struct ArrowUpdateRequest : IEvent { public Vector2 MouseScreenPos; }
public struct ArrowHideRequest : IEvent   { }

// —— 出牌流程 ——
public struct CardPlayRequested : IEvent { public string CardId; }
public struct CardPlayed : IEvent       { public string CardId; }
public struct CardPlayRejected : IEvent { public string CardId; public string Reason; }

// —— 可打出性 ——
public struct CardPlayabilityChanged : IEvent
{
    public string CardId;
    public bool IsPlayable;
    public string Reason;
}

// —— 手牌变化 ——
public struct HandChanged : IEvent { public int CardCount; }

// —— ChoosingState 通知 ——
public struct EnterTargetMode : IEvent { public ITargetSource Source; }
public struct ExitTargetMode : IEvent  { }

// —— CardView 动画 ——
public struct CardUseAnimationFinished : IEvent { public CardView CardView; }
```

---

## 6. 视觉接口（MVP：Debug）

### 6.1 TargetView 高亮

```csharp
public enum HighlightState { None, Valid, Focused }

public class TargetView : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    public ITarget Target { get; set; }

    void Awake()
    {
        EventBus<HighlightTarget>.Subscribe(OnHighlightTarget);
        EventBus<ClearAllHighlights>.Subscribe(_ => SetHighlight(HighlightState.None));
    }

    public void OnPointerEnter(PointerEventData e)
        => EventBus<TargetHovered>.Publish(new TargetHovered { Target = Target });

    public void OnPointerExit(PointerEventData e)
        => EventBus<TargetExited>.Publish(new TargetExited { Target = Target });

    public void OnPointerClick(PointerEventData e)
        => EventBus<TargetClicked>.Publish(new TargetClicked { Target = Target });

    void OnHighlightTarget(HighlightTarget e)
    {
        if (e.Target.EntityId == Target.EntityId)
            SetHighlight(e.State);
    }

    public void SetHighlight(HighlightState state)
    {
        Debug.Log($"[TargetView] {Target?.EntityId} → {state}");
        // 后续接入 shader/outline
    }
}
```

### 6.2 卡牌可打出边框

```csharp
// CardViewHandler
public void SetPlayableBorder(bool playable)
{
    Debug.Log($"[CardView] PlayableBorder: {playable}");
    _sr.color = playable ? Color.white : Color.gray;
}
```

### 6.3 打出效果

```csharp
// CardPlayer
void ExecuteCard(ITargetSource source, IReadOnlyList<ITarget> targets)
{
    Debug.Log($"[CardPlayer] Execute: {source} → [{string.Join(", ", targets)}]");
    EventBus<CardPlayed>.Publish(new CardPlayed { CardId = ... });
}
```

---

## 7. CardDataSO / CardModel 新增

```csharp
// CardDataSO
[SerializeField] private TargetType _targetType = TargetType.None;
[SerializeField] private int _targetCount = 1;

public TargetType TargetType => _targetType;
public int TargetCount => _targetCount;
public bool RequiresTarget => _targetType != TargetType.None;

// CardModel
public TargetType TargetType => _data.TargetType;
public int TargetCount => _data.TargetCount;
public bool RequiresTarget => _data.RequiresTarget;

public ITargetSource AsTargetSource()
{
    return new CardTargetSource
    {
        SourcePlayerId = OwnerPlayerId,
        TargetType = TargetType,
        RequiredCount = TargetCount,
    };
}
```

---

## 8. MVP 范围

| 项目 | MVP | 未来 |
|------|-----|------|
| TargetType | `None`、`EnemyNode`、`SelfCore` | 其余枚举值 |
| 多目标 | 接口支持 `IReadOnlyList`，不实现 | MultiTarget 模式 |
| ITargetFilter 组合 | 接口保留，不实现 | 组合过滤链 |
| 卡牌高光 | Debug 接口 | shader/outline |
| 打出特效 | Debug 接口 | 动画/VFX |
| BezierArrows | 单目标箭头 | — |
| 非卡牌发起者 | 架构支持，不实现 | HeroPower 等 |
| CardViewPool | 完整实现 | — |

---

## 9. 边界情况

| 边界情况 | 处理方式 |
|---------|---------|
| 拖拽无目标牌到节点上松手 | 只看鼠标是否在 PlayZone 内，不关心节点 |
| SingleTarget 模式下点中不合法节点 | TargetSelector 收到后调 Cancel() → FSM 回 Idle |
| 右键在任何 ChoosingState 模式下 | ChooseCancelled = true → FSM 回 Idle + 清理箭头/高亮 |
| 点击空白处 | BackgroundClickHandler → TargetSelector.Cancel() |
| 卡牌从 Choosing 状态被外部 Disabled | `Any → Disabled` 优先，ChoosingState.OnExit 清理 |
| CardView 从池中取出复用 | Initialize() 重置所有标志位 + ForceSetState(Idle) |

---

## 10. 依赖关系

| 依赖方向 | 系统 | 说明 |
|---------|------|------|
| 输入 <- | S17 EventBus | 所有组件间通信 |
| 输入 <- | S2 战场节点系统 | TargetController 查询合法节点（通过 ITarget） |
| 输入 <- | S5 能量系统 | CardPlayer / HandManager.CanPlay 查费用 |
| 输出 -> | S4 卡牌效果引擎 | CardPlayer.ExecuteCard 执行效果 |
| 输出 -> | S13 战斗UI | BattlefieldView 响应虚化/高亮 |
| 表现 <- | S15 卡牌视觉反馈 | ChoosingState / BezierArrows / PlayUseAnimation |

---

## 11. 验收标准

- [ ] CardView / ChoosingState 不包含射线检测代码
- [ ] ChoosingState 不直接调用 BezierArrows 或 TargetSelector
- [ ] TargetSelector 通过 ITargetSource + ITarget 工作，无 CardView 依赖
- [ ] TargetResult 使用接口引用，不绑定实体类型 string[]
- [ ] HandManager 不包含打牌/验证/效果执行逻辑
- [ ] CardPlayer 协调出牌流程
- [ ] CardView 使用 CardViewPool 创建/回收，Initialize/Reset 完整
- [ ] 拖拽无目标牌 → PlayZone → 打出成功
- [ ] 点击有目标牌 → 箭头跟随鼠标 → 点击合法目标 → 打出成功 + 动画 + 回收
- [ ] 右键取消 → 清理高亮+箭头+FSM 回 Idle（卡留手牌）
- [ ] 点击空白处/不合法目标 → Cancel → FSM 回 Idle
- [ ] 卡牌高光/打出效果为 Debug 级别

---

## 变更日志

| 日期 | 变更 |
|------|------|
| 2026-06-10 | V1 初稿：完整出牌+目标选择方案设计 |
| 2026-06-11 | V2 重构：ITargetSource/ITarget 双抽象、ChoosingState 精简、TargetSelector 独立、HandManager 拆解 + CardPlayer、全 EventBus 通信、CardViewPool 对象池、BackgroundClickHandler 取消、CardUsed 不进 Idle 原地动画 |
