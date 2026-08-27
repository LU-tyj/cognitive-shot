---
title: InputManager / UIManager 交互与层级管理构思
status: draft
last_updated: 2026-08-25
last_published: null
related:
  - ../target/target-system-architecture.md
  - ../card/card-view-architecture.md
  - ../card/card-play-action-step-design.md
  - event-bus-system.md
  - ../card/card-ugui-view-design.md
---

# InputManager / UIManager 交互与层级管理构思

**项目：** Cognitive Shot
**版本：** v0.1（构思稿）
**状态：** Draft（待定——MVP 不落地，仅记录构思）
**最后更新：** 2026-08-25

---

## 1. 背景与问题

目标选择系统（target-system-architecture.md）的落地暴露出两类跨视图的横切问题：

1. **交互开关分散**：当前交互管控散落多处——`CardHandler.IsOperating` 防穿透全局锁（card-view-architecture.md）、选择会话中视图 raycastTarget 接管（v5.0 由 `SetInteractState` 内收拢）、CardView FSM 状态标志。多个系统各自开关，缺乏统一的"当前谁可以接受输入"视图；
2. **Canvas 层级手工配置**：SelectionMask Canvas 的 SortingOrder 需手工保证"背景与 View 之间"（target-system-architecture.md §3.2）；卡牌 Canvas、战场 Canvas、弹窗层级无统一管理，场景接线易错。

构思方向（用户指示）：**InputManager 统一开关交互，UIManager 统一调整 Canvas 的覆盖级关系**。二者**均为待定**——MVP 阶段仍由 v5.0 的 `InteractState` + 既有 Canvas 结构承担，本文件仅记录简单方案构思供后续讨论。

---

## 2. InputManager 构思

### 2.1 职责

全局交互门：回答"当前玩家输入应当被谁消费"。不替代视图内部状态机（CardView FSM、InteractState 保留），而是其上的一层全局门。

### 2.2 分层模型：全局门 × 视图态

```
InputManager（全局交互门，跨视图）
  · 当前交互模式：Normal / CardOperating / TargetSelecting / Modal
  · 视图查询：CanReceiveInput(view) = 模式允许 && 视图自身状态允许
        │
        ▼
视图自身交互态（既有机制，不迁移到 InputManager）
  · CardView FSM（Idle/Hover/Drag/Choosing/Disabled）
  · InteractState（v5.0 D38：Normal/Dimmed/Highlighted，由 adapter 设定）
```

**两层正交**：全局模式回答"现在是什么阶段"（Modal 打开时全体禁交互）；视图态回答"这个视图自己此刻能不能/该不该响应"。InputManager 不读 FSM 标志、不摸视图状态（与既有 Facade/FSM 解耦原则一致）。

### 2.3 模式切换（事件驱动）

```csharp
public enum InputMode
{
    Normal,           // 常态
    CardOperating,    // 卡牌动画/拖拽中（防穿透窗口期）
    TargetSelecting,  // 目标选择会话中（TargetingSessionStarted/Ended 联动）
    Modal,            // 弹窗/确认框（未来）
}

public class InputManager : SceneSingleton<InputManager>
{
    public InputMode Current { get; }

    public void Enter(InputMode mode);   // 幂等进入；来源经事件（不直调视图）
    public void Exit(InputMode mode);

    // 视图查询入口：视图自身指针事件中判断"我该不该响应这次输入"
    public bool CanReceiveInput(InputLayer layer);
}
```

- 切换来源：`TargetingSessionStarted/Ended`（EventBus）→ Enter/Exit(TargetSelecting)；CardView 动画周期 → CardOperating；Modal 打开/关闭 → Modal（未来）。
- **模式栈**（构思倾向）：`CardOperating` 与 `TargetSelecting` 可能嵌套，用栈而非单标志（LIFO 恢复）；MVP 若无嵌套场景可退化为单标志。
- 与操作锁的关系：`CardView.IsOperating` 静态锁已于 2026-08-25 删除（target-system-architecture.md §3.3 D3 决议）——防穿透由 UGUI 自上而下命中 + ElevateSorting + raycastPadding 承担；本构思的 CardOperating 模式不再有"迁移锁"的对象，如需引入只解决未来新场景（模态打断等）。

### 2.4 MVP 边界

- **不落地 InputManager**；v5.0 的 InteractState（D38）+ 既有 IsOperating 锁继续承担现状；
- 落地时机：出现"Modal 打断选择会话""多个并发交互源"等场景时再实施。

---

## 3. UIManager 构思

