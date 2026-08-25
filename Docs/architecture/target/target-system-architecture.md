---
title: TargetSystem 目标选择系统架构设计
status: reviewing
last_updated: 2026-08-25
last_published: null
related:
  - ../card/card-play-targeting-design.md
  - ../card/card-play-action-step-design.md
  - ../card/cost-system-architecture.md
  - ../card/card-manager-architecture.md
  - ../card/card-ugui-view-design.md
  - ../battlefield/battlefield-architecture.md
  - ../infrastructure/input-ui-management-design.md
  - ../../gdd/systems/03-battlefield-node-system.md
  - ../../gdd/systems/04-card-system.md
  - ../../plan/2026-08-21-target-selector-revision.md
---

# TargetSystem 目标选择系统架构设计

**项目：** Cognitive Shot
**版本：** v5.1
**状态：** Reviewing（待确认后实施）
**最后更新：** 2026-08-25

---

## 1. 概述

### 1.1 背景与定位

本文件是目标选择系统的新架构规格，**取代** `plan/2026-08-21-target-selector-revision.md`（v4.0，保留于 `plan/` 作为决策 D1-D35 的历史记录）。v5.0 在 v4.0 基础上大幅简化视觉与输入方案。

v4.0 的难点：既要让 Target 利用背景暗化、又要管理显示层级，导致 Mask 与卡牌 SortingOrder 冲突、Arrow/Dim 双模式与悬停机制分叉、Mask 自定义射线放行等复杂设计。

v5.0 的核心思想（用户确认）：**把背景与 Target 分离**——

- **Mask 只管背景**：全屏暗色层，位于背景与 View 之间（SortingOrder），点击 = 取消选择；
- **Target 的输入与视觉由各 View 内部实现**：Target 系统（Adapter）设定视图的 InteractState——非法 → 暗化 + 吞点击（Q2）；合法 → 高亮 + 点击上报；
- **显示方案由发起方传入的 `TargetingReason` 决定**（归根结底是是否开启箭头与 Mask）。

### 1.2 视觉需求（v5.0）

| # | 需求 |
|---|------|
| 1 | 代价消耗选择时：高亮手牌中合法的卡牌 |
| 2 | 效果选择且 TargetNum == 1：箭头指向 |
| 3 | 效果选择且 TargetNum != 1：不显示箭头，直接点选 |
| 4 | 背景以及不合法的目标暗化 |
| 5 | 无消耗的目标选择（子弹；未来扔药水）：不需要 Mask |

### 1.3 实施现状（2026-08-25 核实）

| 部分 | 状态 |
|------|------|
| 协议层 v3.0（ITarget 纯身份 / ITargetSource / TargetConstraint / TargetType / AreaShape / HighlightState / TargetResult） | ✅ 已落地（TargetConstraint 仍为单 `RequiredSuit`，D34 未实施） |
| TargetSelector | ⚠️ 仍为旧实现：实体/视图注册表 + SetHighlight 驱动，引用未实现的 `TargetingFilter`/`TargetEqualityComparer`（重构中途） |
| TargetResolver / Adapter / SelectionMask / CoreView / CostSystem / PaymentSession / ScreenPointGridMapper | ❌ 未实现 |
| CardPlayer | ⚠️ TODO 骨架（订阅与 BeginTargeting 调用均为注释） |
| ChoosingState | ⚠️ 现状仍直调 `TargetSelector.ShowArrow/HideArrow`（v4.0 §5.10 已定移除，未实施） |
| UniTask | ✅ 项目已引入（com.cysharp.unitask） |

---

## 2. 显示方案总表（v5.0 核心）

TargetSelector 按 `TargetingReason` + 请求形状 + `HasCost` 推导显示方案：

| TargetingReason | 条件 | HasCost | 箭头 | Mask | 视图表现 |
|-----------------|------|:-------:|:----:|:----:|----------|
| Cost | 恒为 CardInHand 手牌选择 | ✓ | ✗ | ✓ | 合法手牌高亮；非法手牌暗化 + 吞点击；背景暗化 |
| Effect | RequiredCount == 1（瞄准） | ✓ | ✓ | ✓ | 非法目标暗化（点击吞掉）；悬停节点反馈；箭头从发动物指向鼠标 |
| Effect | RequiredCount == 1（子弹） | ✗ | ✓ | ✗（需求 5） | 无背景暗化；非法目标暗化（点击吞掉）；悬停节点反馈；箭头指向 |
| Effect | RequiredCount > 1（急袭） | ✓ | ✗ | ✓ | 非法目标暗化（点击吞掉）；合法目标可点选；点满确认 |

**Mask 判定（2026-08-25 Q1 决议）**：请求携带 `HasCost` 标志——`ShouldEnableMask(reason, hasCost) = reason == Cost || hasCost`（§3.1）。MVP 中**子弹**（GDD v2.10 子弹即卡牌）为唯一无代价效果卡：Effect 会话无 Mask、仅箭头；其余效果卡均有代价（扫视/烟雾弃 1、瞄准弃 2、地雷/照明弹弃 1 色、急袭弃 2，见 GDD §4.6）→ Mask 开。未来扔药水（需求 5）同子弹路径。

---

## 3. 核心机制

### 3.1 TargetingReason（D36）

