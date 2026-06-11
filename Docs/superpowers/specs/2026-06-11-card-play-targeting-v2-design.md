# Card Play & Targeting V2 — 重构设计

**项目：** Cognitive Shot
**版本：** v2.0（对 v1.0 plan 的重构）
**状态：** Draft
**最后更新：** 2026-06-11

---

## 1. 重构动机

对 `Docs/superpowers/plans/2026-06-10-card-play-targeting.md` 及 `Docs/systems/card-play-targeting-design.md` 的重构，解决三个架构问题：

| # | 问题 | 根因 | 解决 |
|---|------|------|------|
| 1 | ChoosingState 管了射线检测+目标验证+箭头控制 | CardView 越界做了逻辑层的事 | ChoosingState 仅管自身视觉，选目标委托 TargetSelector |
| 2 | TargetResult 写死 NodeIds/CoreIds，INodeTarget 限定节点 | 数据层与实体类型耦合 | ITarget + ITargetSource 双接口抽象 |
| 3 | HandManager 集手牌管理+出牌调度于一身 | 一个类四个职责 | 拆为 HandManager（手牌生命周期）+ CardPlayer（出牌调度） |

额外洞察：**Target 发起者不一定是卡牌**（可能是英雄技能、被动触发、敌方 AI），TargetSelector 必须独立于任何特定发起者。CardPlayer 只是发起者之一。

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
    TargetView View { get; }  // 纯视觉句柄，不在此接口中放逻辑
}
```

### 2.3 ITargetFilter — 过滤规则（纯函数，可组合）

```csharp
public interface ITargetFilter
{
    bool Allows(ITarget target);
}
```

### 2.4 TargetResult — 选中结果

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

ChoosingState (CardView FSM 状态)
  └─ 仅卡牌自身视觉：微浮 + 放大。不做任何目标选择逻辑

BezierArrows (单例，L6)
  └─ 纯视觉：显示/隐藏/跟随鼠标的箭头
```

### 3.2 各组件详情

**TargetSelector** — 选目标会话状态管理：
- 订阅 `TargetHovered` / `TargetExited` / `TargetClicked` / `BackgroundClicked` 事件
- `BeginTargeting(source)` → 算合法目标 → 发布高亮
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
- 订阅 `EnterTargetMode` → 调 `TargetSelector.BeginTargeting(source)`，或直接发 `BeginTargeting` 事件
- 订阅 `TargetConfirmed` → `ExecuteCard(source, targets)`
- 订阅 `TargetCancelled` → 不做额外处理（CardView 自己退 Idle）
- 无目标牌：直接 `ExecuteCard`

**HandManager** — 仅手牌生命周期：
- `AddCard(model)` → 从 CardViewPool 取出 CardView → 绑定 model → HandView.AddCard → 重排
- `RemoveCard(model)` → HandView.RemoveCard → CardView 播消失动画 → 回收至 CardViewPool → 重排
- 发 `HandChanged`
- 不管打牌验证、目标选择、效果执行
- 持有 `CardViewPool` 实例，管理 CardView 的完整生命周期

**ChoosingState** — 仅卡牌自身视觉，对池无感知：
- `OnEnter`：`Owner.SetChoosing()`（微浮+放大）+ 发 `EnterTargetMode`
- `OnUpdate`：空
- `OnExit`：`Owner.ClearChoosing()` + 发 `ExitTargetMode`
- 不做射线检测，不调 BezierArrows，不调 TargetSelector
- **取消时** FSM 转 Idle（卡回手牌位置）；**确认时**不进 Idle，由 CardView.PlayUseAnimation() 接管，最终由 HandManager 回池

