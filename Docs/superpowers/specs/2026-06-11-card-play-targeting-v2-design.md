# Card Play & Targeting V2 — 重构设计

**项目：** Cognitive Shot
**版本：** v2.1（注册表模式 + SelectionMode）
**状态：** Draft
**最后更新：** 2026-06-11

---

## 1. 重构动机

对 V1 的重构，解决三个架构问题 + 两个设计增强：

| # | 问题 | 根因 | 解决 |
|---|------|------|------|
| 1 | ChoosingState 管了射线检测+目标验证+箭头控制 | CardView 越界做了逻辑层的事 | ChoosingState 仅管自身视觉，选目标委托 TargetSelector |
| 2 | TargetResult 写死 NodeIds/CoreIds，INodeTarget 限定节点 | 数据层与实体类型耦合 | ITarget + ITargetSource 双接口抽象 |
| 3 | HandManager 集手牌管理+出牌调度于一身 | 一个类四个职责 | 拆为 HandManager（手牌生命周期）+ CardPlayer（出牌调度） |
| 4 | ITarget 持有 ITargetView → Selector → ITargetView 三角耦合 | 数据接口拖着视图引用 | 注册表模式：砍掉 ITarget.View，Selector 自己维护 entityId→View 映射 |
| 5 | TargetType 只有"可选什么"（WHAT），缺少"如何选"（HOW） | 二元 RequiresTarget 不够表达选择行为 | 新增 SelectionMode 枚举（None / Targeted / Random / All） |

核心原则：
- **CardView 是"操作转请求"的翻译层**，不做裁决
- **TargetSelector 独立于发起者**，卡牌/英雄技能/被动触发都可以用
- **强相关模块直接调用**（TargetView → TargetSelector ↔ ITargetView、BezierArrows）
- **跨系统通信用 EventBus**（CardView ↔ CardPlayer、TargetSelector 结果发布）

---

## 2. 核心抽象

### 2.1 ITargetSource — 谁想选目标

```csharp
public interface ITargetSource
{
    int SourcePlayerId { get; }
    TargetType TargetType { get; }
    int RequiredCount { get; }
    IEnumerable<ITargetFilter> ExtraFilters { get; }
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
    // 注意：不持有 ITargetView —— View 映射由 TargetSelector 注册表管理
}
```

### 2.3 HighlightState + ITargetView — 目标的视觉操作

```csharp
public enum HighlightState { None, Valid, Focused }

public interface ITargetView
{
    void SetHighlight(HighlightState state);
}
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
    EnemyNode, FriendlyNode, AnyNode,
    EnemyCore, SelfCore, AnyCore,
    CardInHand, CardOnField,  // 未来扩展
}
```

### 2.7 SelectionMode — 描述行为方式（HOW），与 TargetType 正交

```csharp
public enum SelectionMode
{
    None,       // 无需选择目标，打出即生效
    Targeted,   // 玩家通过点击指定选择目标
    Random,     // 系统随机从合法目标中选择
    All,        // 对所有合法目标生效（AOE）
}
```

| SelectionMode → | 进入 ChoosingState? | TargetSelector 激活? |
|-----------------|--------------------|--------------------|
| None | 否（走 Drag → PlayZone） | 否 |
| Targeted | 是（Hover → Choosing） | 是 |
| Random | 否（走 Drag，CardPlayer 程序化随机） | 否 |
| All | 否（走 Drag，CardPlayer 程序化 AOE） | 否 |

---

## 3. 组件职责与注册表模式

### 3.1 总览

```
CardPlayer (出牌调度，L3)
  └─ BeginTargeting(source) → TargetSelector

TargetSelector (目标选择中心，L3) — 单例
  ├─ 注册表 _allTargets: Dictionary<int, ITarget>      ← RegisterTarget / UnregisterTarget
  ├─ 注册表 _views:      Dictionary<int, ITargetView>   ← RegisterView / UnregisterView
  └─ 选择会话 → C# event 发布结果

TargetView (挂在可被选中的 GO 上，L6)
  ├─ OnEnable → RegisterView(entityId, this)
  ├─ OnDisable → UnregisterView(entityId)
  └─ IPointerXxx → TargetSelector.Instance.OnTargetXxx(entityId)  // 传 int

ChoosingState (CardView FSM 状态)
  └─ 仅卡牌自身视觉：微浮 + 放大。发 EnterTargetMode / ExitTargetMode。

BezierArrows (单例，L6)
  └─ 纯视觉：TargetSelector 直接调用 Show/Hide
```