```csharp
/// <summary>选择会话的发起原因。由异步会话发起方（ActionStep，D40）传入，
/// TargetSelector 据此决定显示方案（归根结底是是否开启箭头与 Mask）。</summary>
public enum TargetingReason
{
    Cost,     // 代价支付选择：高亮手牌合法卡、无箭头、Mask 暗化背景
    Effect,   // 效果目标选择：RequiredCount==1 → 箭头；>1 → 直接点选
}
```

显示方案判定（TargetSelector 内纯函数）：

```csharp
// 箭头：仅 Effect 且单目标（需求 2/3）
public static bool ShouldShowArrow(TargetingReason reason, ITargetSource source)
    => reason == TargetingReason.Effect && source.RequiredCount == 1;

// Mask：代价选择恒开，或效果卡有代价（2026-08-25 Q1 决议：请求携带 HasCost 标志——
// 子弹 = 无代价 → Effect 会话无 Mask，仅箭头）
public static bool ShouldEnableMask(TargetingReason reason, bool hasCost)
    => reason == TargetingReason.Cost || hasCost;
```

- `TargetingReason` 与 v4.0 的 `TargetingMode`（Arrow/Dim）关系：显示方案不再抽象为"模式"，而是由 reason + RequiredCount 直接推导。**TargetingMode 枚举不再需要**；会话上下文中保留 `Reason` 字段供视图/调试使用。
- 语义无关性（延续 D29 精神）：reason 与 HasCost 均由发起方声明，TargetSelector 不感知"代价"的游戏语义——它只把 `Cost` 翻译为"高亮手牌 + 开 Mask"，把 `Effect` 翻译为"箭头/直接点选"，Mask 开关由 HasCost 决定。

### 3.2 Mask：只管背景（D37）

v5.0 的关键简化——**Mask 与 Target 分层**：

```
Canvas 层级（由下至上）：
  背景层（战场、场景装饰等）
  ── SelectionMask（全屏半透明暗色层，仅有代价会话激活）──
  View 层（NodeView / CoreView / 手牌 CardViewController（渲染为 CardView）…）
```

- **位置**：Mask Canvas 的 SortingOrder 位于背景与 View 之间——合法 View 在 Mask 之上，指针事件天然到达，**无需 v4.0 的自定义 `IsRaycastLocationValid` 放行重写**（D31 的放行查询通道整体移除，§5.6）。
- **职责**：① 视觉 = 背景暗化（需求 4）；② 输入 = 点击取消（`IPointerClickHandler` → `TargetSelector.Cancel()`）。
- **拦截语义（2026-08-25 Q2 决议）**：非法视图在 Dimmed 态**保持 raycastTarget 并吞点击**（无操作不取消，未来提示文字/音效挂点，§3.3）；仅**空白区域**的射线到达 Mask → 点击 = 取消。Mask 不需要知道任何合法集信息。
- **激活时机**：`ShouldEnableMask(reason, hasCost)` 为 true 时由 TargetSelector 于 BeginTargeting 激活、Finish/Cancel 停用。
- 实现仍为全屏 Image 子类（不继承 `Mask` 组件，避免 stencil 裁剪），MVP 半透明暗色（alpha 可配置）。

### 3.3 InteractState：视图交互三态（D38）

"对应的输入、视觉显示操作，由对应的 View 自己内部实现"——adapter 只**设定状态**，视图**自行渲染与响应输入**。

```csharp
/// <summary>视图在选择会话中的交互态。由 adapter 于会话开始/结束时设定；
/// 渲染与输入响应由视图内部实现。</summary>
public enum InteractState
{
    Normal,       // 会话外常态（默认）
    Dimmed,       // 会话中非法：暗化 + 吞点击（保持 raycastTarget 拦截但无操作，Q2）
    Highlighted,  // 会话中合法：高亮 + 点击上报（OnTargetClicked）
}
```

**视图契约（ITargetView 修订）**：

```csharp
public interface ITargetView
{
    void SetInteractState(InteractState state);                // D38：adapter 设定交互态
    void SetTargetingContext(TargetingSessionContext context); // D27 精神：null = 退出会话；悬停/选中等细节自渲染
}
```

- 原 `SetHighlight(HighlightState)` 外部驱动**移除**；`HighlightState` 降为视图内部渲染词汇（Focused/Selected 等由视图读上下文推导）。
- **CardViewController**（持 FSM，CardView 仅承担渲染）：`Dimmed` → 暗化 + FSM 进入 Disabled（Q6 决议：SetDisabled 仅灰化 + 归位动画、不关 collider——collider 由 IsOperating 锁管理，会话期间跳过锁）+ 吞点击；`Highlighted` → Valid 描边 + FSM 正常运转（复用现有输入状态机——Hover 动画天然提供悬停反馈，无需外部轮询）+ 点击上报 OnTargetClicked；选中态读 `Context.SelectedIds` 渲染描边+灰化（复用现有材质特效，D24）。
- **NodeView / CoreView**：`Dimmed` → 暗化 + 吞点击（保持 raycastTarget，Q2）；`Highlighted` → 高亮描边 + 点击上报。战场侧悬停反馈不依赖 per-view 指针事件（§3.5 轮询）。
- **BattleFieldView**：会话开始时**整体进入 Highlighted**（整体高亮 = **外框光效**，2026-08-25 Q3 决议），内部按 ValidIds 对节点分发 Dimmed/Highlighted。
- 交互开关（Dimmed 吞点击 / Highlighted 上报）在 `SetInteractState` 内由视图自己完成——adapter 不再直接操作视图的 raycastTarget（Dimmed 保持 raycastTarget 以吞点击，Q2）。

