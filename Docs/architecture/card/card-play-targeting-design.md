# 卡牌打出与目标选择系统规格文档

> **⚠️ 已被取代（2026-08-25）**：本文档 v2.0 的目标选择部分已过时（协议层已按 2026-08-21 计划 v3.0/v4.0 演进），目标选择系统的最新权威规格见 `../target/target-system-architecture.md`（v5.0）；出牌编排见 `card-play-action-step-design.md`。本文档仅保留历史参考价值。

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
- **强相关模块直接调用**（TargetSelector ↔ TargetView、TargetSelector ↔ BezierArrows）
- **跨系统通信用 EventBus**（CardView ↔ CardPlayer、TargetSelector ↔ CardPlayer）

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

### 2.2 ITarget — 谁可以被选（纯数据，不包含 View）

```csharp
public interface ITarget
{
    int EntityId { get; }
    int OwnerPlayerId { get; }
    bool IsImmune { get; }
    bool IsStealth { get; }
    // 注意：不持有 ITargetView —— View 的映射由 TargetSelector 注册表管理
}

// 基于 EntityId 的相等比较器，供 HashSet 使用
public class TargetEqualityComparer : IEqualityComparer<ITarget>
{
    public bool Equals(ITarget x, ITarget y)
        => x?.EntityId == y?.EntityId;
    public int GetHashCode(ITarget obj)
        => obj.EntityId.GetHashCode();
}
```

### 2.3 HighlightState 枚举 + ITargetView — 目标的视觉操作

```csharp
/// <summary>
/// 目标高亮状态。由 TargetSelector 驱动，TargetView 自己决定如何渲染每个状态。
/// </summary>
public enum HighlightState
{
    None,     // 无高亮
    Valid,    // 合法目标
    Focused,  // 鼠标悬停在合法目标上
}

/// <summary>
/// 暴露单一语义方法。TargetView 自己负责每个状态的视觉实现，
/// TargetSelector 只表达意图，不指定如何渲染。
/// </summary>
public interface ITargetView
{
    void SetHighlight(HighlightState state);
}
```

不同实体各自实现：

```csharp
// 节点：改 UGUI Image 颜色
public class NodeTargetView : MonoBehaviour, ITargetView
{
    [SerializeField] private Image _image;

    public void SetHighlight(HighlightState state)
    {
        _image.color = state switch
        {
            HighlightState.Valid   => Color.green,
            HighlightState.Focused => Color.yellow,
            _                      => Color.white
        };
    }
}

// 核心：播放粒子特效（Screen Space-Camera Canvas + ParticleSystem）
public class CoreTargetView : MonoBehaviour, ITargetView
{
    [SerializeField] private ParticleSystem _glow;

    public void SetHighlight(HighlightState state)
    {
        switch (state)
        {
            case HighlightState.Valid:
                _glow.startColor = Color.green; _glow.Play(); break;
            case HighlightState.Focused:
                _glow.startColor = Color.yellow; _glow.Play(); break;
            default:
                _glow.Stop(); break;
        }
    }
}
```

**注册表生命周期**：每个 ITargetView 在 `OnEnable` 时向 TargetSelector 注册，`OnDisable` 时注销。TargetSelector 通过 entityId 直接查表操作 View，不经过 ITarget 中转。

```csharp
// 所有 ITargetView 实现的标准模式
void OnEnable()  => TargetSelector.Instance?.RegisterView(entityId, this);
void OnDisable() => TargetSelector.Instance?.UnregisterView(entityId);
```

### 2.4 ITargetFilter — 过滤规则（纯函数，可组合）

```csharp
public interface ITargetFilter
{
    bool Allows(ITarget target);
}
```

### 2.5 TargetResult

```csharp
public record TargetResult(ITargetSource Source, IReadOnlyList<ITarget> Targets);
```

### 2.6 TargetType — 描述关系（WHAT），不绑定实体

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

### 2.7 SelectionMode — 描述行为方式（HOW），与 TargetType 正交

`TargetType` 定义 "可以选什么"，`SelectionMode` 定义 "如何选"。两者正交组合：

