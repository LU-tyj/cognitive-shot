# CardView 架构设计文档

**项目：** Cognitive Shot
**版本：** v2.0（重构）
**状态：** Implemented
**最后更新：** 2026-06-06

---

## 1. 概述

本文档描述 CardView 重构后的完整架构。目标是将当前 403 行的单体 CardView 拆分为职责清晰的组件，以 **MVC + 数据与行为分离** 为设计原则，提升可测试性、扩展性和可维护性。

### 架构总览

```
CardDataSO (ScriptableObject)          ← 静态卡牌模板
  └─ ToModel() ──┐
                  ▼
CardModel (纯C#)                       ← 运行时本体
  ├─ CardDataSO _data                  ← 模板引用
  ├─ CardZone CurrentZone              ← 所在区域枚举
  ├─ List<IModifier> Modifiers         ← 运行时修饰符
  └─ 计算属性: EffectiveCost / ...    ← 基础值 + Modifier 叠加
                  │
                  │ CardZone 决定是否显示 View
                  ▼
CardView (MB, 卡牌 Prefab 上)          ← 视觉壳 + 输入接收
  ├─ bool 标志位 (IsDragging 等)       ← 输入状态事实，FSM 读取
  ├─ CardViewHandler (MB)              ← 可复用显示组件
  └─ CardViewFSM (纯C#)               ← 状态机，读取 View bool
        │
        │ 每个 State 只持有 View 引用，不依赖 FSM / Handler
        │
        ├─ IdleState                    ← OnEnter → View.SetIdle()
        ├─ HoverState                   ← OnEnter → View.SetHover()
        ├─ DragState                    ← OnEnter → View.SetDrag()
        ├─ ChoosingState                ← OnEnter → View.SetChoosing()
        └─ DisabledState                ← OnEnter → View.SetDisabled()
```

---

## 2. 设计原则

**MVC 角色分配：**

| 角色 | 组件 | 类型 | 说明 |
|------|------|------|------|
| Model | CardModel | 纯 C# | 运行时数据本体，不依赖 Unity |
| Model | CardDataSO | ScriptableObject | 静态配置模板 |
| View | CardView + CardViewHandler | MB | 视觉表现，不包含游戏逻辑 |
| Controller | CardViewFSM + States | 纯 C# | 状态管理，不直接访问 Unity 输入 |

**核心边界规则：**

```
CardView 写标志位  →  FSM 读标志位做决策  →  State.OnEnter 调 View.SetXxx()
     ✅                    ✅                          ✅

State 持有 FSM 引用       →  ❌ 越界（State 不需要知道 FSM）
State 持有 Handler 引用   →  ❌ 越界（State 不需要知道 Handler）
CardView 读 FSM 状态做决策  →  ❌ 越界
CardView 访问 CardModel     →  ❌ 越界（View 不应知 Model）
```

---

## 3. 组件详细设计

### 3.1 CardDataSO（ScriptableObject）

静态卡牌配置模板，策划在 Inspector 中编辑。

```
字段:
  - Name, Description         文字信息
  - BaseCost, BaseDamage      基础数值
  - ArtReference              美术资源引用
  - Effects[]                 效果列表（含 TargetType）

方法:
  + ToModel() → CardModel     工厂方法，创建运行时 Model 实例

属性派生:
  + RequiresTarget → bool     Effects.Any(e => e.TargetType != Self)
```

**职责边界：** 只存"这张卡牌是什么"的模板数据。不存任何运行时状态。

### 3.2 CardModel（纯 C#）

卡牌的运行时本体。每张卡牌在游戏中的唯一数据表示。

```
字段:
  - CardDataSO _data          模板引用
  - CardZone   CurrentZone    当前所在区域 (Hand / Field / Graveyard / Deck / Exile)
  - int        OwnerId        所属玩家
  - List<IModifier> Modifiers 当前生效的修饰符

计算属性:
  + EffectiveCost             基础费用 + CostModifier 叠加
  + EffectiveDamage           基础伤害 + DamageModifier 叠加
  + RequiresTarget → bool     delegate to _data

方法:
  + AddModifier(IModifier)
  + RemoveModifier(IModifier)
```

**职责边界：** 只存数据 + 计算属性。不持有 GameObject 引用，不触发 UI 更新。

**Modifier 模式（替代 ECS Component）：**
- 每个 Modifier 有 Source（来源卡牌/效果）、Delta（修正值）、ExpireCondition（何时移除）
- `EffectiveCost = _data.BaseCost + Modifiers.OfType<CostModifier>().Sum(m => m.Delta)`
- 相比 ECS Component 拆分，Modifier 更贴合卡牌游戏"固定属性集 + 临时修正"的领域模型