### 3.4 Core 位移规则（D39）

> **所有核心位移效果均为随机移动：随机移动到相邻的、未被摧毁的格子上。**

- 影响：**烟雾一步化**——原两步（选己方真实核心 → 选相邻节点）变为一步：`SelfCore` 箭头模式选中己方真实核心 → 结算时随机移动到相邻非摧毁节点。多步选择仅剩瞄准（探查 → 攻击）。
- `TargetConstraint.AdjacentToEntityId` **移除**（2026-08-25 Q4 决议：随机位移后无消费方，协议层字段删除；定点移动未来再引入）。
- 随机流：**新增 `RngSystem.CoreMove`**（2026-08-25 Q5 决议），效果结算时经 RandomManager 采样（per-subsystem 流）。

### 3.5 战场悬停：BattleFieldView Update 轮询

BattleFieldView 作为一个整体响应鼠标输入：会话期间 `Update` 中用 `ScreenPointGridMapper.TryMapToCell`（O(1) 反算，D19）判定鼠标所在 Node，然后进行对应的 UI 显示：

- 命中合法节点 → 写 `Context.FocusedId` + 该节点悬停视觉；
- 扫视（Grid2x2）→ 读 `Context.FocusedId` 作锚点 → `BoardGeometry.GetArea` → 区域节点 `ShowGroupOutline(true)`（复用现有机制），旧区域清除；
- 无命中 → `Context.FocusedId = -1`。

轮询直读鼠标屏幕位置，不受 Mask 拦截与视图吞点击影响，无悬停残留（D16 的原始动机）。Core 会话（SelfCore）的悬停由 CoreView 自身指针事件承担（Highlighted 态下事件天然到达，与 CardViewController 同理）。

---

## 4. 架构分层（v5.0）

```
【编排层 L5】 CardPlayer（出牌流程编排：ActionStep 步骤链（D40，详见 card-play-action-step-design.md）
             · 代价流程：CostSystem 静态规则 + PaymentSession（v4.0 D29/D30/D35 不变，详见 cost-system-architecture.md）
             · 提交边界：session.Commit()（支付牌）→ CardManager.PlayCard（出牌卡）→ 效果结算
             │ ③BeginTargetingAsync(TargetingSessionRequest{Source,Reason,HasCost,ArrowOrigin}) → UniTask<TargetResult>   方法调用（会话唯一入口）
             ▼
【指挥层 L3】 TargetSelector（场景无关 · 与 SelectionMask + Arrow 打包为复用预制体 TargetingService）
               · 会话状态机：Begin / 点满自动确认 / Cancel / Finish（顺序约定不变）
               · 显示方案判定（D36）：ShouldShowArrow / ShouldEnableMask
               · 会话上下文（唯一数据源）：Reason / ValidIds / SelectedIds / FocusedId
               · BeginTargeting 经 TargetResolver 一次性填充 ValidIds（D32）
               · TargetingViewAdapterRegistry（运行时注册）——仅会话适配定位（D31 修订：放行查询移除）
               · 舞台开关：Mask（有代价会话，D37）/ 箭头（Effect 单目标，D36）/ 右键取消轮询
      ┌───────────┼──────────────────┐
      │ ④EventBus 2 事件              │ ⑤方法调用（注册 / 点击上报）
      │  TargetingSessionStarted{Context}
      │  TargetingSessionEnded
      ▼                              ▼
【适配层 L6】 BattleFieldTargetingAdapter / HandTargetingAdapter（输入/交互态桥接，D31 修订）
             （其他场景：注册新适配器，TargetSelector 零修改）
             · 自注册 RegisterAdapter(type, this)
             · SessionStarted：按 Context.ValidIds 对视图 SetInteractState(Dimmed/Highlighted)（D38）
               + BattleFieldView.EnterTargetMode(context)（战场开始 Update 轮询）
             · 不再计算合法集（D32）、不再做 Mask 放行查询（D37 移除）、不含渲染代码
      ┌──────────┼──────────────────┐
      │ ⑥SetInteractState / EnterTargetMode(context)
      ▼                              ▼
【视图层】 NodeView / CoreView / CardViewController（渲染委托 CardView）/ BattleFieldView / HandView（视觉与输入自管，D38）
          · SetInteractState 内自行完成暗化/高亮 + 交互开关（Dimmed 吞点击，Q2）
          · 读会话上下文自渲染悬停/选中细节（Focused/Selected 为视图内部词汇）
          · CardViewController 复用既有输入 FSM（合法 = 常态运转，非法 = Disabled）；CardView 承担渲染（灰化/描边/动画）
          · BattleFieldView：整体高亮（外框光效，Q3）+ Update 轮询判定节点 + 扫视区域预览（ShowGroupOutline）
          · 仅上报点击；不被外部每帧驱动高亮
      ┌──────────┼──────────────────┐
      │ ⑦调用解析/几何层                │
      ▼                              ▼
【解析层 L2】 TargetResolver（合法性解析 + 区域展开（D32/D33），纯 C# 无 View 依赖，内部读领域状态）
             BoardGeometry.GetArea（区域几何工具）
             ScreenPointGridMapper（网格 O(1) 反算，仅战场 Update 轮询用）
      │
      ▼
【数据层 L1】 领域模型（可选择对象与代价资源的权威数据源）
             BattleFieldModel（摧毁态/核心归属） CardManager（手牌/弃牌堆/区域流转） CardModel（花色/实例Id）
```