### 3.2 注册表生命周期

```
战场初始化:
  NodeEntity.Awake → TargetSelector.RegisterTarget(nodeEntity)
  CoreEntity.Awake → TargetSelector.RegisterTarget(coreEntity)

TargetView 激活:
  OnEnable → TargetSelector.RegisterView(entityId, this)
  OnDisable → TargetSelector.UnregisterView(entityId)

CardView 作为 ITarget（未来）:
  CardViewPool.Get → Initialize → RegisterTarget
  CardViewPool.Release → Reset → UnregisterTarget
```

### 3.3 TargetSelector 核心逻辑

```csharp
public class TargetSelector : MonoBehaviour
{
    public static TargetSelector Instance { get; private set; }

    // 结果发布（C# event —— 固定的已知消费者）
    public event Action<TargetResult> OnConfirmed;
    public event Action OnCancelled;

    // 注册表
    private readonly Dictionary<int, ITarget> _allTargets = new();
    private readonly Dictionary<int, ITargetView> _views = new();

    // 注册表管理
    public void RegisterTarget(ITarget target)   => _allTargets[target.EntityId] = target;
    public void UnregisterTarget(int entityId)   => _allTargets.Remove(entityId);
    public void RegisterView(int entityId, ITargetView view) => _views[entityId] = view;
    public void UnregisterView(int entityId)     => _views.Remove(entityId);

    // 选择会话
    public void BeginTargeting(ITargetSource source)
    {
        _validTargets = TargetingFilter.GetValidTargets(source, _allTargets.Values);
        foreach (var t in _validTargets)
            if (_views.TryGetValue(t.EntityId, out var v))
                v.SetHighlight(HighlightState.Valid);
    }

    public void OnTargetHovered(int entityId)
    {
        // 还原上一个 hover → Valid，新 hover → Focused
        // entityId 不在 _validTargets 中则忽略
    }

    public void OnTargetClicked(int entityId)
    {
        // 在 _validTargets 中 → Finish + OnConfirmed
        // 不在 → Cancel
    }
}
```

---

## 4. 通信分层

| 通信方式 | 适用场景 | 示例 |
|----------|---------|------|
| **直接调用** | 强相关模块，同一系统内部 | TargetView → TargetSelector.OnTargetXxx(entityId)、TargetSelector → view.SetHighlight(state)、TargetSelector → BezierArrows |
| **C# event** | TargetSelector 对外发布结果，固定的已知消费者 | OnConfirmed → CardPlayer + CardView |
| **EventBus** | 跨系统松耦合通信 | EnterTargetMode/ExitTargetMode（CardView→CardPlayer）、CardUseAnimationFinished（CardView→CardPlayer） |

### 4.1 直接调用清单

- `TargetView.OnEnable` → `TargetSelector.Instance.RegisterView(entityId, this)`
- `TargetView.OnDisable` → `TargetSelector.Instance.UnregisterView(entityId)`
- `TargetView.OnPointerXxx` → `TargetSelector.Instance.OnTargetXxx(entityId)` — 传 int
- `TargetSelector` → `view.SetHighlight(HighlightState)` — 查 _views 字典
- `TargetSelector` → `BezierArrows.Instance.Show/Hide`
- `CardPlayer` → `TargetSelector.Instance.BeginTargeting(source)` — 不需要传 allTargets
- `BackgroundClickHandler` → `TargetSelector.Instance.Cancel()`

### 4.2 EventBus 事件

```csharp
// —— 出牌流程 ——
public struct CardPlayRequested : IEvent { public string CardId; }
public struct CardPlayed : IEvent       { public string CardId; }
public struct CardUseAnimationFinished : IEvent { public CardView CardView; }

// —— ChoosingState 通知（CardView → CardPlayer）——
public struct EnterTargetMode : IEvent { public string CardId; }
public struct ExitTargetMode : IEvent  { }

// —— 手牌变化 ——
public struct HandChanged : IEvent { public int CardCount; }
```

---

## 5. CardView 对象池与生命周期

### 5.1 CardViewPool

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