**CardView** — 对象池管理 + 响应选目标结果：
- `Initialize(CardModel model)` — 从池中取出时调用，重置所有标志位、绑定 model、FSM 设 Idle
- `Reset()` — 回收前调用，解绑 model、清标志位、KillAll tweens、FSM 停转
- 订阅 `TargetConfirmed` → `_cardUsed = true` → 原地播放消失动画（MVP: Debug），**不进 Idle**。动画结束回调交 HandManager 回收。
- 订阅 `TargetCancelled` → `ChooseCancelled = true` → FSM 转回 Idle（卡牌回到手牌位置）

**DropZone 检测**（CardView 静态方法）：
```csharp
public static bool IsPointerInPlayZone()
{
    var ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
    return Physics.Raycast(ray, out _, float.MaxValue, LayerMask.GetMask("PlayZone"));
}
```
DragState 在 OnExit 时调用此方法判断是否打出。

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
      TargetSelector.BeginTargeting(source)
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
      TargetSelector 收到 → 选满 → Finish():
        ├─ EventBus.Publish(ClearAllHighlights)
        ├─ EventBus.Publish(ArrowHideRequest)
        └─ EventBus.Publish(TargetConfirmed { Result })

  → CardView 订阅 TargetConfirmed:
      _cardUsed = true
      PlayUseAnimation()  // MVP: Debug.Log("[CardView] Card used, disappearing...")
      // 动画结束回调 → CardUseAnimationFinished 事件

  → CardPlayer 订阅 TargetConfirmed:
      ExecuteCard(result)
      → CardPlayer 同时订阅 CardUseAnimationFinished:
          HandManager.RemoveCard(cardModel) → CardViewPool.Release(cardView)
      // MVP 阶段动画为瞬时 Debug，可直接在 TargetConfirmed 后立即回收
```

### 4.2 打出有目标牌（取消）

```
玩家右键 / 点击空白处 / 点击不合法处:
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
      无需额外处理（卡已由 CardView 自己回 Idle）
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

由现有机制覆盖：`CardViewHandler.IsOperating` 全局静态锁。ChoosingState 进入时设为 true，其他卡的 Collider 在 `CardView.Update()` 中被禁用。TargetView 无需特殊处理。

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
    public ITarget[] AllTargets;  // 当前场上所有可选实体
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

## 6. CardView 对象池与生命周期

### 6.1 CardViewPool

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
            CreateNew().Release();  // 预实例化后放回池中
    }

    public CardView Get(CardModel model)
    {
        var view = _pool.Count > 0 ? _pool.Dequeue() : CreateNew();
        view.gameObject.SetActive(true);
        view.Initialize(model);   // 绑定数据 + 重置 FSM → Idle
        return view;
    }

    public void Release(CardView view)
    {
        view.Reset();              // 清标志位 + 解绑 + KillAll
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

### 6.2 CardView 新增：池生命周期 + 标志位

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
    // 绑定数据
    TargetSource = model.AsTargetSource();
    RequiresTarget = model.RequiresTarget;
    
    // 重置所有标志位
    IsDisabled = false;
    IsDragging = false;
    IsPointerOver = false;
    IsSelected = false;
    ChooseCancelled = false;
    CardUsed = false;
    
    // FSM 重置
    _fsm.ForceSetState(_idleState);  // 直接设 Idle，不走转换
}

public void Reset()
{
    _handler.KillAll();
    _handler.SetColor(Color.white);
    _handler.SetOperating(false);
    
    // 清标志位（防御性，Release 前确保干净）
    IsDisabled = false;
    IsDragging = false;
    IsPointerOver = false;
    IsSelected = false;
    ChooseCancelled = false;
    CardUsed = false;
    TargetSource = null;
}

// ═══ 消失动画（MVP）═══

public void PlayUseAnimation()
{
    Debug.Log($"[CardView] Use animation: {name} disappears at current position");
    // 后续：DOTween 缩放+淡出，动画结束回调：
    //   EventBus.Publish(new CardUseAnimationFinished { CardView = this });
}
```

### 6.3 FSM 转换更新

```csharp
// Hover → Choosing
At(_hoverState, _choosingState, () => _view.IsSelected);