| SelectionMode \ TargetType | None | EnemyNode | SelfCore | ... |
|---------------------------|------|-----------|----------|-----|
| None | 打出即生效 | 无意义组合 | 无意义组合 | |
| Targeted | — | 玩家点选敌方节点 | 玩家点选己方核心 | |
| Random | — | 随机敌方节点 | — | |
| All | — | 全体敌方节点 AOE | — | |

```csharp
/// <summary>
/// 目标选择的行为方式。与 TargetType 正交 —— 先定 WHAT，再定 HOW。
/// ChoosingState 根据此枚举进入不同的子行为。
/// </summary>
public enum SelectionMode
{
    /// <summary>无需选择目标，打出即生效（抽牌、Buff 自身等）</summary>
    None,
    /// <summary>玩家通过点击指定选择目标</summary>
    Targeted,
    /// <summary>系统随机从合法目标中选择</summary>
    Random,
    /// <summary>对所有合法目标生效（AOE）</summary>
    All,
}
```

**FSM 转换影响：**
- `None` / `Random` / `All`：`IsSelected` → Hover→Drag（现有行为），不进入 ChoosingState
- `Targeted`：`IsSelected` → Hover→Choosing，进入交互式目标选择流程
- `Random` / `All` 的目标解析由 CardPlayer 在 ExecuteCard 时程序化完成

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
  └─ 给定 source + allTargets，返回 `HashSet<ITarget>` 合法目标集合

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

**TargetSelector** — 选目标会话状态管理（单例）：
- 维护两个注册表：`_allTargets`（entityId → ITarget）和 `_views`（entityId → ITargetView）
- `RegisterTarget(ITarget)` / `UnregisterTarget(int entityId)` — 由可被选中实体在生命周期中调用
- `RegisterView(int entityId, ITargetView)` / `UnregisterView(int entityId)` — 由 ITargetView 在 OnEnable/OnDisable 调用
- `BeginTargeting(ITargetSource source)` — 由 CardPlayer 直接调用；从 `_allTargets` 取值算合法目标，查 `_views` 调高亮
- `OnTargetHovered(int entityId)` — 由 TargetView 在 `OnPointerEnter` 直接调用（传 entityId，不传 ITarget）
- `OnTargetExited(int entityId)` — 由 TargetView 在 `OnPointerExit` 直接调用
- `OnTargetClicked(int entityId)` — 由 TargetView 在 `OnPointerClick` 直接调用
- `Cancel()` — 由 BackgroundClickHandler / CardPlayer（ExitTargetMode 时）直接调用
- 管理 hover/selected 状态，选满后通过 C# event 发布结果：

```csharp
public class TargetSelector : MonoBehaviour
{
    public static TargetSelector Instance { get; private set; }

    // 对外发布结果 —— CardPlayer 和 CardView 订阅
    public event Action<TargetResult> OnConfirmed;
    public event Action OnCancelled;

    // 注册表
    private readonly Dictionary<int, ITarget> _allTargets = new();
    private readonly Dictionary<int, ITargetView> _views = new();

    private ITargetSource _currentSource;
    private HashSet<ITarget> _validTargets = new(new TargetEqualityComparer());
    private int _hoveredEntityId = -1;
    private bool _isSelecting;

    // ═══ 注册表管理 ═══

    public void RegisterTarget(ITarget target)
        => _allTargets[target.EntityId] = target;
    public void UnregisterTarget(int entityId)
        => _allTargets.Remove(entityId);

    public void RegisterView(int entityId, ITargetView view)
        => _views[entityId] = view;
    public void UnregisterView(int entityId)
        => _views.Remove(entityId);

    // ═══ 选择会话 ═══

    public void BeginTargeting(ITargetSource source)
    {
        if (_isSelecting) return;  // 防御：已有会话进行中
        _isSelecting = true;
        _currentSource = source;
        _validTargets = TargetingFilter.GetValidTargets(source, _allTargets.Values);
        foreach (var t in _validTargets)
            if (_views.TryGetValue(t.EntityId, out var v))
                v.SetHighlight(HighlightState.Valid);
        BezierArrows.Instance.Show(/* cardPos */);
    }

    public void OnTargetHovered(int entityId)
    {
        if (!_isSelecting) return;
        if (!_allTargets.TryGetValue(entityId, out var target)) return;
        if (!_validTargets.Contains(target)) return;

        // 还原上一个 hover
        if (_hoveredEntityId >= 0 && _views.TryGetValue(_hoveredEntityId, out var prev))
            prev.SetHighlight(HighlightState.Valid);

        _hoveredEntityId = entityId;
        if (_views.TryGetValue(entityId, out var curr))
            curr.SetHighlight(HighlightState.Focused);
    }

    public void OnTargetExited(int entityId)
    {
        if (!_isSelecting) return;
        if (_hoveredEntityId == entityId) _hoveredEntityId = -1;
        if (_allTargets.TryGetValue(entityId, out var target) && _validTargets.Contains(target))
            if (_views.TryGetValue(entityId, out var v))
                v.SetHighlight(HighlightState.Valid);
    }

    public void OnTargetClicked(int entityId)
    {
        if (!_isSelecting) return;
        if (!_allTargets.TryGetValue(entityId, out var target)) return;
        if (!_validTargets.Contains(target))
        {
            Cancel();
            return;
        }
        var result = new TargetResult(_currentSource, new[] { target });
        Finish();
        OnConfirmed?.Invoke(result);
    }

    public void Cancel()
    {
        if (!_isSelecting) return;  // 幂等保护
        Finish();
        OnCancelled?.Invoke();
    }

    private void Finish()
    {
        _isSelecting = false;
        foreach (var t in _validTargets)
            if (_views.TryGetValue(t.EntityId, out var v))
                v.SetHighlight(HighlightState.None);
        _validTargets.Clear();
        _hoveredEntityId = -1;
        _currentSource = null;
        BezierArrows.Instance.Hide();
    }
}
```