### 职责表（v5.0 修订要点）

| 层 | 组件 | v5.0 变化 |
|----|------|-----------|
| 编排 L5 | CardPlayer | 手写协程 → ActionStep 步骤链（D40）；其余不变 |
| 指挥 L3 | TargetSelector | 显示方案判定改为 TargetingReason（D36）；Mask 语义简化（D37）；移除放行查询转发（D31 修订）；其余不变 |
| 适配 L6 | Adapter | 职责改为"设定 InteractState + 战场轮询启动"；移除合法集计算（原已移除）与 Mask 放行查询（新增移除） |
| 视图层 | 各 View | SetHighlight 外部驱动 → SetInteractState + 上下文自渲染（D38）；BattleFieldView 增加 Update 轮询职责 |
| 解析 L2 | 无变化 | — |
| 数据 L1 | 无变化 | — |

---

## 5. 协议与数据结构

### 5.1 保持不变（协议层 v3.0，已落地）

- `ITarget`（仅 `EntityId`）、`ITargetSource`（SourcePlayerId / TargetType / RequiredCount / AreaShape / Constraint）、`TargetType`（AnyNode / SelfCore / AnyCore / CardInHand）、`AreaShape`（None / Grid2x2）、`TargetResult`
- `TargetConstraint`（D34 扩展 `RequiredSuit → RequiredSuits` 仍待实施，见 cost-system-architecture.md §3.2；Q4 决议移除 `AdjacentToEntityId`，仅保留 `RequiredSuits` + `ExcludeEntityId`）

### 5.2 会话上下文（v5.0 修订）

```csharp
/// <summary>会话上下文：选择会话的唯一数据源（纯数据）。TargetSelector 创建并持有；
/// ValidIds 由 TargetSelector 经 TargetResolver 填充（D32，会话开始时一次性）；
/// FocusedId 由 BattleFieldView 轮询（战场）或视图自身指针事件（Core/Card）写；
/// TargetSelector 写 SelectedIds；视图读上下文自行推导并渲染视觉。</summary>
public sealed class TargetingSessionContext
{
    public TargetingReason Reason { get; }        // v5.0 新增（替代 TargetingMode）
    public ITargetSource Source { get; }
    public HashSet<int> ValidIds { get; } = new();   // 可点选候选集；支付候选会话 = 候选牌池（手牌 − 排除出牌卡），组合合法性由 PaymentSession 校验（cost-system-architecture.md §8）
    public List<int> SelectedIds { get; } = new();   // 已选实体 Id
    public int FocusedId { get; set; } = -1;         // 悬停焦点（战场轮询 / Core·Card 指针事件写）

    public TargetingSessionContext(TargetingReason reason, ITargetSource source)
    {
        Reason = reason;
        Source = source;
    }
}
```

### 5.3 TargetSelector API（v5.1 修订）

```csharp
public class TargetSelector : SceneSingleton<TargetSelector>   // Managers.SceneSingleton
{
    public bool IsSelecting { get; }
    public TargetingSessionContext Context { get; }

    // 场景引用仅剩这两项，与 TargetSelector 打包为跨场景复用预制体（TargetingService）
    [SerializeField] private SelectionMask _selectionMask;   // Mask Canvas 位于背景与 View 之间（D37）
    [SerializeField] private Arrow _arrow;

    // 适配器注册表（运行时，非 Inspector 接线）——v5.0：仅会话适配定位（放行查询随 D37 移除）
    private readonly Dictionary<TargetType, ITargetingViewAdapter> _adapters = new();
    private ITargetingViewAdapter _activeAdapter;
    private readonly List<ITarget> _selectedTargets = new();
    private UniTaskCompletionSource<TargetResult> _tcs;   // 当前会话完成源（v5.1：取代 onConfirmed/onCancelled 回调）

    public void RegisterAdapter(TargetType type, ITargetingViewAdapter adapter);
    public void UnregisterAdapter(TargetType type);

    // 会话唯一入口（v5.1 async 化）：非 async 方法，直接返回内部 TCS 的 Task——
    // await 方确认时收到 TargetResult，取消时收到 OperationCanceledException
    // request 结构见 §5.7
    public UniTask<TargetResult> BeginTargetingAsync(TargetingSessionRequest request);

    public void Cancel();                            // 右键轮询 / Mask 点击 / 会话发起方调用 → _tcs.TrySetCanceled()
    public void OnTargetClicked(int entityId);       // 输入汇聚（悬停不经此通道）

    // 显示方案判定（D36）——纯函数
    public static bool ShouldShowArrow(TargetingReason reason, ITargetSource source);
    public static bool ShouldEnableMask(TargetingReason reason, bool hasCost);   // Q1：Cost 或效果卡有代价
}
```

**会话流程（BeginTargetingAsync，v5.0）**：

1. 守卫：已有会话 → 警告并返回已取消任务；`_adapters` 查无 `request.Source.TargetType` → 警告 + 拒绝会话（同上）。通过后创建 `UniTaskCompletionSource<TargetResult>` 作为本次会话完成源
2. 显示方案判定（D36）→ 创建 `TargetingSessionContext(request.Reason, request.Source)` → **`TargetResolver.Resolve(request.Source)` 填充 `Context.ValidIds`（D32）**
3. 广播 `TargetingSessionStarted{Context}`——adapter 对视图 SetInteractState（D38）+ `BattleFieldView.EnterTargetMode(context)`（战场轮询启动）
4. `ShouldEnableMask(request.Reason, request.HasCost)` → 激活 SelectionMask（D37；子弹无代价 → 无 Mask，Q1）
5. `ShouldShowArrow(request.Reason, request.Source)` → ShowArrow(request.ArrowOrigin)