### 5.2 CardView: Initialize / Reset

```csharp
// 非 readonly —— 池复用时重新赋值
private CardModel _model;

public void Initialize(CardModel model)
{
    _model = model;
    CardId = model.CardId;
    SelectionMode = model.SelectionMode;

    IsDisabled = IsDragging = IsPointerOver = IsSelected = false;
    _fsm.ForceSetState(_idleState);
}

public void Reset()
{
    _handler.KillAll();
    _handler.SetColor(Color.white);
    if (_handler.IsThisOperating)        // 守卫：仅当自己是锁持有者时才清
        _handler.SetOperating(false);

    IsDisabled = IsDragging = IsPointerOver = IsSelected = false;
    _model = null;
}
```

### 5.3 事件订阅在 OnEnable/OnDisable（非 Awake）

```csharp
// 方法引用确保 += / -= 可正确匹配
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

### 5.4 FSM 转换（SelectionMode 感知）

```csharp
// Hover → Choosing: 仅 Targeted 模式
At(_hoverState, _choosingState, () => _view.IsSelected && _view.SelectionMode == SelectionMode.Targeted);

// Hover → Drag: None / Random / All 模式
At(_hoverState, _dragState, () => _view.IsDragging || (_view.IsSelected && _view.SelectionMode != SelectionMode.Targeted));

// Choosing → Idle: 右键取消
At(_choosingState, _idleState, () => !_view.IsSelected);
```

---

## 6. 交互流程

### 6.1 打出 Targeted 牌（点击 → 选目标 → 确认）

```
玩家点击手牌
  → FSM: Hover → Choosing
  → ChoosingState.OnEnter:
      Owner.SetChoosing() + EventBus.Publish(EnterTargetMode { CardId })

  → CardPlayer 订阅 EnterTargetMode:
      TargetSelector.BeginTargeting(source)
        ├─ GetValidTargets(source, _allTargets.Values)
        └─ 遍历: 查 _views → SetHighlight(HighlightState.Valid)

  玩家滑过/滑出:
      TargetView.OnPointerEnter → TargetSelector.OnTargetHovered(entityId)
        → 查 _views → SetHighlight(Focused)
      TargetView.OnPointerExit → TargetSelector.OnTargetExited(entityId)
        → 查 _views → SetHighlight(Valid)

  玩家左键点击合法节点:
      TargetView.OnPointerClick → TargetSelector.OnTargetClicked(entityId)
        → OnConfirmed?.Invoke(result)

  → CardView 订阅 OnConfirmed: NotifyUsed() → PlayUseAnimation()
  → CardPlayer 订阅 OnConfirmed: ExecuteCard(result)
  → 动画结束: CardUseAnimationFinished → HandManager.RemoveCard → CardViewPool.Release
```

### 6.2 取消

```
右键 / 空白处 / 不合法目标 → TargetSelector.Cancel()
  → Finish(): 遍历 _views → SetHighlight(None) + BezierArrows.Hide()
  → OnCancelled?.Invoke()

  → CardView: NotifyCancelled() → ForceSetState(Idle)
  → CardPlayer: 无需处理
```

### 6.3 打出无目标牌（None / Random / All 模式）

```
玩家拖拽到 PlayZone 松手
  → DragState.OnExit → CardPlayRequested { CardId }
  → CardPlayer: ExecuteCard(programmatic resolution for Random/All)
  → CardViewPool.Release
```

---

## 7. CardId 生成策略

CardModel 实例化时自动生成，不依赖 Unity InstanceID：

```csharp
public class CardModel
{
    public string CardId { get; }  // Guid.NewGuid().ToString("N")[..8]