不依赖 CardView / ChoosingState / CardPlayer。只依赖 `ITarget` 和 `ITargetView` 接口。

**TargetView** — 被选实体的视图：
- 实现 `ITargetView` 接口（`SetHighlight(HighlightState)`）
- 持有 `_entityId`（int），不需要持有完整的 `ITarget` 对象
- `OnEnable` 时向 `TargetSelector.Instance.RegisterView(entityId, this)` 注册
- `OnDisable` 时向 `TargetSelector.Instance.UnregisterView(entityId)` 注销
- `IPointerEnter/Exit/Click` → 直接调 `TargetSelector.Instance.OnTargetXxx(_entityId)`（传 int）
- 不做任何决策，不订阅任何事件

```csharp
public class NodeTargetView : MonoBehaviour, ITargetView, 
    IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [SerializeField] private int _entityId;      // Inspector 设置或 Initialize 传入
    [SerializeField] private Image _image;        // UGUI Image 渲染

    private void OnEnable()
        => TargetSelector.Instance?.RegisterView(_entityId, this);
    private void OnDisable()
        => TargetSelector.Instance?.UnregisterView(_entityId);

    public void OnPointerEnter(PointerEventData e)
        => TargetSelector.Instance.OnTargetHovered(_entityId);
    public void OnPointerExit(PointerEventData e)
        => TargetSelector.Instance.OnTargetExited(_entityId);
    public void OnPointerClick(PointerEventData e)
        => TargetSelector.Instance.OnTargetClicked(_entityId);

    public void SetHighlight(HighlightState state)
    {
        _image.color = state switch
        {
            HighlightState.Valid   => Color.green,
            HighlightState.Focused => Color.yellow,
            _                      => Color.white
        };
    }
}
```

**BackgroundClickHandler** — 背景拦截：
- Canvas 底层全屏 Image（raycastTarget = true），Sorting Order 最低
- `IPointerClickHandler` → 直接调 `TargetSelector.Instance.Cancel()`
- 仅在没有命中任何 ITarget（上层 Canvas Image）时才会收到事件——GraphicRaycaster 按 Sorting Order 从高到低 Raycast，背景 Image 在最低层