**点击处理**（不变）：`Context.ValidIds.Contains(entityId)` 不通过 → 忽略；通过 → 经 `TargetResolver.ExpandSelection`（D33）展开 → 组管理（组内再点取消该组；RequiredCount=1 时新点替换旧选）→ 同步写 `Context.SelectedIds` → 组数达 RequiredCount → Finish(result)。

**右键取消轮询 / Finish 内部顺序约定**：与 v4.0 §5.4 完全一致（Cancel 幂等；Ended 广播 → 清理 + HideArrow/停 Mask → 完成 TCS——Finish 时 `TrySetResult(result)`、Cancel 时 `TrySetCanceled()`，await 方收到结果或 OperationCanceledException，保证多步无残留）。

### 5.4 事件协议（不变）

```csharp
public struct TargetingSessionStarted : IEvent { public TargetingSessionContext Context; }
public struct TargetingSessionEnded : IEvent { }
// TargetingSelectionChanged 不存在（SelectedIds 在上下文中，视图自读）
// EnterTargetMode / ExitTargetMode 不引入——出牌意图改直调（CardViewController FSM → CardPlayer，§6）
```

### 5.5 SelectionMask（v5.0 简化）

```csharp
public class SelectionMask : Image, IPointerClickHandler
{
    public void OnPointerClick(PointerEventData eventData)
        => TargetSelector.Instance?.Cancel();

    // v4.0 的 IsRaycastLocationValid 放行重写整体移除——合法 View 在 Mask 之上，
    // 射线先命中 View；非法 View 保持 raycastTarget 吞点击（Q2），
    // 仅空白区域射线到达 Mask → 取消（D37）
}
```

- 纯全屏 Image + 点击取消；**无任何合法集查询逻辑**。
- Canvas 层级：背景之上、View 之下（§3.2 图）；不参与卡牌显示排序。
- 手牌会话中：非法卡保持 raycastTarget 吞点击（Q2）→ 仅空白区域射线到达 Mask → 取消；合法卡在 Mask 之上，事件天然到达。战场会话同理。

### 5.6 输入桥接层（TargetingViewAdapter，D31 修订）

```csharp
/// <summary>选择会话的交互态桥接接口——注册表仅用于会话适配定位（D31 修订）。
/// v5.0：Mask 放行查询（IsScreenPointOverValidTarget）随 D37 整体移除——
/// 适配器对 TargetSelector 无同步查询义务，行为经 EventBus 事件自驱动。</summary>
public interface ITargetingViewAdapter
{
    // v5.0 为空接口（标记 + 注册表类型安全）。若未来出现新查询义务再扩展。
}
```

**BattleFieldTargetingAdapter**（MonoBehaviour，并列挂于战场场景，持 BattleFieldView 单向引用；OnEnable 注册 `AnyNode/SelfCore/AnyCore` + 订阅 2 个 Targeting 事件）：

| 会话职责 | 细节 |
|---------|------|
| SessionStarted | `Context.ValidIds` 已由 TargetSelector 填充（D32）——adapter 不计算合法集；**对视图 SetInteractState（D38）**：按 ValidIds 分发 Dimmed/Highlighted（经 BattleFieldView 或直接对 NodeView/CoreView）→ `BattleFieldView.EnterTargetMode(context)`（视图层整体高亮（外框光效，Q3）+ 启动 Update 轮询） |
| SessionEnded | `BattleFieldView.ExitTargetMode()` + 全部视图 SetInteractState(Normal)（视图自行恢复常态视觉与交互） |
| （无悬停轮询职责） | 战场悬停轮询在 **BattleFieldView.Update** 内执行（§3.5），adapter 不再每帧参与 |

**HandTargetingAdapter**（MonoBehaviour，持 HandView 引用；OnEnable 注册 `CardInHand` + 订阅事件）：

| 会话职责 | 细节 |
|---------|------|
| SessionStarted | `Context.ValidIds` 已填充（D32；支付候选牌池语义，见 cost-system-architecture.md §8）；**对 CardViewController SetInteractState（D38）**：候选卡 Highlighted（Valid 描边 + FSM 常态），非候选卡 Dimmed（暗化 + FSM Disabled）→ `HandView.EnterTargetMode(context)` |
| SessionEnded | `HandView.ExitTargetMode()` + 全部 CardViewController SetInteractState(Normal) |
| （无轮询/标志读取） | v4.0 的"遍历合法卡读 IsPointerOver"**移除**——合法卡 FSM 正常运转，Hover 动画即悬停反馈 |

### 5.7 数据结构一览（v5.1）

| 结构 | 定义 | 说明 |
|------|------|------|
| `TargetingSessionRequest` | `{ ITargetSource Source; TargetingReason Reason; bool HasCost; Transform ArrowOrigin; }` | 会话发起方一次性提供的全部参数（Q1：HasCost 决定 Mask 判定；ArrowOrigin 供箭头使用，Cost 会话为 null） |
| `TargetingSessionStarted` | `struct : IEvent { TargetingSessionContext Context; }` | 会话开始广播（§5.4）；上下文引用随事件分发 |
| `TargetingSessionEnded` | `struct : IEvent { }` | 无载荷——结束只需"恢复常态"信号 |
| `TargetResult` | `record(ITargetSource Source, IReadOnlyList<ITarget> Targets)` + 便捷属性 `IReadOnlyList<int> TargetIds` | TargetIds 与 ValidIds/SelectedIds 同币种（int），供 PaymentSession.Reserve 与结算消费（card-play-action-step-design.md §4.2） |