// Choosing → Idle（仅取消，卡牌回到手牌位置）
At(_choosingState, _idleState, () => _view.ChooseCancelled || !_view.IsSelected);

// CardUsed 不进 Idle —— 卡在原地播放消失动画，动画结束回调交 HandManager 回收
// FSM 不需要专门的 Used 转换：GameObject 被 SetActive(false) 后 FSM 自然停转，
// 下次 Initialize() 时 ForceSetState(Idle) 重置
```

---

## 7. 视觉接口（MVP：接口 + Debug）

### 7.1 TargetView 高亮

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

### 7.2 卡牌可打出边框（CardViewHandler）

```csharp
public void SetPlayableBorder(bool playable)
{
    Debug.Log($"[CardView] PlayableBorder: {playable}");
    _sr.color = playable ? Color.white : Color.gray;
    // 接口已开放，后续接入 shader/mat
}
```

### 7.3 打出成功效果

```csharp
// CardPlayer
void ExecuteCard(ITargetSource source, IReadOnlyList<ITarget> targets)
{
    Debug.Log($"[CardPlayer] Execute: {source} → [{string.Join(", ", targets)}]");
    // 后续接入动画/特效
    EventBus<CardPlayed>.Publish(new CardPlayed { CardId = ... });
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

---

## 9. 与原 plan 的差异总结

| 项目 | 原 plan | V2 重构 |
|------|---------|---------|
| 目标抽象 | `TargetResult{NodeIds, CoreIds}` | `TargetResult(ITargetSource, IReadOnlyList<ITarget>)` |
| ChoosingState 职责 | 射线检测+验证+箭头+高亮 | 仅自身视觉+发事件 |
| TargetSelector | 不存在（逻辑散落在 ChoosingState） | 独立中心，EventBus 通信 |
| HandManager 职责 | 手牌+验证+调度+执行 | 仅手牌生命周期 |
| CardPlayer | 不存在 | 出牌调度协调者 |
| 通信方式 | 混合（单例+C# event+EventBus） | 组件间全 EventBus |
| 高亮机制 | HighlightNodes / BattlefieldDimRequest | HighlightTarget / ClearAllHighlights |
| 取消机制 | 仅右键 | 右键 + 空白处 + 不合法目标 |
| TargetType | SingleNode/AreaNode/SelfCore/MultiNode | 关系描述：EnemyNode/SelfCore 等 |
| DropZone | CardView 静态方法 | 同，DragState 直接调用 |
| 背景拦截 | 无 | BackgroundClickHandler → TargetSelector.Cancel |

---

## 10. 验收标准

- [ ] CardView / ChoosingState 不包含射线检测代码
- [ ] ChoosingState 不直接调用 BezierArrows 或 TargetSelector
- [ ] TargetSelector 通过 ITargetSource + ITarget 工作，无 CardView 依赖
- [ ] TargetResult 使用接口引用，不绑定实体类型 string[]
- [ ] HandManager 不包含打牌/验证/效果执行逻辑
- [ ] CardPlayer 协调出牌流程
- [ ] 拖拽无目标牌 → PlayZone → 打出成功
- [ ] 点击有目标牌 → 箭头跟随鼠标 → 点击合法目标 → 打出成功
- [ ] 右键取消 → 清理高亮+箭头+FSM 回 Idle
- [ ] 点击空白处 → TargetSelector.Cancel → FSM 回 Idle
- [ ] 点击不合法目标 → TargetSelector.Cancel → FSM 回 Idle
- [ ] 卡牌高光/打出成功效果为 Debug 级别

---

## 变更日志

| 日期 | 变更 |
|------|------|
| 2026-06-11 | V2 初稿：基于 ITargetSource/ITarget 双抽象重构，ChoosingState 精简，TargetSelector 独立，HandManager 拆解，全 EventBus 通信，BackgroundClickHandler 取消机制 |