**CardPlayer** — 手牌出牌调度：
- 订阅 `EnterTargetMode`（EventBus）→ 通过 CardId 查 CardModel → `model.AsTargetSource()` → `TargetSelector.Instance.BeginTargeting(source)`
- 订阅 `TargetSelector.Instance.OnConfirmed`（C# event）→ `ExecuteCard(result)`
- 订阅 `TargetSelector.Instance.OnCancelled`（C# event）→ 不做额外处理（CardView 自己退 Idle）
- 订阅 `CardUseAnimationFinished`（EventBus）→ `HandManager.RemoveCard` → `CardViewPool.Release`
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
- 仅在 `SelectionMode == Targeted` 时进入
- `OnEnter`：`Owner.SetChoosing()`（微浮+放大）+ 发 `EnterTargetMode`
- `OnUpdate`：空
- `OnExit`：`Owner.ClearChoosing()` + 发 `ExitTargetMode`
- 不做射线检测，不调 BezierArrows，不调 TargetSelector

**CardView** — 池生命周期 + 方法驱动 FSM：

```csharp
// ═══ 标志位 ═══

// ①组（Unity Pointer 事件写入）——
public bool IsPointerOver { get; set; }
public bool IsDragging { get; set; }
public bool IsSelected { get; set; }

// ②组（外部写入）——
public SelectionMode SelectionMode { get; set; }
public string CardId { get; set; }

// ═══ 池生命周期 ═══

private CardModel _model;  // 非 readonly —— 池复用时重新赋值

public void Initialize(CardModel model)
{
    _model = model;
    CardId = model.CardId;
    SelectionMode = model.SelectionMode;

    IsDisabled = false;
    IsDragging = false;
    IsPointerOver = false;
    IsSelected = false;

    _fsm.ForceSetState(_idleState);
}

public void Reset()
{
    _handler.KillAll();
    _handler.SetColor(Color.white);
    // 仅当自己是操作锁持有者时才清除静态锁，防止破坏其他卡的操作
    if (_handler.IsThisOperating)
        _handler.SetOperating(false);

    IsDisabled = false;
    IsDragging = false;
    IsPointerOver = false;
    IsSelected = false;

    _model = null;
}

// ═══ 事件订阅（OnEnable/OnDisable，非 Awake）═══

// 使用方法引用而非 lambda，确保 += 和 -= 能正确匹配
private void OnTargetConfirmed(TargetResult _) => NotifyUsed();
private void OnTargetCancelled() => NotifyCancelled();

private void OnEnable()
{
    if (TargetSelector.Instance != null)
    {
        TargetSelector.Instance.OnConfirmed += OnTargetConfirmed;
        TargetSelector.Instance.OnCancelled += OnTargetCancelled;
    }
}

private void OnDisable()
{
    if (TargetSelector.Instance != null)
    {
        TargetSelector.Instance.OnConfirmed -= OnTargetConfirmed;
        TargetSelector.Instance.OnCancelled -= OnTargetCancelled;
    }
}

// ═══ FSM 驱动方法（由 TargetSelector C# event 调用）═══

public void NotifyUsed()
{
    _fsm.ForceSetState(_idleState);  // 停止 FSM 轮询
    PlayUseAnimation();              // 卡停在当前位置播消失动画
}

public void NotifyCancelled()
{
    _fsm.ForceSetState(_idleState);  // 直接切 Idle，FadeToHand 还原
}

// ═══ 消失动画（MVP: Debug）═══

public void PlayUseAnimation()
{
    Debug.Log($"[CardView] Use animation: {name} disappears at current position");
    // 后续：DOTween 缩放+淡出，动画结束回调：
    //   EventBus.Publish(new CardUseAnimationFinished { CardView = this });
}
```


**事件订阅（在 Awake 中）：**

```csharp
TargetSelector.Instance.OnConfirmed  += _ => NotifyUsed();
TargetSelector.Instance.OnCancelled  += _ => NotifyCancelled();
```

**FSM 转换：**

```csharp
// Hover → Choosing（仅 Targeted 模式的卡牌点选时进入）
At(_hoverState, _choosingState, () => _view.IsSelected && _view.SelectionMode == SelectionMode.Targeted);

// Hover → Drag（None / Random / All 模式走现有拖拽路径）
At(_hoverState, _dragState, () => _view.IsDragging || (_view.IsSelected && _view.SelectionMode != SelectionMode.Targeted));

// Choosing → Idle（右键取消，卡牌回到手牌位置）
At(_choosingState, _idleState, () => !_view.IsSelected);

// OnConfirmed / OnCancelled 走 NotifyUsed() / NotifyCancelled() 直接 ForceSetState，
// 不走轮询标志位，消除竞态
```