---

## 6. 完整交互流程（示例：瞄准，v5.0）

```
玩家点击"瞄准"
  → CardViewController FSM: Hover → Choosing（SelectionMode.Targeted）
  → ChoosingState.OnEnter: SetChoosing + CardPlayer.OnPlayRequested(cardId)（直调——CardPlayer 引用经 CardViewPool 注入；不再直调 ShowArrow）
  → CardPlayer: PlayCardAsync（ActionStep 链，D40，详见 card-play-action-step-design.md）
      ⓪ 可支付判定: CostSystem.CanPay（瞄准 = 弃2张任意色）→ 通过
      ① SelectCostStep（TargetingReason.Cost）:
          → BeginTargetingAsync(request{Source=BuildTargetRequest, Reason=Cost, HasCost=true})
          → 显示方案（D36）: 无箭头；Mask 开（背景暗化）
          → adapter: 手牌候选卡 Highlighted（描边+FSM 常态）、非候选卡 Dimmed（暗化+Disabled）
          → 玩家点选 2 张 → 点满自动确认 → session.Reserve + ValidatePayment
      ② SelectTargetStep·探查（TargetingReason.Effect, RequiredCount=1）:
          → 显示方案（D36）: 箭头开（卡牌原位 → 鼠标）；Mask 开（有代价）
          → adapter: 非摧毁节点 Highlighted、摧毁节点 Dimmed（暗化+吞点击）；BattleFieldView 轮询启动
          → 悬停合法节点 → BattleFieldView 轮询写 FocusedId → 节点悬停视觉
          → 点击合法节点 → 立即确认 → Debug 结算探查 A
          → 点击非法 ITargetView → 吞点击（无操作不取消，未来文字/音效挂点）；点击空白区域 → 穿透至 Mask → 取消（2026-08-25 Q2 决议）
      ③ SelectTargetStep·攻击: 同② → Debug 结算攻击 B
      ④ session.Commit()（支付牌 Hand→Discard + 计余烬）→ CardManager.PlayCard(瞄准)（出牌卡 Hand→Played）
        → CardViewController.NotifyUsed() → 打出动画 → 效果结算（Debug 级）

无需目标选择的卡（拖出即打，2026-08-25 用户修正）:
  → CardViewController FSM: Drag → DragState 拖出 → CardPlayer.OnPlayRequested(cardId)（直调）
  → 步骤链仅 SelectCostStep（TargetingReason.Cost）: 手牌候选卡 Highlighted、非候选卡 Dimmed；点满自动确认
  → 释放拖拽 → session.Commit() → CardManager.PlayCard → 效果结算（无目标步骤、无箭头、无战场交互）
  → 拖拽取消（未选满代价）→ OnPlayCancelled → Cancel() → 代价退回

取消（任一步骤）:
  右键任意处 → TargetSelector 轮询检测 → Cancel()
      → 广播 SessionEnded（adapter: 视图 SetInteractState(Normal)、BattleFieldView 停止轮询）
      → _tcs.TrySetCanceled() → await 方收到 OperationCanceledException → PlayCardAsync 中止链
      → session.Cancel()（Release：代价退回）→ NotifyCancelled()
  Mask 点击 → SelectionMask.OnPointerClick → Cancel() → 同上
  CardViewController FSM 退出 Choosing（卡回手）→ OnPlayCancelled → Cancel() → 同上
```

---

## 7. 涉及文件清单

### 新增

| 文件 | 内容 |
|------|------|
| `Assets/Scripts/Gameplay/Target/TargetingReason.cs` | TargetingReason 枚举（D36，可并入 TargetType.cs） |
| `Assets/Scripts/Gameplay/Target/InteractState.cs` | InteractState 枚举（D38） |
| `Assets/Scripts/Gameplay/Target/SelectionMask.cs` | 全屏暗色 Image + 点击取消（D37，无放行重写） |
| `Assets/Scripts/Gameplay/Target/TargetResolver.cs` | 纯 C# 合法性解析（D32）+ 区域展开（D33） |
| `Assets/Scripts/Gameplay/Target/TargetingSessionContext.cs` | 会话上下文（Reason/ValidIds/SelectedIds/FocusedId） |
| `Assets/Scripts/Gameplay/Target/TargetingSessionRequest.cs` | 会话请求 DTO（Source/Reason/HasCost/ArrowOrigin，Q1） |
| `Assets/Scripts/Gameplay/BattleField/ScreenPointGridMapper.cs` | 网格坐标反算（O(1)，战场轮询用） |
| `Assets/Scripts/Gameplay/BattleField/BattleFieldTargetingAdapter.cs` | 战场交互态桥接（D38：SetInteractState 分发 + Enter/ExitTargetMode） |
| `Assets/Scripts/Gameplay/Hand/HandTargetingAdapter.cs` | 手牌交互态桥接（同上） |
| `Assets/Scripts/Gameplay/BattleField/Core/CoreView.cs` | 核心 UIGO：图标 + InteractState 渲染 + 指针事件 |
| `Assets/Scripts/Gameplay/Card/CostSystem.cs` | 静态代价规则服务（规格见 cost-system-architecture.md） |
| `Assets/Scripts/Gameplay/Card/PaymentSession.cs` | 支付会话状态对象（同上） |
| `Assets/Scripts/Gameplay/Card/ActionSteps/` | IActionStep / ActionContext / SelectCostStep / SelectTargetStep（D40，详见 card-play-action-step-design.md） |