### 3.3 CardView（MonoBehaviour）

卡牌的视觉表现，挂载在卡牌 Prefab 上。实现 Unity 输入接口。是 State 唯一知道的对象。

```
引用:
  - CardViewHandler _handler   显示组件（SetColor / DOTween 等）
  - CardViewFSM     _fsm      状态机
  - CardModel       _model    运行时数据（仅绑定，不直接读）
  - CanvasGroup     _canvasGroup   raycast 控制 + 淡入淡出
  - Image           _image     卡牌图像（UGUI 渲染）

── 输入状态标志位（internal，FSM 可读）──
  组① CardView 自己的 IPointer* 事件写入:
    IsPointerOver     OnPointerEnter → true, OnPointerExit → false
    IsDragging        OnBeginDrag → true,  OnEndDrag → false
    IsSelected        OnPointerClick 切换
    ActivatedByDrag   OnBeginDrag → true, OnEndDrag / Cancel → false

  组② 外部系统写入:
    IsDisabled        外部禁用卡牌（EventBus / BattleManager）
    IsOverValidSlot   DropZone 通知鼠标在合法区域上
    IsPlayRequested   出牌确认后的回调置位

  组③ 内部状态:
    IsChoosing        SetChoosing() 写 true, ClearChoosing() 写 false
    ChooseCancelled   右键取消脉冲（Update 检测，FSM 消费后当帧清零）

── 数据派生（从 CardDataSO 读取，非外部写入）──
    RequiresTarget    Effects 中有非 Self 目标类型 → true

── 公开方法（State 调用）──
  SetIdle()           内部 KillAll → 缩放回 1,1,1 + 移回原位 + 旋转回原位 + 排序回基础值
  SetHover()          内部 KillAll → 放大 1.25x + 上移 0.4 + 排序 99 + 设置操作锁
  ClearHover()        释放操作锁
  SetDrag()           内部 KillAll → 放大 1.1x + 旋转归零 + 排序 99 + 设置操作锁
  ClearDrag()         内部 KillAll + 释放操作锁
  SetChoosing()       内部 KillAll → 同 Hover + 显示 BezierArrows + IsChoosing = true
  ClearChoosing()     隐藏箭头 + 清零拖拽/选中标志
  SetDisabled()       内部 KillAll → 同 Idle + 置灰
  ClearDisabled()     取消置灰
  FollowMouse()       RectTransform 跟随鼠标（屏幕空间，无需坐标转换）
  KillAllAnimations() 委托给 Handler.KillAll()

── 输入接口实现（IPointerEnter/Exit/Click/BeginDrag/Drag/EndDrag）──
  仅写组①标志位。不读 FSM 状态，不直接操作 Handler，不触发状态切换。
```

**职责边界：** 
- ✅ 持有输入状态标志位（输入事实的记录者）
- ✅ 提供视觉表现封装方法（每个方法内部自包含：KillAll + 动画 + 标志位管理）
- ✅ 接收 Unity 输入事件
- ❌ 不读 FSM 状态做决策
- ❌ 不知道 Model 存在（RequiresTarget 是数据绑定时的快照）
- ❌ 不包含游戏逻辑

### 3.4 CardViewHandler（MonoBehaviour）

可复用的显示原语组件。与具体卡牌逻辑解耦，也可服务于战场节点等其他可显示对象。

```
公开方法:
  SetColor(Color)              设置卡牌颜色
  PlayMoveAnim(Vector2, dur)   DOTween 移动（anchoredPosition）
  PlayScaleAnim(Vector3, dur)  DOTween 缩放
  PlayRotateAnim(Vector3, dur) DOTween 旋转
  KillAll()                    中断所有动画
  SetOperating(bool)           全局操作锁管理

静态:
  IsOperating → bool           任意对象是否正在操作中（防穿透）
```

**职责边界：** 只做"显示原语"。不关心为什么移动/缩放，只负责执行动画。

### 3.5 CardViewFSM（纯 C#，继承 BaseStateMachine）

状态机的所有者，负责状态定义和转换条件注册。State 只持有 View 引用，不依赖 FSM。