**DropZone 检测**（CardView 静态方法）：

```csharp
public static bool IsPointerInPlayZone()
{
    // UGUI 方案：RectTransformUtility 判断鼠标是否在 PlayZone Image 区域内
    return RectTransformUtility.RectangleContainsScreenPoint(
        _playZoneRect, Mouse.current.position.ReadValue(), _camera);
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
      EventBus.Publish(EnterTargetMode { CardId = model.CardId })

  → CardPlayer 订阅 EnterTargetMode（EventBus）:
      source = GetModel(e.CardId).AsTargetSource()
      TargetSelector.Instance.BeginTargeting(source)
        ├─ GetValidTargets(source, _allTargets.Values)
        ├─ 遍历合法 Target: 查 _views 调 SetHighlight(HighlightState.Valid)
        └─ BezierArrows.Instance.Show(cardPos)

  玩家滑过/滑出节点:
      TargetView.OnPointerEnter → TargetSelector.Instance.OnTargetHovered(entityId)
        → 查 _views 调 SetHighlight(HighlightState.Focused)
      TargetView.OnPointerExit → TargetSelector.Instance.OnTargetExited(entityId)
        → SetHighlight(HighlightState.Valid)

  玩家左键点击合法节点:
      TargetView.OnPointerClick → TargetSelector.Instance.OnTargetClicked(entityId)
        → Finish(): SetHighlight(HighlightState.None) + BezierArrows.Hide() + OnConfirmed?.Invoke(result)

  → CardView 订阅 TargetSelector.OnConfirmed（C# event）:
      NotifyUsed() → ForceSetState(Idle) → PlayUseAnimation()
      // 卡停在 ChoosingState 的微浮位置播消失动画

  → CardPlayer 订阅 TargetSelector.OnConfirmed（C# event）:
      ExecuteCard(result)

  → CardView 动画结束:
      EventBus.Publish(CardUseAnimationFinished { CardView })

  → CardPlayer 订阅 CardUseAnimationFinished（EventBus）:
      HandManager.RemoveCard(cardModel) → CardViewPool.Release(cardView)
      // MVP: 动画瞬时，可直接在 OnConfirmed 后立即回收
```

### 4.2 取消

```
右键:
  CardView.IsSelected = false → FSM: Choosing → Idle（轮询 !IsSelected）
  ChoosingState.OnExit → EventBus.Publish(ExitTargetMode)

  → CardPlayer 订阅 ExitTargetMode（EventBus）:
      TargetSelector.Instance.Cancel()

空白处（Background Z 轴在 ITarget 之后，仅无 ITarget 命中时才触发）:
  BackgroundClickHandler.OnPointerClick → TargetSelector.Instance.Cancel()

不合法目标:
  TargetView.OnPointerClick → TargetSelector.Instance.OnTargetClicked(entityId)
    → 不在 _validTargets 中 → Cancel()

TargetSelector.Cancel():
  ├─ if (!_isSelecting) return  // 幂等保护
  ├─ 遍历 _validTargets: 查 _views 调 SetHighlight(HighlightState.None)
  ├─ BezierArrows.Instance.Hide()
  └─ OnCancelled?.Invoke()

→ CardView 订阅 TargetSelector.OnCancelled（C# event）:
    NotifyCancelled() → ForceSetState(Idle)（卡回到手牌位置）

→ CardPlayer 订阅 TargetSelector.OnCancelled（C# event）:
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

由现有机制覆盖：`CardViewHandler.IsOperating` 全局静态锁。ChoosingState 进入时设为 true，其他卡的 `CanvasGroup.blocksRaycasts` / `Image.raycastTarget` 在 `CardView.Update()` 中被禁用。

---

## 5. 通信机制

层次分两种：

| 通信方式 | 适用场景 | 示例 |
|----------|---------|------|
| **直接调用** | 强相关模块，同一系统内部 | TargetView → TargetSelector、TargetSelector → ITargetView、TargetSelector → BezierArrows |
| **C# event** | TargetSelector 对外发布结果，固定的已知消费者 | TargetSelector.OnConfirmed / OnCancelled → CardView + CardPlayer |
| **EventBus** | 跨系统松耦合通信 | CardView ↔ CardPlayer、HandManager ↔ 外部 |

### 5.1 直接调用

- `TargetView.OnEnable` → `TargetSelector.Instance.RegisterView(entityId, this)` — 注册表
- `TargetView.OnDisable` → `TargetSelector.Instance.UnregisterView(entityId)` — 注销
- `TargetView` → `TargetSelector.Instance.OnTargetHovered/Exited/Clicked(entityId)` — 传 int entityId
- `TargetSelector` → `view.SetHighlight(HighlightState)` — 查 `_views` 字典直接调 View
- `TargetSelector` → `BezierArrows.Instance.Show/Hide/UpdateEndPoint(...)`
- `CardPlayer` → `TargetSelector.Instance.BeginTargeting(source)` — 不需要传 allTargets
- `CardPlayer` → `TargetSelector.Instance.Cancel()`
- `BackgroundClickHandler` → `TargetSelector.Instance.Cancel()`

### 5.2 C# event（TargetSelector 发布）

```csharp
// TargetSelector
public event Action<TargetResult> OnConfirmed;
public event Action OnCancelled;