    public CardModel(CardDataSo data)
    {
        _data = data;
        CardId = Guid.NewGuid().ToString("N")[..8];
    }
}
```

| 维度 | 自生成 CardId | Unity InstanceID |
|------|-------------|-----------------|
| 生命周期 | 跟随 Model | 每次 Instantiate 都变 |
| 对象池兼容 | 复用不变 | 复用后不同 |
| 逻辑层可用 | Model 创建即有 | 必须有 GO |
| 可序列化 | 可存入存档/日志 | 不可持久化 |

---

## 8. CardViewPool 潜在 Bug 与修复

| # | Bug | 根因 | 修复 |
|---|-----|------|------|
| 1 | Reset() 无条件清零静态 IsOperating 锁 | `SetOperating(false)` 同时清静态+实例 | 加 `if (_handler.IsThisOperating)` 守卫 |
| 2 | Awake 中订阅事件，GO 禁用期间仍触发回调 | Lambda 表达式 `+=` 后 `-=` 无法匹配 | 移到 OnEnable/OnDisable + 方法引用 |
| 3 | `_model` 标记为 `readonly`，池复用无法更新 | C# readonly 只能构造时赋值 | 去掉 readonly |

---

## 9. MVP 范围

| 项目 | MVP | 未来 |
|------|-----|------|
| SelectionMode | `None`、`Targeted` | `Random`、`All` |
| TargetType | `None`、`EnemyNode`、`SelfCore` | 其余枚举值 |
| CardId | GUID 自生成 | — |
| 多目标 | 接口支持 `IReadOnlyList`，不实现 | MultiTarget 模式 |
| 卡牌高光 | Debug 接口 | shader/outline |
| BezierArrows | 单目标箭头 | — |
| 非卡牌发起者 | 架构支持，不实现 | HeroPower 等 |
| CardView 作为 ITarget | 架构支持，不实现 | 手牌互选 |

---

## 10. 与原架构的关键差异

| 项目 | V2.0（旧） | V2.1（当前） |
|------|-----------|-------------|
| ITarget.View | 存在（三角耦合） | 移除（注册表模式） |
| ITargetView 方法 | ShowAsValid / ShowAsFocused / HideHighlight | SetHighlight(HighlightState) |
| TargetView → Selector | 传 ITarget 对象 | 传 int entityId |
| Selector → View | 通过 ITarget.View 迂回 | 查 _views 字典直调 |
| TargetView 注册 | Awake 中订阅 EventBus | OnEnable/OnDisable 注册/注销 |
| CardView 事件订阅 | Awake 中 lambda（无法取消） | OnEnable/OnDisable + 方法引用 |
| BeginTargeting 参数 | (source, allTargets[]) | (source) — 从 _allTargets 取值 |
| RequiresTarget | TargetType != None | SelectionMode == Targeted |
| SelectionMode | 不存在 | None / Targeted / Random / All |
| CardId | 未定义 | CardModel 构造时 GUID 自生成 |
| 通信：TargetView ↔ Selector | 全 EventBus | 直接调用 |

---

## 11. 验收标准

- [ ] CardView / ChoosingState 不包含射线检测代码
- [ ] ChoosingState 不直接调用 BezierArrows 或 TargetSelector
- [ ] TargetSelector 通过 ITargetSource + ITarget 工作，无 CardView 依赖
- [ ] TargetResult 使用接口引用，不绑定实体类型 string[]
- [ ] HandManager 不包含打牌/验证/效果执行逻辑
- [ ] CardPlayer 协调出牌流程
- [ ] CardView 使用 CardViewPool 创建/回收，Initialize/Reset 完整
- [ ] CardView 事件订阅在 OnEnable/OnDisable，不在 Awake
- [ ] Reset() 中 IsThisOperating 守卫正确
- [ ] _model 非 readonly，池复用可更新
- [ ] 拖拽无目标牌 → PlayZone → 打出成功
- [ ] 点击 Targeted 牌 → 箭头跟随鼠标 → 点击合法目标 → 打出成功 + 动画 + 回收
- [ ] 右键取消 → 清理高亮+箭头+FSM 回 Idle
- [ ] 点击空白处/不合法目标 → Cancel → FSM 回 Idle
- [ ] 卡牌高光/打出效果为 Debug 级别

---

## 变更日志

| 日期 | 变更 |
|------|------|
| 2026-06-11 | V2.0 初稿：基于 ITargetSource/ITarget 双抽象重构，ChoosingState 精简，TargetSelector 独立，HandManager 拆解，全 EventBus 通信 |
| 2026-06-11 | V2.1 重构：ITarget.View 移除 + 注册表模式、SelectionMode 枚举、TargetView entityId（不再持有 ITarget）、HighlightState 枚举统一、CardId 自生成、CardViewPool Bug 修复（IsThisOperating 守卫、OnEnable/OnDisable 事件管理、_model 去 readonly）、通信分层（TargetView → Selector 走直接调用而非 EventBus） |