```
状态实例:
  IdleState, HoverState, DragState, ChoosingState, DisabledState

构造:
  CardViewFSM(CardView view, CardViewHandler handler)
    View    = view;      ← 仅 FSM 自身读标志位用
    Handler = handler;   ← 仅 FSM 自身需要时用

    Idle     = new IdleState(view);       ← State 只收 View
    Hover    = new HoverState(view);
    Drag     = new DragState(view);
    Disabled = new DisabledState(view);
    Choosing = new ChoosingState(view);

方法:
  RegisterTransitions()   At / Any 声明式注册所有转换条件
```

**转换条件（集中注册，一目了然）：**

```
At(Idle, Hover):    IsPointerOver && !IsDragging && !IsDisabled
At(Hover, Idle):    !IsPointerOver && !IsDragging && !IsSelected
At(Hover, Drag):    !RequiresTarget && (IsDragging || IsSelected)
At(Hover, Choosing): RequiresTarget && (IsDragging || IsSelected)
At(Drag, Idle):     !IsDragging && !IsSelected && !IsPlayRequested
At(Choosing, Idle): !IsChoosing
Any(Disabled):      IsDisabled
At(Disabled, Idle): !IsDisabled
```

`RequiresTarget` 从 CardDataSO 派生，不需要外部写入——卡牌效果的目标类型在数据层面就已确定。

### 3.6 CardViewState（抽象基类）

State 只做一件事：**将"进入/退出某状态"翻译为调用 View 的对应方法。** 不依赖 FSM，不依赖 Handler。

```csharp
public abstract class CardViewState : IState
{
    protected readonly CardView View;

    protected CardViewState(CardView view) => View = view;

    public virtual void OnEnter()     { }
    public virtual void OnUpdate()    { }
    public virtual void OnFixedUpdate() { }
    public virtual void OnExit()      { }
}
```

**设计要点：**
- 构造函数只收 `CardView`，不收 FSM 或 Handler —— State 不需要知道谁在驱动它
- `OnEnter` 是空操作 —— KillAll 由 `View.SetXxx()` 内部自行处理，因为"清旧动画"是 View 表现层的职责，不是 State 的职责
- 子类的工作：`OnEnter` 调 `View.SetXxx()`，`OnExit` 调 `View.ClearXxx()`，`OnUpdate` 按需调 `View.FollowMouse()` 等

**State 需要的方法（全部由 CardView 提供）：**

| State | OnEnter | OnUpdate | OnExit |
|-------|---------|----------|--------|
| IdleState | `View.SetIdle()` | — | — |
| HoverState | `View.SetHover()` | — | `View.ClearHover()` |
| DragState | `View.SetDrag()` | `View.FollowMouse()` | `View.ClearDrag()` |
| ChoosingState | `View.SetChoosing()` | 检测取消 | `View.ClearChoosing()` |
| DisabledState | `View.SetDisabled()` | — | `View.ClearDisabled()`

### 3.7 State 实现示例

```csharp
// HoverState — 极简：OnEnter 一行，OnExit 一行
public class HoverState : CardViewState
{
    public HoverState(CardView view) : base(view) { }

    public override void OnEnter() => View.SetHover();
    public override void OnExit()  => View.ClearHover();
}

// DragState — OnUpdate 中跟手移动
public class DragState : CardViewState
{
    public DragState(CardView view) : base(view) { }

    public override void OnEnter()  => View.SetDrag();
    public override void OnUpdate() => View.FollowMouse();
    public override void OnExit()   => View.ClearDrag();
}

// ChoosingState — OnUpdate 中检测右键取消
public class ChoosingState : CardViewState
{
    public ChoosingState(CardView view) : base(view) { }

    public override void OnEnter() => View.SetChoosing();

    public override void OnUpdate()
    {
        if (View.ChooseCancelled)
            View.ClearChoosing();
    }

    public override void OnExit() => View.ClearChoosing();
}

// IdleState — 最简单的状态
public class IdleState : CardViewState
{
    public IdleState(CardView view) : base(view) { }
    public override void OnEnter() => View.SetIdle();
}

// DisabledState
public class DisabledState : CardViewState
{
    public DisabledState(CardView view) : base(view) { }
    public override void OnEnter() => View.SetDisabled();
    public override void OnExit()  => View.ClearDisabled();
}
```

**对比旧方案：**