### 3.1 职责

Canvas 层级注册表：把 SortingOrder 的"层"命名化、集中化，替代散落的魔术数字与手工配置。

### 3.2 层级常量与 API

```csharp
public enum CanvasLayer
{
    Background = 0,     // 场景背景
    BattleField = 100,  // 战场（节点/叠层/核心）
    Mask = 200,         // 选择会话遮罩（v5.0 D37：背景与 View 之间）
    Hand = 300,         // 手牌
    Popup = 400,        // 弹窗/确认框（未来）
}

public class UIManager : SceneSingleton<UIManager>
{
    // 注册：场景中 Canvas 声明自己属于哪个层，UIManager 统一赋 SortingOrder
    public void Register(Canvas canvas, CanvasLayer layer);
    public void Unregister(Canvas canvas);

    // 层级调整（如临时提升某 Canvas），走 UIManager 而非各系统手改 sortingOrder
    public void OverrideOrder(Canvas canvas, int sortingOrder);
    public void RestoreOrder(Canvas canvas);
}
```

- SelectionMask（v5.0）注册为 `CanvasLayer.Mask`——"背景与 View 之间"的层级约束由枚举顺序天然保证，场景接线不再手填数字；
- 各 Canvas 的**渲染排序**仍走各自 sortOrder 体系（卡牌 SortingOrder 不经过 UIManager），UIManager 只管 **Canvas 级覆盖关系**；
- 多场景复用：每场景各自注册（SceneSingleton 语义），与 TargetSelector 的跨场景策略一致。

### 3.3 MVP 边界

- **不落地 UIManager**；Mask Canvas 的 SortingOrder 由 Editor 接线时手工配置（v5.0 实施步骤沿用此方式）；
- 落地时机：Canvas 数量增多、层级冲突实际发生时再实施。

---

## 4. 与目标选择系统的关系总览

```
                    ┌──────────────┐
   EventBus ───────►│ InputManager │◄─── 全局交互门（待定，MVP 不落地）
  SessionStarted    │  (待定)      │
                    └──────┬───────┘
                           │ CanReceiveInput 查询
        ┌──────────────────┼──────────────────┐
        ▼                  ▼                  ▼
   CardView FSM      InteractState      Modal 弹窗
   （既有）           （v5.0 D38，adapter 设定，视图自渲染）
```

```
   UIManager（待定）── CanvasLayer 枚举 ──► SortingOrder 统一赋值
        · Mask = 背景与 View 之间（v5.0 D37 的层级约束）
```

---

## 5. 文件清单（未来落地时）

| 操作 | 文件 | 内容 |
|------|------|------|
| 新增 | `Assets/Scripts/Infrastructure/Input/InputManager.cs` | 全局交互模式 + 查询（§2） |
| 新增 | `Assets/Scripts/Infrastructure/UI/UIManager.cs` | Canvas 层级注册表（§3） |
| 修改 | 各 View / Canvas 挂载点 | 接入查询与注册（迁移 IsOperating 锁语义） |

MVP 无文件变更。

---

## 6. 待讨论点

| # | 问题 | 候选方案 |
|---|------|---------|
| A | 模式栈 vs 单标志 | 栈（支持嵌套：选择会话中开 Modal）vs 单标志（MVP 无嵌套，简单）；构思倾向栈，落地时按需 |
| B | IsOperating 锁迁移 | **已解答（2026-08-25）**：锁已删除（D3），无迁移对象；InputManager 若落地只解决新增场景（Modal 打断会话等） |
| C | UIManager 是否管理卡牌内 SortingOrder | 不管（Canvas 级 vs 元素级分离，§3.2）；若未来出现卡牌跨 Canvas 排序需求再评估 |
| D | 落地时机 | 两者均为待定：出现 Modal 打断会话 / Canvas 层级冲突时触发，不提前实现 |

---

## 7. 变更日志

| 日期 | 变更 |
|------|------|
| 2026-08-25 | v0.1 构思稿：InputManager（全局交互门：Normal/CardOperating/TargetSelecting/Modal 模式 + 全局门×视图态分层 + 事件驱动切换）、UIManager（CanvasLayer 枚举 + 注册表统一 SortingOrder，Mask 层约束天然保证）、MVP 均不落地（InteractState + 既有 Canvas 结构承担）、落地触发条件与待讨论点 |
| 2026-08-25 | v0.2：IsOperating 锁删除同步（D3 决议）——§2.3 锁关系表述与 §6-B 更新（无迁移对象）；MVP 边界不变 |