### 修改

| 文件 | 变更 |
|------|------|
| `TargetSelector.cs` | 重写为指挥中心：SceneSingleton、BeginTargetingAsync（TargetingSessionRequest 入参；v5.1 async 化）、显示方案纯函数、Mask/箭头开关、事件广播、右键轮询、Finish 顺序（完成内部 TCS）、TargetResolver 填充 ValidIds（D32）；**移除**：实体/视图注册表、SetHighlight 驱动、放行查询转发（D31 修订）、合法性计算 |
| `ITargetView.cs` | `SetHighlight(HighlightState)` → `SetInteractState(InteractState)` + `SetTargetingContext(TargetingSessionContext)`（D38） |
| `TargetType.cs` | HighlightState 降为视图内部词汇注释更新；**TargetingMode 枚举不引入**（若 v4.0 已加则移除） |
| `TargetConstraint.cs` | `RequiredSuit` → `RequiredSuits`（D34，见 cost-system-architecture.md §3.2）；移除 `AdjacentToEntityId`（Q4） |
| `NodeView.cs` | SetInteractState 渲染（暗化/高亮 + 交互开关：Dimmed 吞点击（Q2）/ Highlighted 上报）；OnPointerClick 加会话守卫（会话期间仅上报选择、不发布 NodeClickedEvent）；移除 OnPointerEnter/Exit 的 TargetSelector 上报与 RegisterView |
| `CoreInfo`（所在文件） | 实现 ITarget（EntityId = CoreId，纯身份） |
| `BattleFieldView.cs` | 整体 InteractState + Update 轮询判定节点（§3.5）+ 扫视区域预览（FocusedId → GetArea → ShowGroupOutline）+ CoreView 创建/移动/销毁生命周期 + 暴露 NodeViews/CoreViews |
| `HandView.cs` | EnterTargetMode/ExitTargetMode（上下文分发）；暴露 CardViewController 列表给 HandTargetingAdapter |
| `CardViewController.cs` | 会话期间点击分支：Highlighted → 上报 TargetSelector.OnTargetClicked；Dimmed → 吞掉无操作（Q2，未来提示/音效挂点）；Dimmed 与 FSM Disabled 联动（Q6）；持 CardPlayer 引用（CardViewPool 注入），出牌意图直调 OnPlayRequested/OnPlayCancelled（§6）；移除 v4.0 计划中的"遍历合法卡读 IsPointerOver"职责 |
| `CardViewPool.cs` | Get 时向 CardViewController 注入 CardPlayer 引用（出牌意图直调，§6） |
| `ChoosingState.cs` | 移除 TargetSelector 直调（ShowArrow/HideArrow 归 TargetSelector 按 D36 开关）；OnEnter 直调 CardPlayer.OnPlayRequested（不再发 EventBus 事件，§6） |
| `DragState.cs` | 拖出时直调 CardPlayer.OnPlayRequested（无需目标卡的出牌入口，§6）；拖拽取消 → OnPlayCancelled |
| `CardPlayer.cs` | PlayCard 改为 ActionStep 链（D40，详见 card-play-action-step-design.md）；CostSystem/PaymentSession 接入（D29/D35）；Random 分支；OnPlayRequested/OnPlayCancelled（出牌意图直调入口，§6） |
| `Events.cs` | TargetingSessionStarted{Context}/SessionEnded；EnterTargetMode/ExitTargetMode 不引入（出牌意图改直调，§6） |
| `CardManager.cs` | `ConsumeCards`（原子 Hand→Discard + CardDiscardedEvent）与 `PlayCard`（Hand→Played），按 card-manager-architecture.md |
| `BoardGeometry.cs` | 新增 `GetArea(anchorId, AreaShape)`（2×2 边缘收缩） |
| `RandomManager`（相关） | `CardTarget` 与 `CoreMove` 随机流（核心随机位移，Q5 决议） |

### 删除

| 文件 | 说明 |
|------|------|
| `BackgroundClickHandler.cs` | 职责由 SelectionMask 承担（v4.0 已定） |
| `TargetingFilter.cs` / `ITargetFilter.cs` / `TargetEqualityComparer.cs` | 由 TargetResolver / TargetConstraint 取代（v4.0 已定；TargetEqualityComparer 被 TargetSelector 旧实现引用，重写时一并清除） |
| ~~SelectionMask 放行重写 / IsScreenPointOverValidTarget 通道~~ | v5.0 随 D37 移除（若 v4.0 已实施则删除） |

---

## 8. 已确认决议（2026-08-25）

| # | 问题 | 决议 |
|---|------|------|
| Q1 | 无代价 Effect 会话（子弹/扔药水）的 Mask 判定载体 | 请求携带 `HasCost` 标志——`ShouldEnableMask(reason, hasCost)`；子弹（无代价）→ 箭头 ✓、Mask ✗ |
| Q2 | 点击非法目标的取消语义 | 点击非法 ITargetView **吞点击**（无操作不取消，未来提示文字/音效挂点）；仅空白区域穿透至 Mask → 取消 |
| Q3 | BattleFieldView "整体高亮" 的视觉表现 | 外框光效 |
| Q4 | `TargetConstraint.AdjacentToEntityId` 去留 | **移除**——随机位移（D39）后无消费方；定点移动未来再引入 |
| Q5 | 核心随机位移的随机流归属 | 新增 `RngSystem.CoreMove` 流 |
| Q6 | CardViewController Dimmed ↔ FSM Disabled 映射细节 | 可行：`SetDisabled` 仅灰化 + 归位动画、**不关 collider**（collider 由 IsOperating 锁管理，会话期间跳过锁）；吞点击由会话点击分支实现 |