| | 旧方案（State 依赖 FSM） | 新方案（State 只依赖 View） |
|------|------|------|
| 构造函数 | `HoverState(CardViewFSM fsm)` | `HoverState(CardView view)` |
| OnEnter 实现 | `Handler.ScaleTo(1.25f) + MoveTo(...) + SetSorting(99) + SetOperating(true)` | `View.SetHover()` |
| 依赖 | FSM → View → Handler 全链条 | 仅 View |
| 可测试性 | 需 mock FSM + View + Handler | 只需 mock CardView |
| 新增状态 | 理解 Handler API 细节后才能写 | 调 View 的一个方法即可 |

---

## 4. 转换条件统一化

### 问题

旧方案用 14 个 bool 标志位分 3 组写入规则，新增转换需要：加 bool → 定写入规则 → 写 lambda → 确保不冲突。

### 方案

**三要素归一：**

| 规则 | 说明 |
|------|------|
| ① 标志位在 CardView | 作为输入事实，由 IPointer* 事件写入。FSM 通过 `View.IsDragging` 读取 |
| ② 声明式集中注册 | 所有 `At(from, to, condition)` 在 CardViewFSM.RegisterTransitions() 一处 |
| ③ State 调命名方法 | `View.SetDrag()` 而非 `Handler.ScaleTo(1.1f) + RotateTo(0) + SetSortingOrder(99)...` |

**对比：**

| | 旧方案 | 新方案 |
|------|------|------|
| 标志位位置 | CardView 14 个 bool | CardView 中，分组明确 |
| 状态操作 View | Handler.ScaleTo / MoveTo 散落各 State | View.SetHover() 一处封装 |
| 新增状态 | 改 CardView + 加 State + 改 FSM | 加 State + RegisterTransitions 加一行 |
| 调试转换 | 需同时看 3 处标志位状态 | 在 FSM 打断点即可 |

---

## 5. 防穿透机制

保留现有的双层防护：

- **第一层（Raycast 阻断）：** CardHandler.IsOperating 全局锁 → CardView.Update() 关闭非操作卡的 `CanvasGroup.blocksRaycasts` / `Image.raycastTarget`，GraphicRaycaster 穿透到下层 Canvas
- **第二层（软件）：** CardView.CurrentCardView 静态单例作为同帧兜底

重构后该机制不变，逻辑封装在 CardHandler.SetOperating() 和 CardView.Update() 中。

---

## 6. 依赖关系

```
CardDataSO (L2 数据层)
    │
CardModel (L2 数据层)           ← 依赖 CardDataSO
    │
CardView (L6 表现层)            ← 不依赖 Model（通过外部绑定）
    ├─ CardViewHandler (L6)     ← 可复用于其他对象
    └─ CardViewFSM (L6)         ← 依赖 BaseStateMachine (L1)
```

**在系统索引中：** 本文档属于 S15 卡牌视觉反馈（L6 表现层），依赖 S17 EventBus（用于 IsDisabled / IsPlayRequested 通知）。

---

## 7. 扩展点与后续工作

| 优先级 | 项目 | 说明 |
|--------|------|------|
| 高 | CardViewInput 分离 | 将 IPointer* 实现从 CardView 抽出到独立的 CardViewInput 组件，通过 UnityEvent 或 C# event 通信 |
| 高 | CardViewFactory | 独立纯 C# 工厂类，根据 CardModel.CardZone 从对象池创建/回收 CardView |
| 中 | EventBus 集成 | IsDisabled / IsPlayRequested 等外部信号改为通过 EventBus 发送，解除直接方法调用 |
| 低 | CardViewController | 当 Model ↔ View 协调逻辑增多时，提取 Controller 中介层 |

---

## 8. 验收标准

- [ ] CardView 行数 < 250 行（从当前 403 行减少）
- [ ] FSM 转换条件全部在 CardViewFSM.RegisterTransitions() 中可见
- [ ] 所有 State 构造函数只收 `CardView`，不依赖 FSM 或 Handler
- [ ] 所有 State 的 OnEnter ≤ 1 行代码（调 View.SetXxx()）
- [ ] View 的每个 SetXxx() 方法内部自包含：KillAll + 动画 + 标志位管理
- [ ] 新增一个视觉状态（如 "Played"）只需：加 State 类 + 加一行 RegisterTransitions + 加 SetPlayed/ClearPlayed 方法
- [ ] CardModel 可脱离 Unity 进行单元测试
- [ ] CardViewFSM 可脱离 Unity 进行单元测试（依赖 BaseStateMachine）
- [ ] 现有 5 个状态（Idle/Hover/Drag/Choosing/Disabled）行为与重构前一致

---

## 变更日志

| 日期 | 变更 |
|------|------|
| 2026-06-05 | 初稿：方案 A 架构设计完成 |