// CardView 订阅（方法驱动，不设 bool 标志位）
TargetSelector.Instance.OnConfirmed += _ => NotifyUsed();
TargetSelector.Instance.OnCancelled += _ => NotifyCancelled();

// CardPlayer 订阅
TargetSelector.Instance.OnConfirmed += ExecuteCard;
TargetSelector.Instance.OnCancelled += _ => { /* 无需处理 */ };
```

### 5.3 EventBus 事件（在 `Events.cs` 中新增）

```csharp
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

// —— ChoosingState 通知（CardView → CardPlayer）——
public struct EnterTargetMode : IEvent { public string CardId; }  // CardPlayer 用 CardId 查 model.AsTargetSource()
public struct ExitTargetMode : IEvent  { }

// —— CardView 动画回调 ——
public struct CardUseAnimationFinished : IEvent { public CardView CardView; }
```

---

## 6. 视觉接口（MVP：Debug）

### 6.1 ITargetView 高亮

已在 Section 2.3 定义接口。以下是 MVP 的 Debug 实现：

```csharp
// MVP Debug 实现 —— 改 UGUI Image 颜色
public class NodeTargetView : MonoBehaviour, ITargetView,
    IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [SerializeField] private int _entityId;
    [SerializeField] private Image _image;

    private void OnEnable()
        => TargetSelector.Instance?.RegisterView(_entityId, this);
    private void OnDisable()
        => TargetSelector.Instance?.UnregisterView(_entityId);

    // ── Pointer 事件 → 直接上报 TargetSelector（传 entityId）──
    public void OnPointerEnter(PointerEventData e)
        => TargetSelector.Instance.OnTargetHovered(_entityId);
    public void OnPointerExit(PointerEventData e)
        => TargetSelector.Instance.OnTargetExited(_entityId);
    public void OnPointerClick(PointerEventData e)
        => TargetSelector.Instance.OnTargetClicked(_entityId);

    // ── 高亮响应（单一入口）──
    public void SetHighlight(HighlightState state)
    {
        Debug.Log($"[TargetView] {_entityId} → {state}");
        _image.color = state switch
        {
            HighlightState.Valid   => Color.green,
            HighlightState.Focused => Color.yellow,
            _                      => Color.white
        };
    }
}
```

不同实体可有不同实现（Core 用粒子特效、Card 用边框颜色），但都实现 `ITargetView` 接口，TargetSelector 不关心具体类型。

### 6.2 卡牌可打出边框

```csharp
// CardViewHandler
public void SetPlayableBorder(bool playable)
{
    Debug.Log($"[CardView] PlayableBorder: {playable}");
    _image.color = playable ? Color.white : Color.gray;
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
[SerializeField] private SelectionMode _selectionMode = SelectionMode.None;
[SerializeField] private int _targetCount = 1;

public TargetType TargetType => _targetType;
public SelectionMode SelectionMode => _selectionMode;
public int TargetCount => _targetCount;
public bool RequiresTarget => _selectionMode == SelectionMode.Targeted;

// CardModel —— CardId 在实例化时自动生成，不依赖 Unity InstanceID
public class CardModel
{
    public string CardId { get; }        // 自动生成，生命周期内不可变
    public TargetType TargetType => _data.TargetType;
    public SelectionMode SelectionMode => _data.SelectionMode;
    public int TargetCount => _data.TargetCount;
    public bool RequiresTarget => _data.SelectionMode == SelectionMode.Targeted;

    public CardModel(CardDataSo data)
    {
        _data = data;
        CardId = System.Guid.NewGuid().ToString("N")[..8];  // 8 位短 ID
    }

    public ITargetSource AsTargetSource()
    {
        return new CardTargetSource
        {
            SourcePlayerId = OwnerPlayerId,
            TargetType = TargetType,
            RequiredCount = TargetCount,
        };
    }
}
```

### 7.1 为什么不用 Unity InstanceID

| 维度 | 自生成 CardId | Unity InstanceID |
|------|-------------|-----------------|
| 生命周期 | 跟随 Model，不随 GO 重建而变 | 每次 Instantiate 都变 |
| 对象池兼容 | CardViewPool 复用 View 时 ID 不变 | View 复用后 ID 彻底不同 |
| 逻辑层可用 | Model 创建即有，View 创建前可引用 | 必须有 GO 才有 |
| 可序列化 | 可存入存档/日志 | 不可持久化 |
| 可控性 | 格式、长度、生成策略可控 | Unity 黑盒 |

---

## 8. MVP 范围

| 项目 | MVP | 未来 |
|------|-----|------|
| SelectionMode | `None`、`Targeted` | `Random`、`All` |
| TargetType | `None`、`EnemyNode`、`SelfCore` | 其余枚举值 |
| 多目标 | 接口支持 `IReadOnlyList`，不实现 | MultiTarget 模式 |
| ITargetFilter 组合 | 接口保留，不实现 | 组合过滤链 |
| 卡牌高光 | Debug 接口 | shader/outline |
| 打出特效 | Debug 接口 | 动画/VFX |
| BezierArrows | 单目标箭头 | — |
| 非卡牌发起者 | 架构支持，不实现 | HeroPower 等 |
| CardViewPool | 完整实现 | — |
| CardId | GUID 自生成 | — |

---

## 9. 边界情况与已知风险

### 9.1 交互边界情况

| 边界情况 | 处理方式 |
|---------|---------|
| 拖拽无目标牌到节点上松手 | 只看鼠标是否在 PlayZone 内，不关心节点 |
| SingleTarget 模式下点中不合法节点 | TargetSelector.OnTargetClicked 内判断 → Cancel() |
| 右键在任何 ChoosingState 模式下 | ChooseCancelled = true → FSM 回 Idle + ExitTargetMode → CardPlayer 调 TargetSelector.Cancel() |
| 点击空白处 | BackgroundClickHandler（Z 轴在 ITarget 之后）→ TargetSelector.Cancel() |
| 卡牌从 Choosing 状态被外部 Disabled | `Any → Disabled` 优先，ChoosingState.OnExit 清理 |
| CardView 从池中取出复用 | Initialize() 重置所有标志位 + ForceSetState(Idle) |

### 9.2 CardViewPool 潜在 Bug 与修复

以下 3 个问题在 MVP（瞬时执行 + 单线程）中不会暴露，但在加动画或异步流程时会成为 Bug。**已在架构中预修复。**

#### Bug 1: Reset() 无条件清零静态 IsOperating 锁

```csharp
// 问题代码
public void Reset()
{
    _handler.SetOperating(false);  // 无条件清 IsOperating = false
    // ...
}
```

**触发场景**：Card A 正在 Hover 中（`IsOperating = true`），Card B 的 DOTween 动画结束触发 `CardViewPool.Release(cardB)` → `Reset()` → `SetOperating(false)` → Card A 的操作锁被意外打破，所有其他牌的 raycastTarget 恢复。

**根因**：`SetOperating(false)` 同时清除静态 `IsOperating` 和实例 `IsThisOperating`，释放的是别人的锁。

**修复**（已体现在设计代码中）：Reset 中加守卫，仅当自己是锁持有者时才清静态锁。

```csharp
public void Reset()
{
    _handler.KillAll();
    _handler.SetColor(Color.white);
    if (_handler.IsThisOperating)      // 只有自己持有锁时才清
        _handler.SetOperating(false);
    // ...
}
```

#### Bug 2: 事件订阅在 Awake，GO 禁用期间仍会触发

```csharp
// 问题代码
void Awake()
{
    TargetSelector.Instance.OnConfirmed  += _ => NotifyUsed();
    TargetSelector.Instance.OnCancelled  += _ => NotifyCancelled();
}
```

**触发场景**：CardView 在池中（`SetActive(false)`）时，另一张牌的目标选择完成 → `OnConfirmed` 触发 → 池中的 CardView 也收到回调 → `ForceSetState` + `PlayUseAnimation`。Update 不执行（GO 禁用），但状态已被 `ForceSetState` 改变。下次 Get 时状态可能不是 Idle。

**根因**：`Awake` 中订阅、从未取消。Lambda 表达式使 `-=` 不可能匹配。

**修复**（已体现在设计代码中）：订阅移到 `OnEnable/OnDisable`，使用方法引用确保 `-=` 可匹配。

```csharp
private void OnTargetConfirmed(TargetResult _) => NotifyUsed();
private void OnTargetCancelled() => NotifyCancelled();

void OnEnable()
{
    TargetSelector.Instance.OnConfirmed += OnTargetConfirmed;
    TargetSelector.Instance.OnCancelled += OnTargetCancelled;
}
void OnDisable()
{
    TargetSelector.Instance.OnConfirmed -= OnTargetConfirmed;
    TargetSelector.Instance.OnCancelled -= OnTargetCancelled;
}
```

#### Bug 3: `_model` 标记为 `readonly`，池复用无法更新

```csharp
// 问题代码
private readonly CardModel _model;
```

**根因**：`readonly` 字段只能构造函数赋值。池复用时 `Initialize(CardModel model)` 无法更新引用，`_model` 永远为 null 或指向第一个绑定的 Model。

**修复**（已体现在代码中）：去掉 `readonly`，`Initialize` 中赋值，`Reset` 中置 null。

### 9.3 CardView 作为 ITarget 时的 IsOperating 冲突

| 边界情况 | 处理方式 |
|---------|---------|
| CardView 作为 ITarget 时 IsOperating 冲突 | TargetSelector 激活期间，ITarget 类型的 CardView 需绕过 IsOperating raycastTarget 禁用。在 `CardView.Update()` 中加判断：`TargetSelector.Instance.IsSelecting && TargetSelector.Instance.IsValidTarget(this)`。MVP 不涉及，届时改造 |

---

## 10. 依赖关系

| 依赖方向 | 系统 | 说明 |
|---------|------|------|
| 输入 <- | S17 EventBus | CardView ↔ CardPlayer、HandManager 跨系统通信 |
| 输入 <- | S2 战场节点系统 | TargetSelector 通过 ITarget 接口查询合法目标 |
| 输入 <- | S5 能量系统 | CardPlayer.CanPlay 查费用 |
| 输出 -> | S4 卡牌效果引擎 | CardPlayer.ExecuteCard 执行效果 |
| 表现 <- | S15 卡牌视觉反馈 | ChoosingState / BezierArrows / PlayUseAnimation |
| 表现 <- | ITargetView | 各实体实现的高亮视觉（TargetSelector 直接调） |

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
| 2026-06-11 | V2 重构：ITargetSource/ITarget/ITargetView 三接口抽象、ChoosingState 精简、TargetSelector 独立（直接调 ITargetView + C# event 发布结果）、HandManager 拆解 + CardPlayer、CardViewPool 对象池、BackgroundClickHandler 取消、CardUsed 不进 Idle 原地动画、通信分层（直接调用 / C# event / EventBus） |
| 2026-06-11 | V2.1 修正：CardView 移除 ITargetSource（View 不持逻辑层数据）、bool 标志位改为 NotifyUsed/NotifyCancelled 方法驱动 FSM、TargetSelector 加 `_isSelecting` 幂等守卫 + `HashSet<ITarget>` O(1) 查找、ITarget 基于 EntityId 相等语义 |