---

## 9. 验收标准（v5.0）

- [ ] 打出子弹（无代价）：箭头从卡牌原位指向鼠标；非法目标暗化（点击吞掉无操作）；悬停合法节点有反馈；点击确认；**无背景暗化（无 Mask，Q1）**
- [ ] 打出单目标有代价牌（地雷/照明弹）：箭头从卡牌原位指向鼠标；非法目标暗化（点击吞掉）；悬停合法节点有反馈；点击确认；背景暗化（Mask）
- [ ] 打出急袭（2 目标）：无箭头；合法节点高亮可点选、非法节点暗化（点击吞掉）、背景暗化；点满 2 个自动确认；已选再点取消
- [ ] 打出扫视：箭头跟随鼠标，悬停时 2×2 区域跟随预览（含边缘收缩），点击确认返回 4 节点
- [ ] 打出瞄准：两步点选（探查→攻击），每步箭头模式；任一步右键任意处取消 = 整牌回手牌（代价退回）
- [ ] 打出烟雾：一步选择——箭头模式选己方真实核心（CoreView 悬停反馈），结算后核心随机移动到相邻非摧毁节点
- [ ] 打出有代价牌：先 Cost 会话（合法手牌高亮、其余手牌暗化+吞点击、背景暗化、无箭头），再 Effect 会话；组合合法性由 PaymentSession 校验
- [ ] 点击空白区域（Mask）→ 取消；点击非法目标 → 吞掉无操作不取消（Q2）
- [ ] 视图契约：SetInteractState 内部完成暗化/高亮 + raycastTarget 开关；无 SetHighlight 外部驱动；HighlightState 仅视图内部使用
- [ ] TargetSelector：无实体注册表、无视图注册表、无合法性计算、无放行查询、无渲染代码；ITarget 仅 EntityId；注册表仅会话适配定位
- [ ] 连续多步选择（瞄准两步）之间无残留：第一步 SessionEnded 后视图恢复 Normal、轮询停止，第二步 SessionStarted 重新激活（Finish 顺序保证）
- [ ] 战斗外可用：移除场景中两个 adapter 后 TargetingService 仍可正常挂载（BeginTargeting 查无 adapter → 警告拒绝，不报错）
- [ ] 代价验收（D29/D30/D35，详见 cost-system-architecture.md §11）：取消出牌 → 支付牌未离开手牌、余烬无变化；CanPay=false 的卡不可打；Commit 与 PlayCard 独立按序

---

## 10. 变更日志

| 日期 | 变更 |
|------|------|
| 2026-08-25 | v5.0 初稿（用户新构思）：取代计划文档 v4.0（保留于 plan/ 作历史记录）。核心变化——**背景与 Target 分离**（D37：Mask 下移至背景与 View 之间，点击取消，移除自定义射线放行与 D31 放行查询通道）；**TargetingReason**（D36：Cost/Effect 由发起方传入，Arrow/Dim 模式判定废止）；**InteractState 视图交互三态**（D38：adapter 设定、视图自渲染、raycastTarget 视图内部开关、CardView 复用输入 FSM）；**战场悬停归 BattleFieldView Update 轮询**（D16 修订）；**Core 随机位移**（D39：烟雾一步化，邻接约束失去用例）；**ActionStep**（D40，单列 card-play-action-step-design.md）；**InputManager/UIManager 待定**（D41，单列 input-ui-management-design.md）。保留 v4.0 的 TargetResolver 直调、adapter 自注册、Finish 顺序、CostSystem 边界等 |
| 2026-08-25 | v5.1：移除「设计决策索引」「与 v4.0 的延续性」两节（正文 D 编号引用保留）；入口 async 化——`BeginTargetingAsync(TargetingSessionRequest)` 返回 `UniTask<TargetResult>`，内部 `UniTaskCompletionSource` 取代 onConfirmed/onCancelled 回调，Finish → `TrySetResult`、Cancel → `TrySetCanceled`，await 方取消收到 `OperationCanceledException`；Q1-Q6 决议落地——HasCost 标志（`ShouldEnableMask(reason, hasCost)`，子弹 = 无代价 Effect → 箭头 ✓ Mask ✗）、非法视图吞点击仅空白取消（Q2）、整体高亮 = 外框光效（Q3）、`TargetConstraint.AdjacentToEntityId` 移除（Q4）、`RngSystem.CoreMove` 随机流（Q5）、Dimmed ↔ FSM Disabled 映射（Q6）；新增 §5.7 数据结构一览（TargetingSessionRequest / TargetResult.TargetIds）；出牌意图改直调（EnterTargetMode/ExitTargetMode 事件移除，CardPlayer 经 CardViewPool 向 CardViewController 注入引用，ChoosingState.OnEnter / DragState 拖出直调 OnPlayRequested；无需目标卡 = 拖出→选代价→释放）；命名修正：FSM/输入归 CardViewController，CardView 为纯渲染 |
