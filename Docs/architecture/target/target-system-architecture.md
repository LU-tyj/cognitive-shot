---
title: TargetSystem 目标选择系统架构设计
status: reviewing
last_updated: 2026-09-19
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
**状态：** Reviewing（部分已落地，实施现状见 §1.3）

---

## 1. 概述

### 1.1 背景与定位

本文件是目标选择系统的架构规格（早期探索记录见 `plan/2026-08-21-target-selector-revision.md`）。

核心思想：**把背景与 Target 分离**——

- **Mask 只管背景**：全屏暗色层，位于背景与 View 之间（SortingOrder），点击 = 取消选择；
- **Target 的输入与视觉由各 View 内部实现**：Target 系统（Adapter）设定视图的 InteractState——非法 → 暗化 + 吞点击；合法 → 高亮 + 点击上报；
- **显示方案由发起方传入的 `TargetingReason` 决定**（归根结底是是否开启箭头与 Mask）。

### 1.2 视觉需求

| # | 需求 |
|---|------|
| 1 | 代价消耗选择时：高亮手牌中合法的卡牌 |
| 2 | 效果选择且 TargetNum == 1：箭头指向 |
| 3 | 效果选择且 TargetNum != 1：不显示箭头，直接点选 |
| 4 | 背景以及不合法的目标暗化 |
| 5 | 无消耗的目标选择（子弹；未来扔药水）：不需要 Mask |
| 6 | 会话外手牌预显示：可打出的卡牌绿色描边；不可打出的正常边框、无法进入 Drag/Choosing（§3.6） |
| 7 | Cost 会话中每次选择变化后，按剩余花色需求重判候选合法性并刷新高亮/暗化（动态合法集，§3.7） |

### 1.3 实施现状

| 部分 | 状态 |
|------|------|
| 协议层（ITarget 纯身份 / ITargetSource / TargetType / ITargetExpander / HighlightState / TargetResult / InteractState / TargetingReason / ITargetView(SetInteractState+SetTargetingContext) / TargetingSessionContext / TargetingSessionRequest / ITargetingViewAdapter） | ✅ 已落地 |
| ITargetFilter + ITargetSource.Filters / CostFilter | ✅ 已落地（排除出牌卡由 CostFilter 构造注入；TargetConstraint 已删除） |
| TargetResolver | ✅ 已落地：候选宇宙枚举 + filter 链 + ResolveTargets（纯 C#，§3.7） |
| TargetSelector | ✅ 已落地：BeginTargetingAsync 唯一入口 + 组管理 + 重解析 + 显示方案纯函数 + Finish 顺序（§5.3） |
| SelectionMask / ScreenPointGridMapper / BattleFieldTargetingAdapter / HandTargetingAdapter | ✅ 已落地（全屏吞点击取消；战场悬停 Update 轮询，§3.5） |
| PaymentSession / ActionSteps（IActionStep / ActionContext / SelectCostStep / SelectTargetStep）/ CardPlayer 步骤链 | ✅ 已落地（§6.3） |
| CostSystem | ✅ 已落地：CanPlay / CanCompletePayment + CostData + CostFilter（规格见 cost-system-architecture.md） |
| CoreView / 核心会话（SelfCore / AnyCore） | ⏸ 暂缓：核心位移未实施，BattleFieldTargetingAdapter 仅注册 AnyNode；AnyCore 目标数据暂不可用 |
| CardViewFSM + PlayedState | ✅ 已落地：6 状态；手势统一（点击任意可打出卡进 Choosing，分流交给 CardPlayer）；IsPlayable 门；PlayedState.OnEnter 直调 CardPlayer.OnPlayRequested |
| ChoosingState | ✅ 已落地：无 ShowArrow 直调、无 Mask 开关；OnUpdate 轮询提交/取消（Owner.UpdateChoosing：左键 + 鼠标在 PlayZoneMask 内 → 提交，右键任意位置 → 取消）；提交打出经 PlayedState |
| PlayZoneMask | ✅ 已落地：合法打出区域纯几何查询（覆盖屏幕上方 3/4，raycast 恒关、无事件）；ContainsScreenPoint 供 Choosing 轮询提交与 Drag 松手判定（§6） |
| UniTask | ✅ 项目已引入（com.cysharp.unitask） |

---

## 2. 显示方案总表

TargetSelector 按 `TargetingReason` + 请求形状 + `HasCost` 推导显示方案：

| TargetingReason | 条件 | HasCost | 箭头 | Mask | 视图表现 |
|-----------------|------|:-------:|:----:|:----:|----------|
| Cost | 恒为 CardInHand 手牌选择 | ✓ | ✗ | ✓ | 合法手牌高亮；非法手牌暗化 + 吞点击；背景暗化 |
| Effect | RequiredCount == 1（瞄准） | ✓ | ✓ | ✓ | 非法目标暗化（点击吞掉）；悬停节点反馈；箭头从发动物指向鼠标 |
| Effect | RequiredCount == 1（子弹） | ✗ | ✓ | ✗（需求 5） | 无背景暗化；非法目标暗化（点击吞掉）；悬停节点反馈；箭头指向 |
| Effect | RequiredCount > 1（急袭） | ✓ | ✗ | ✓ | 非法目标暗化（点击吞掉）；合法目标可点选；点满确认 |

**Mask 判定**：请求携带 `HasCost` 标志——`ShouldEnableMask(reason, hasCost) = reason == Cost || hasCost`（§3.1）。MVP 中**子弹**（GDD 子弹即卡牌）为唯一无代价效果卡：Effect 会话无 Mask、仅箭头；其余效果卡均有代价（扫视/烟雾弃 1、瞄准弃 2、地雷/照明弹弃 1 色、急袭弃 2，见 GDD §4.6）→ Mask 开。未来扔药水（需求 5）同子弹路径。

**会话外显示（无会话）**：与上表正交的 Playable 轴（§3.6）——手牌中 `CanPlay` 通过的卡牌绿色描边、可进 Drag/Choosing；未通过的正常边框、禁入 Drag/Choosing。会话期间 Playable 统一关闭（§3.6），视觉由 InteractState 轴承担。

---

## 3. 核心机制

### 3.1 TargetingReason

```csharp
/// <summary>选择会话的发起原因。由异步会话发起方（ActionStep）传入，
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

// Mask：代价选择恒开，或效果卡有代价（请求携带 HasCost 标志——
// 子弹 = 无代价 → Effect 会话无 Mask，仅箭头）
public static bool ShouldEnableMask(TargetingReason reason, bool hasCost)
    => reason == TargetingReason.Cost || hasCost;
```

- `TargetingMode` 枚举不引入：显示方案不再抽象为"模式"，而是由 reason + RequiredCount 直接推导；会话上下文中保留 `Reason` 字段供视图/调试使用。
- 语义无关性：reason 与 HasCost 均由发起方声明，TargetSelector 不感知"代价"的游戏语义——它只把 `Cost` 翻译为"高亮手牌 + 开 Mask"，把 `Effect` 翻译为"箭头/直接点选"，Mask 开关由 HasCost 决定。

### 3.2 Mask：只管背景

关键简化——**Mask 与 Target 分层**：

```
Canvas 层级（由下至上）：
  背景层（战场、场景装饰等）
  ── SelectionMask（全屏半透明暗色层，仅有代价会话激活）──
  View 层（NodeView / CoreView / 手牌 CardViewController（渲染为 CardView）…）
```

- **位置**：Mask Canvas 的 SortingOrder 位于背景与 View 之间——合法 View 在 Mask 之上，指针事件天然到达，**无需自定义 `IsRaycastLocationValid` 放行重写**（不引入放行查询通道，§5.6）。
- **职责**：① 视觉 = 背景暗化（需求 4）；② 输入 = 点击取消（`IPointerClickHandler` → `TargetSelector.Cancel()`）。
- **拦截语义**：非法视图在 Dimmed 态**保持 raycastTarget 并吞点击**（无操作不取消，未来提示文字/音效挂点，§3.3）；仅**空白区域**的射线到达 Mask → 点击 = 取消。Mask 不需要知道任何合法集信息。
- **激活时机**：`ShouldEnableMask(reason, hasCost)` 为 true 时由 TargetSelector 于 BeginTargeting 激活、Finish/Cancel 停用。
- 实现仍为全屏 Image 子类（不继承 `Mask` 组件，避免 stencil 裁剪），MVP 半透明暗色（alpha 可配置）。

### 3.3 InteractState：视图交互三态

"对应的输入、视觉显示操作，由对应的 View 自己内部实现"——adapter 只**设定状态**，视图**自行渲染与响应输入**。

```csharp
/// <summary>视图在选择会话中的交互态。由 adapter 于会话开始/结束时设定；
/// 渲染与输入响应由视图内部实现。</summary>
public enum InteractState
{
    Normal,       // 会话外常态（默认）
    Dimmed,       // 会话中非法：暗化 + 吞点击（保持 raycastTarget 拦截但无操作）
    Highlighted,  // 会话中合法：高亮 + 点击上报（OnTargetClicked）
}
```

**视图契约（ITargetView）**：

```csharp
public interface ITargetView
{
    void SetInteractState(InteractState state);                // adapter 设定交互态
    void SetTargetingContext(TargetingSessionContext context); // null = 退出会话；悬停/选中等细节自渲染
}
```

- 视图不接受 `SetHighlight(HighlightState)` 外部驱动；`HighlightState` 仅作视图内部渲染词汇（Focused/Selected 等由视图读上下文推导）。
- **CardViewController**（持 FSM，CardView 仅承担渲染）：`Dimmed` → 暗化 + FSM 进入 Disabled（SetDisabled 仅灰化 + 归位动画）+ 吞点击（点击分支无操作；会话期间不翻转 raycastTarget，会话外保留操作锁防穿透）；`Highlighted` → Valid 描边 + 点击经 EventBus 上报（TargetCardClickedEvent，§5.4），Hover 动画天然提供悬停反馈，但 Drag/Choosing 过渡被会话门拦截（会话中 Playable 轴统一关闭，§3.6）；点选视觉走 selected 描边通道（由会话点击分支翻转）。发起卡豁免见 §5.6。
- **NodeView / CoreView**：`Dimmed` → 暗化；`Highlighted` → 绿色高亮。点击一律发布 `NodeClickedEvent`（会话内外），由 BattleFieldTargetingAdapter 转发至 `TargetSelector.OnTargetClicked`，合法性经 ValidIds 校验（Dimmed 节点点击被丢弃）。已选中节点显示独立选中色，优先级高于悬停色（悬浮不覆盖选中色）。战场侧悬停反馈不依赖 per-view 指针事件（§3.5 轮询）。
- **BattleFieldView**：会话开始时**整体进入 Highlighted**（整体高亮 = **外框光效**），内部按 ValidIds 对节点分发 Dimmed/Highlighted。
- 交互开关（Dimmed 吞点击 / Highlighted 上报）在 `SetInteractState` 内由视图自己完成——adapter 不直接操作视图的 raycastTarget（Dimmed 保持 raycastTarget）。手牌卡点击分支按交互态分流（Highlighted 上报 / Dimmed 吞掉）；节点点击不分流（一律发布 `NodeClickedEvent`），吞点击语义由 TargetSelector 的 ValidIds 校验承担。
- **写入者约定（每容器单写入者）**：战场视图（NodeView/CoreView）的 InteractState 只经 BattleFieldView 分发；手牌卡的 SetInteractState 与 SetPlayable 只经 HandView 分发——adapter 不直接调用视图的 ITargetView 方法（§5.6）。

### 3.4 Core 位移规则

> **所有核心位移效果均为随机移动：随机移动到相邻的、未被摧毁的格子上。**

- 影响：**烟雾一步化**——原两步（选己方真实核心 → 选相邻节点）变为一步：`SelfCore` 箭头模式选中己方真实核心 → 结算时随机移动到相邻非摧毁节点。多步选择仅剩瞄准（探查 → 攻击）。
- `TargetConstraint` **已删除**（无独立消费方：花色约束归 CostSystem / CostFilter，排除出牌卡由 `CostFilter` 构造时注入 `excludeEntityId`；定点移动未来再引入）。
- 随机流：**新增 `RngSystem.CoreMove`**，效果结算时经 RandomManager 采样（per-subsystem 流）。

### 3.5 战场悬停：BattleFieldView Update 轮询

BattleFieldView 作为一个整体响应鼠标输入：会话期间 `Update` 中用 `ScreenPointGridMapper.TryMapToCell`（O(1) 反算）判定鼠标所在 Node，然后进行对应的 UI 显示：

- 命中合法节点 → 写 `Context.FocusedId`；
- 区域焦点预览：以 `FocusedId` 为锚点经会话注入的 `ITargetExpander` 展开（`AreaExpander` → `BoardGeometry.GetArea`），整个扩展集 `SetFocused(true)`、旧扩展集熄灭；无 expander 时仅锚点单点焦点。焦点集由预览 diff 单一维护（唯一写入者），悬停轮询只写 `FocusedId`；
- 无命中 → `Context.FocusedId = -1`，预览清空。

扩展集按锚点缓存：锚点未变时帧间复用（会话内 Expander 固定，`EnterTargetMode` 时失效重置），悬停静止时无每帧数组分配。轮询直读鼠标屏幕位置，不受 Mask 拦截与视图吞点击影响，无悬停残留。Core 会话（SelfCore）的悬停由 CoreView 自身指针事件承担（Highlighted 态下事件天然到达，与 CardViewController 同理）。

### 3.6 手牌可打出预显示（Playable 轴）

手牌的可打状态由 **Playable 轴**承载，与 §3.3 的会话内 InteractState 正交（双轴、各一个写入者）：

| 卡牌 | 边框 | FSM |
|------|------|-----|
| 可打出（`CostSystem.CanPlay` = true） | 绿色描边 | 可进 Hover→Drag / Hover→Choosing |
| 不可打出 | 正常边框（不灰化） | Hover 可用；Drag/Choosing 过渡被 `IsPlayable` 门拦截 |

- **判定**：`CostSystem.CanPlay(card.Cost, CardManager.HandModels, hp, card.CardId)`（纯函数；排除出牌卡自身；HP 服务未落地，MVP 恒传 0——初始牌组无 HP 代价，HP 服务落地后经同一入口接入）。
- **刷新时机**：`CardZoneChangedEvent` → `HandView.SyncHand`（已订阅）末尾对每张手牌统一重算；未来 HP 变化接入同一入口。
- **写入者**：HandView 是唯一写入者——`CardViewController.SetPlayable(bool)`（group ② 标志 `IsPlayable`）；CardPlayer/CostSystem 不直接碰视图。
- **FSM 门**：`Hover→Choosing` / `Hover→Drag` 过渡条件追加 `IsPlayable`；`OnPointerClick` 在不可交互时不翻转 `IsSelected`（防止卡死在 Hover）。
- **手势统一**：点击任意可打出卡进入 Choosing；打出后的分流（支付会话/效果会话/直接执行）由 CardPlayer 按会话类型处理（§6）。
- **会话期间统一关闭**：`HandView.EnterTargetMode`（SessionStarted）→ 全部手牌 `SetPlayable(false)`——绿色描边统一关闭；Playable 语义即"现在能否打出"，会话中确实不能打，门随之整体封死。`HandView.ExitTargetMode`（SessionEnded）→ 逐牌重算恢复（SessionEnded 广播先于会话完成，恢复必达）。
- **渲染**：CardView 纯渲染——`SetPlayableHighlight` 写描边 playable 通道（绿色，不与稀有度边框色冲突）；会话内视觉由 InteractState 轴承担（valid/selected 通道，§3.3），两轴不叠加。

### 3.7 会话中重解析（动态合法集，Cost 会话）

需求 7：支付选牌中每次选择变化（选中/取消）后，剩余花色需求变化 → 剩余候选合法性重判 → 视图重设高亮/暗化。

- **候选谓词**：候选 c 合法 ⇔ **存在合法支付集合 P**（P ⊆ 手牌 − 排除出牌卡，恰好满足 `CostData` 全部花色槽）使得 `SelectedIds ∪ {c} ⊆ P`。由 `CostSystem.CanCompletePayment` 判定（手牌 ≤ 12、代价 ≤ 3，直接小规模搜索，见 cost-system-architecture.md §3）。该谓词保证：任意时刻点选合法候选都不会把支付引入死路；单色代价（地雷 [红]）下非红卡自然不可选。
- **机制**：合法性规则以 `ITargetFilter`（§5.1）随会话请求注入——支付会话的 `CostFilter` 由会话发起方构造，内部持有 CostData 快照 + 排除出牌卡，判定委托 CostSystem（cost-system-architecture.md §2.2）；TargetSelector 每次选择变化后**重跑 filter 链**（在 `universe − SelectedIds` 上逐一 IsValid；SelectedIds 恒保留在 ValidIds 中，支持再点取消）→ 经活动 adapter 的 `OnValidSetChanged` 对变化卡重设 InteractState（§5.6）。
- **取消选择同样触发**：需求变松 → 部分卡重新 Highlighted。
- **语义无关**：TargetSelector 只重跑 filter、不解读花色；静态会话（战场目标）filter 恒定，重解析幂等、无视觉变化。
- 多色示例（急袭 [红, 任意]）：先选任意槽（非红卡）→ 剩余需求 = [红] → 仅红卡保持 Highlighted；再点该卡取消 → 非红卡恢复 Highlighted。

---

## 4. 架构分层

```
【编排层 L5】 CardPlayer（出牌流程编排：ActionStep 步骤链（详见 card-play-action-step-design.md）
             · 代价流程：CostSystem 静态判定 + CostFilter（详见 cost-system-architecture.md）
             · 提交边界：Payment.Commit（ConsumeCards 支付牌）→ 打出动画 → CardManager.PlayCard（出牌卡）→ 效果结算
             · 无输入职责：Choosing 手势判定归 CardViewController（UpdateChoosing 轮询），会话取消归 TargetSelector
             │ ③BeginTargetingAsync(TargetingSessionRequest{Source,Reason,HasCost,ArrowOrigin}) → UniTask<TargetResult>   方法调用（会话唯一入口）
             ▼
【指挥层 L3】 TargetSelector（场景无关 · 与 SelectionMask + Arrow 打包为复用预制体 TargetingService）
               · 会话状态机：Begin / 点满自动确认 / Cancel / Finish（顺序约定 §5.3）
               · 显示方案判定：ShouldShowArrow / ShouldEnableMask
               · 会话上下文（唯一数据源）：Reason / ValidIds / SelectedIds / FocusedId
               · 经 TargetResolver 初始填充 ValidIds；选择变化后重跑解析（§3.7）
               · TargetingViewAdapterRegistry（运行时注册）——仅会话适配定位（无放行查询通道）
               · 舞台开关：Mask（有代价会话）/ 箭头（Effect 单目标）/ 右键取消轮询
      ┌───────────┼──────────────────┐
      │ ④EventBus 3 事件              │ ⑤方法调用（注册 / OnTargetClicked 转发）
      │  TargetingSessionStarted{Context}
      │  TargetingSessionEnded
      │  NodeClickedEvent
      ▼                              ▼
【适配层 L6】 BattleFieldTargetingAdapter / HandTargetingAdapter（输入/交互态桥接）
             （其他场景：注册新适配器，TargetSelector 零修改）
             · 自注册 RegisterAdapter(type, this)
             · SessionStarted / OnValidSetChanged：经容器视图（BattleFieldView/HandView）分发 InteractState
               + BattleFieldView.EnterTargetMode(context)（战场开始 Update 轮询）
             · 不计算合法集、不做 Mask 放行查询、不含渲染代码
      ┌──────────┼──────────────────┐
      │ ⑥SetInteractState / EnterTargetMode(context)
      ▼                              ▼
【视图层】 NodeView / CoreView / CardViewController（渲染委托 CardView）/ BattleFieldView / HandView（视觉与输入自管）
          · SetInteractState 内自行完成暗化/高亮 + 交互开关（Dimmed 吞点击）
          · 读会话上下文自渲染悬停/选中细节（Focused/Selected 为视图内部词汇）
          · CardViewController 复用既有输入 FSM（Playable 门 + 会话门，§3.6；非法 = Disabled）+ Choosing 手势轮询（UpdateChoosing：右键取消 / 左键 + PlayZoneMask 内提交）；CardView 承担渲染（灰化/描边/动画，无静态操作锁）
          · BattleFieldView：整体高亮（外框光效）+ Update 轮询判定节点 + 区域焦点预览（SetFocused，扩展集单写入者 + 锚点缓存）
          · 仅上报点击；不被外部每帧驱动高亮
      ┌──────────┼──────────────────┐
      │ ⑦调用解析/几何层                │
      ▼                              ▼
【解析层 L2】 TargetResolver（合法性解析 + 区域展开，纯 C# 无 View 依赖，内部读领域状态）
             BoardGeometry.GetArea（区域几何工具）
             ScreenPointGridMapper（网格 O(1) 反算，仅战场 Update 轮询用）
      │
      ▼
【数据层 L1】 领域模型（可选择对象与代价资源的权威数据源）
             BattleFieldModel（摧毁态/核心归属） CardManager（手牌/弃牌堆/区域流转） CardModel（花色/实例Id）
```

### 职责表

| 层 | 组件 | 职责 |
|----|------|------|
| 编排 L5 | CardPlayer | 出牌流程编排：组装 ActionStep 步骤链、消费步骤结果（Reserve/Validate/StepResults 累积）、提交边界（Payment.Commit → 打出动画 → CardManager.PlayCard → 效果结算）；不实现代价规则、不判断目标合法性、无输入职责 |
| 指挥 L3 | TargetSelector | 目标选择会话的发起者与管理者：唯一入口 BeginTargetingAsync、会话状态机（Begin → 点满自动确认 / Cancel / Finish）、显示方案判定（ShouldShowArrow / ShouldEnableMask）、广播 SessionStarted/Ended、开闭 Mask 与箭头、右键取消轮询、选择变化后重解析 ValidIds 并经 adapter 通知（§3.7）；会话上下文为唯一数据源；不计算合法性、不含渲染代码 |
| 指挥 L3 | SelectionMask | 背景暗化层（位于背景与 View 之间）；空白区域点击 = 取消会话 |
| 指挥 L3 | Arrow | 箭头渲染：Effect 单目标会话时从发动物指向鼠标 |
| 适配 L6 | BattleFieldTargetingAdapter | 战场会话交互态桥接：SessionStarted/Ended 经 BattleFieldView 容器级入口分发（Enter/ExitTargetMode）；订阅 NodeClickedEvent → 转发 TargetSelector.OnTargetClicked；OnValidSetChanged 经 BattleFieldView 按 ValidIds 刷新节点交互态；自注册到 TargetSelector |
| 适配 L6 | HandTargetingAdapter | 手牌会话交互态桥接：经 HandView 分发（Cost 会话候选卡 Highlighted、非候选卡 Dimmed；Effect 会话非发起卡全 Dimmed；发起卡豁免）；OnValidSetChanged 对变化卡重设；订阅 TargetCardClickedEvent → 转发 TargetSelector.OnTargetClicked；SessionEnded 恢复；自注册到 TargetSelector |
| 视图层 | NodeView / CoreView | InteractState 自渲染（暗化/绿色高亮/选中色，优先级：Dimmed > Selected > Focused > Highlighted）；点击一律发布 NodeClickedEvent（合法性由 TargetSelector 校验）；CoreView 承担 SelfCore 会话悬停反馈 |
| 视图层 | CardViewController | 持输入 FSM：Playable 门 + 会话门拦截 Drag/Choosing（§3.6），合法 = 常态运转（Hover 动画即悬停反馈），非法 = Disabled（仅灰化归位）；点击分支（Highlighted 上报 / Dimmed 吞掉 / 会话外翻转 IsSelected）；Choosing 手势轮询（UpdateChoosing：右键取消 / 左键 + 鼠标在 PlayZoneMask 内提交，!IsPointerOver 守卫防点卡误提交）；出牌意图经 PlayedState.OnEnter 直调 CardPlayer.OnPlayRequested（手势统一，分流交给 CardPlayer） |
| 视图层 | PlayZoneMask | 合法打出区域纯几何查询（覆盖屏幕上方 3/4，与战场无关）：raycast 恒关、无事件，ContainsScreenPoint 供 Choosing 轮询提交与 Drag 松手判定；不参与目标选择会话（区别于 §3.2 SelectionMask） |
| 视图层 | BattleFieldView | 会话整体高亮（外框光效）+ Update 轮询判定悬停节点（FocusedId）+ 区域焦点预览（Expander 展开 → SetFocused，锚点缓存）；NodeView/CoreView 生命周期管理 |
| 视图层 | HandView | 手牌布局；SyncHand 末尾逐牌 CanPlay → SetPlayable；EnterTargetMode 全部 SetPlayable(false)、ExitTargetMode 重算恢复；OnValidSetChanged 分发会话上下文（手牌卡唯一写入者，发起卡豁免）；向 adapter 暴露 CardViewController 列表 |
| 视图层 | CardView | 纯渲染：灰化/描边（含 Playable 绿色描边）/动画；无状态机、无输入处理、无静态操作锁（D3） |
| 解析 L2 | TargetResolver | 候选宇宙枚举（TargetType switch）+ ITargetFilter 链过滤 + ResolveTargets；重解析复用同一 Resolve；纯 C# 无 View 依赖，内部读领域状态 |
| 解析 L2 | BoardGeometry | 区域几何工具（GetArea：2×2 边缘收缩） |
| 解析 L2 | ScreenPointGridMapper | 屏幕坐标 → 网格反算（O(1)），仅供 BattleFieldView 轮询 |
| 数据 L1 | 领域模型（BattleFieldModel / CardManager / CardModel） | 可选择对象与代价资源的权威数据源（摧毁态/核心归属/手牌/花色） |

---

## 5. 协议与数据结构

### 5.1 协议层

- 已落地：`ITarget`（仅 `EntityId`）、`ITargetSource`、`TargetType`（AnyNode / SelfCore / AnyCore / CardInHand）、`ITargetExpander` / `AreaExpander`（锚点展开经注入扩展器，AreaShape 不属 Target 契约）、`TargetResult`、`ITargetView`（SetInteractState / SetTargetingContext）、`TargetingSessionRequest`（Source / Reason / HasCost / ArrowOrigin）、`ITargetingViewAdapter`（OnValidSetChanged）；`TargetConstraint` 已删除（无独立消费方，排除职责归 `CostFilter`）
- `ITargetFilter` + `ITargetSource.Filters`（候选合法性过滤，§3.7）

```csharp
/// <summary>目标约束过滤器（纯函数）。由数据装配方构造（支付会话 = SelectCostStep 内嵌 HandCostTargetSource；
/// 卡牌 = CardTargetSource）。TargetResolver 对候选逐一调用；
/// selectedIds = 会话已选集合（动态约束重判用，静态过滤器可忽略）。</summary>
public interface ITargetFilter
{
    bool IsValid(int candidateEntityId, IReadOnlyCollection<int> selectedIds);
}
```

- `ITargetSource.Filters`：`IReadOnlyList<ITargetFilter>`，默认空列表——静态会话（战场目标）不带 filter；支付会话由发起方注入 `CostFilter`（§3.7，规格见 cost-system-architecture.md §2.2）。
- 分工：**候选宇宙枚举（TargetType → 领域集合）留在 TargetResolver**；filter 只做约束过滤（花色/排除/动态剩余需求）。新增约束 = 新增 filter 类，TargetResolver 零改动。

### 5.2 会话上下文

```csharp
/// <summary>会话上下文：选择会话的唯一数据源（纯数据）。TargetSelector 创建并持有；
/// ValidIds 由 TargetSelector 经 TargetResolver 填充（会话开始初始解析；选择变化后重解析，§3.7）；
/// FocusedId 由 BattleFieldView 轮询（战场）或视图自身指针事件（Core/Card）写；
/// TargetSelector 写 SelectedIds；视图读上下文自行推导并渲染视觉。</summary>
public sealed class TargetingSessionContext
{
    public TargetingReason Reason { get; }        // 会话发起原因
    public ITargetSource Source { get; }
    public HashSet<int> ValidIds { get; } = new();   // 可点选候选集；支付会话 = 动态候选集（初始 = 手牌 − 排除出牌卡；每次选择变化后重解析，§3.7；组合合法由候选不变式保证，cost-system-architecture.md §3.2）
    public List<int> SelectedIds { get; } = new();   // 已选实体 Id
    public int FocusedId { get; set; } = -1;         // 悬停焦点（战场轮询 / Core·Card 指针事件写）

    public TargetingSessionContext(TargetingReason reason, ITargetSource source)
    {
        Reason = reason;
        Source = source;
    }
}
```

- `SelectedIds` 变化（点选/取消）→ TargetSelector 重解析 `ValidIds`（§3.7）。

### 5.3 TargetSelector API

```csharp
public class TargetSelector : SceneSingleton<TargetSelector>   // Managers.SceneSingleton
{
    // 场景引用仅剩这两项，与 TargetSelector 打包为跨场景复用预制体（TargetingService）
    [SerializeField] private SelectionMask _selectionMask;   // Mask Canvas 位于背景与 View 之间
    [SerializeField] private Arrow _arrow;

    // 适配器注册表（运行时，非 Inspector 接线）——仅会话适配定位（无放行查询通道）
    private readonly Dictionary<TargetType, ITargetingViewAdapter> _adapters = new();
    private ITargetingViewAdapter _activeAdapter;
    private TargetingSessionContext _context;             // 当前会话（null = 无会话）
    private UniTaskCompletionSource<TargetResult> _tcs;   // 当前会话完成源
    private readonly List<List<int>> _groups = new();     // 已选组（一次点选展开为一组；组数达 RequiredCount → Finish）

    public void RegisterAdapter(TargetType type, ITargetingViewAdapter adapter);
    public void UnregisterAdapter(TargetType type);

    // 会话唯一入口：非 async 方法，直接返回内部 TCS 的 Task——
    // await 方确认时收到 TargetResult，取消时收到 OperationCanceledException
    // request 结构见 §5.7
    public UniTask<TargetResult> BeginTargetingAsync(TargetingSessionRequest request);

    public void Cancel();                            // 右键轮询 / Mask 点击 / 会话发起方调用 → _tcs.TrySetCanceled()
    public void OnTargetClicked(int entityId);       // 输入汇聚（悬停不经此通道）

    // 显示方案判定——纯函数
    public static bool ShouldShowArrow(TargetingReason reason, ITargetSource source);
    public static bool ShouldEnableMask(TargetingReason reason, bool hasCost);   // Cost 或效果卡有代价
}
```

**会话流程（BeginTargetingAsync）**：

1. 守卫：已有会话 → 警告并返回已取消任务；`_adapters` 查无 `request.Source.TargetType` → 警告 + 拒绝会话（同上）。通过后创建 `UniTaskCompletionSource<TargetResult>` 作为本次会话完成源
2. 显示方案判定 → 创建 `TargetingSessionContext(request.Reason, request.Source)` → **`TargetResolver.Resolve(request.Source)` 初始填充 `Context.ValidIds`**
3. 广播 `TargetingSessionStarted{Context}`——adapter 经容器视图（BattleFieldView/HandView）分发 SetInteractState + `BattleFieldView.EnterTargetMode(context)`（战场轮询启动）
4. `ShouldEnableMask(request.Reason, request.HasCost)` → 激活 SelectionMask（子弹无代价 → 无 Mask）
5. `ShouldShowArrow(request.Reason, request.Source)` → ShowArrow(request.ArrowOrigin)

**点击处理**：`Context.ValidIds.Contains(entityId)` 不通过 → 忽略；通过 → 经注入的 `ITargetExpander` 展开（无扩展器为单点组；有扩展器则输出必须全部 ⊆ ValidIds，任一不合法按无效点击处理）→ 组管理（组内再点取消该组；RequiredCount=1 时新点替换旧选）→ 同步写 `Context.SelectedIds` → **重解析（§3.7）：重跑 Resolve（SelectedIds 恒保留在 ValidIds），经 `_activeAdapter.OnValidSetChanged(Context)` 通知视图重设** → 组数达 RequiredCount → Finish(result)。

**右键取消轮询 / Finish 内部顺序约定**：Cancel 幂等；Ended 广播 → 清理 + HideArrow/停 Mask → 完成 TCS——Finish 时 `TrySetResult(result)`、Cancel 时 `TrySetCanceled()`，await 方收到结果或 OperationCanceledException，保证多步无残留。

### 5.4 事件协议

```csharp
public struct TargetingSessionStarted : IEvent { public TargetingSessionContext Context; }
public struct TargetingSessionEnded : IEvent { }
public struct TargetCardClickedEvent : IEvent { public int CardId; }   // ✅ 已落地
public struct NodeClickedEvent : IEvent { public int NodeId; }        // ✅ 已落地
// TargetingSelectionChanged 不存在（SelectedIds 在上下文中，视图自读）
// ValidIds 重解析后经活动 adapter 直调 OnValidSetChanged 通知（不经事件，§5.6）
// EnterTargetMode / ExitTargetMode 不引入——出牌意图改直调（CardViewController FSM → CardPlayer，§6）
```

`TargetCardClickedEvent`：会话中 Highlighted 卡点击由视图经 EventBus 上报（视图交互态即合法性，不回调 TargetSelector）；HandTargetingAdapter 订阅并转发 `TargetSelector.OnTargetClicked`（§5.6）。

`NodeClickedEvent`：节点点击由 NodeView 一律发布（会话内外）；BattleFieldTargetingAdapter 订阅并转发 `TargetSelector.OnTargetClicked`，合法性由 TargetSelector 经 ValidIds 校验（Dimmed 节点点击被丢弃，§5.6）。

### 5.5 SelectionMask

```csharp
public class SelectionMask : Image, IPointerClickHandler
{
    public void OnPointerClick(PointerEventData eventData)
        => TargetSelector.Instance?.Cancel();

    // 无 IsRaycastLocationValid 放行重写——合法 View 在 Mask 之上，
    // 射线先命中 View；非法 View 保持 raycastTarget 吞点击，
    // 仅空白区域射线到达 Mask → 取消
}
```

- 纯全屏 Image + 点击取消；**无任何合法集查询逻辑**。
- Canvas 层级：背景之上、View 之下（§3.2 图）；不参与卡牌显示排序。
- 手牌会话中：非法卡保持 raycastTarget 吞点击 → 仅空白区域射线到达 Mask → 取消；合法卡在 Mask 之上，事件天然到达。战场会话同理。

### 5.6 输入桥接层（TargetingViewAdapter）

```csharp
/// <summary>选择会话的交互态桥接接口——注册表仅用于会话适配定位；
/// 适配器对 TargetSelector 无同步查询义务，行为经 EventBus 事件自驱动。</summary>
public interface ITargetingViewAdapter
{
    void OnValidSetChanged(TargetingSessionContext context);  // 会话中重解析后通知（静态会话可空实现，§3.7）
}
```

**BattleFieldTargetingAdapter**（MonoBehaviour，并列挂于战场场景，持 BattleFieldView 单向引用；OnEnable 注册 `AnyNode`（SelfCore/AnyCore 待 CoreView 落地后接入）+ 订阅 2 个 Targeting 事件 + `NodeClickedEvent`）：

| 会话职责 | 细节 |
|---------|------|
| SessionStarted | `Context.ValidIds` 已由 TargetSelector 填充——adapter 不计算合法集；**经 BattleFieldView（战场视图唯一写入者）分发**：`BattleFieldView.EnterTargetMode(context)`（视图层整体高亮（外框光效）+ 按 ValidIds 分发 Dimmed/Highlighted + 启动 Update 轮询） |
| OnValidSetChanged | 经 `BattleFieldView.OnValidSetChanged(context)` 按 ValidIds 重设全部节点 InteractState（SetInteractState 内部重绘——选中节点即时切换选中色，交互态随合法集刷新） |
| 点击转发 | 订阅 `NodeClickedEvent` → `TargetSelector.OnTargetClicked(nodeId)`（NodeView 会话内外一律发布该事件；合法性由 TargetSelector 经 ValidIds 校验） |
| SessionEnded | `BattleFieldView.ExitTargetMode()` + 全部视图 SetInteractState(Normal)（视图自行恢复常态视觉与交互） |
| （无悬停轮询职责） | 战场悬停轮询在 **BattleFieldView.Update** 内执行（§3.5），adapter 不每帧参与 |

**HandTargetingAdapter**（MonoBehaviour，持 HandView 引用；OnEnable 注册 `CardInHand` + 订阅事件。手牌卡交互态的**唯一写入者是 HandView**——adapter 只调 HandView 的容器级入口，不直接调用 CardViewController 的 ITargetView 方法。`HandView.EnterTargetMode` 统一执行：全部手牌 `SetPlayable(false)`（Playable 轴关闭，§3.6）；`ExitTargetMode` 逐牌重算恢复）：

| 会话职责 | 细节 |
|---------|------|
| SessionStarted（Reason == Cost） | `Context.ValidIds` 已填充（动态候选集，§3.7）；经 `HandView.EnterTargetMode(context)` 分发：候选卡 Highlighted（Valid 描边）、非候选卡 Dimmed（暗化 + FSM Disabled）；**发起卡豁免**（HandView 跳过 IsPlayed 的发起卡——PlayedState 等待中；SetInteractState 对发起卡直接返回，双保险） |
| SessionStarted（Reason == Effect） | 经 `HandView.EnterTargetMode(context)`：手牌非发起卡**全部 Dimmed**（吞点击——防会话中拖出另一张牌）；发起卡豁免 |
| OnValidSetChanged | 经 HandView 对 InteractState 发生变化的卡重设（diff 后最小更新，§3.7） |
| 点击转发 | 订阅 `TargetCardClickedEvent` → `TargetSelector.OnTargetClicked(entityId)`（视图交互态即合法性，视图不回调 TargetSelector） |
| SessionEnded | `HandView.ExitTargetMode()` + 全部 CardViewController SetInteractState(Normal)；Playable 由 HandView 逐牌重算恢复（§3.6） |
| （无轮询/标志读取） | 不遍历合法卡读 IsPointerOver——合法卡 FSM 正常运转，Hover 动画即悬停反馈 |

### 5.7 数据结构一览

| 结构 | 定义 | 说明 |
|------|------|------|
| `TargetingSessionRequest` | `{ ITargetSource Source; TargetingReason Reason; bool HasCost; Transform ArrowOrigin; }` | 会话发起方一次性提供的全部参数（HasCost 决定 Mask 判定；ArrowOrigin 供箭头使用，Cost 会话为 null） |
| `TargetingSessionStarted` | `struct : IEvent { TargetingSessionContext Context; }` | 会话开始广播（§5.4）；上下文引用随事件分发 |
| `TargetingSessionEnded` | `struct : IEvent { }` | 无载荷——结束只需"恢复常态"信号 |
| `TargetResult` | `record(ITargetSource Source, IReadOnlyList<ITarget> Targets)` + 便捷属性 `IReadOnlyList<int> TargetIds` | TargetIds 与 ValidIds/SelectedIds 同币种（int），供 PaymentSession.Reserve 与结算消费（card-play-action-step-design.md §4.2） |

---

## 6. 完整交互流程

### 6.1 打出手势（统一）

会话外（常态）：手牌可打出卡绿色描边（HandView.SyncHand 刷新）；不可打出卡正常边框、Drag/Choosing 门关闭（§3.6）。点击与拖拽均为合法手势；两阶段均无箭头。

**路径 A：点击**

```
点击任意可打出卡 → Hover → Choosing（IsSelected）
  → ChoosingState.OnEnter: SetChoosing（1.25 放大置顶）
  → 提交：ChoosingState.OnUpdate 轮询（UpdateChoosing）：左键 + !IsPointerOver + 鼠标在 PlayZoneMask 内（覆盖屏幕上方 3/4，与战场无关）→ CardViewController.Play()
  → 取消：右键任意位置（UpdateChoosing 轮询，与射线无关）/ 再点卡 → CancelChoosing()（IsSelected=false → 回 Idle）
```

**路径 B：拖拽**

```
拖拽任意可打出卡 → Hover → Drag（跟手）
  → 提交：松手于合法区域内（OnEndDrag → PlayZoneMask.ContainsScreenPoint，与射线无关）→ Play()
  → 取消：松手于合法区域外（手牌区）→ 归位（回 Idle）
```

### 6.2 提交后：PlayedState 等待

```
Play() → IsPlayed=true → FSM 进入 PlayedState（视觉同 Hover：1.25 放大上移置顶，不持操作锁）
  → PlayedState.OnEnter: NotifyPlayRequested → CardPlayer.OnPlayRequested(cardId)（直调，唯一发出点；CardPlayer 为 SceneSingleton，经静态 Instance 访问）
  → 会话成功 → 卡牌由 CardViewPool 回收（PlayedState 结束，不归位）
  → 会话取消 → CardViewController.NotifyCancelled()（IsPlayed=false、IsSelected=false → Played → Idle，卡回手）
```

### 6.3 CardPlayer 流程（示例：瞄准）

```
→ CostSystem.CanPlay 校验 → 不通过 → NotifyCancelled()（卡回手）
→ PlayCardAsync（ActionStep 链，详见 card-play-action-step-design.md）
    ⓪ 无需会话的卡（无代价且无目标）: 直接执行；Random 卡（盲击/探风，零代价）: 不经步骤链——Resolve 候选后经 RngSystem.CardTarget 随机抽取 → 直连提交
    ① SelectCostStep（TargetingReason.Cost；有代价卡，瞄准 = 弃 2 张任意色；无代价卡跳过）:
        → BeginTargetingAsync(request{Source=HandCostTargetSource（SelectCostStep 内嵌，CostFilter 注入 excludeEntityId）, Reason=Cost, HasCost=true})
        → 显示方案: 无箭头；SelectionMask 开（背景暗化）
        → adapter: 经 HandView 分发——候选卡 Highlighted（Valid 描边）、非候选卡 Dimmed（暗化+Disabled）；发起卡豁免（IsPlayed，保持 Played 等待）
        → 玩家点选（TargetCardClickedEvent → OnTargetClicked）→ 重解析（剩余花色需求下重判候选，§3.7）；再点已选卡 = 取消该卡并重解析
        → 点满自动确认 → Payment.Reserve + Validate（CardPlayer.HandleStepResult 内）
    ② SelectTargetStep·探查（TargetingReason.Effect, RequiredCount=1）:
        → 显示方案: 箭头开（发起卡原位 → 鼠标）；SelectionMask 开（有代价）
        → adapter: 非摧毁节点 Highlighted、摧毁节点 Dimmed（暗化+吞点击）；BattleFieldView 轮询启动；手牌非发起卡全 Dimmed（§5.6）
        → 悬停合法节点 → BattleFieldView 轮询写 FocusedId → 节点悬停视觉
        → 点击合法节点 → 立即确认 → Debug 结算探查 A
        → 点击非法 ITargetView → 吞点击（无操作不取消，未来文字/音效挂点）；点击空白区域 → 穿透至 SelectionMask → 取消
    ③ SelectTargetStep·攻击: 同② → Debug 结算攻击 B
    ④ Payment.Commit()（支付牌 ConsumeCards）→ 打出动画 → CardManager.PlayCard(瞄准)（出牌卡 Hand→Played）
      → 效果结算（Debug 级）→ CardViewPool 回收
      （动画须在 PlayCard 前：PlayCard 触发 CardZoneChangedEvent → HandView 回收视图）
```

### 6.4 取消

```
取消入口: SelectionMask 点击 / TargetSelector 右键轮询 / 会话发起方（CardPlayer）
  → Cancel() → 广播 SessionEnded（adapter: 视图 SetInteractState(Normal)、BattleFieldView 停止轮询）
  → _tcs.TrySetCanceled() → await 方收到 OperationCanceledException → PlayCardAsync 中止链
  → Payment.Cancel()（Reserve 仅记录、无副作用）→ CardViewController.NotifyCancelled()（Played → Idle，卡回手）

打出前取消（未进入会话）:
  Choosing: 右键任意位置（UpdateChoosing 轮询）/ 再点卡 → CancelChoosing() → 回 Idle
  Drag: 松手于合法区域外（手牌区）→ 归位（回 Idle）
```

---

## 7. 涉及文件清单

### 新增

| 文件 | 内容 |
|------|------|
| `Assets/Scripts/Gameplay/Target/TargetingReason.cs` | TargetingReason 枚举 ✅ 已落地 |
| `Assets/Scripts/Gameplay/Target/InteractState.cs` | InteractState 枚举 ✅ 已落地 |
| `Assets/Scripts/Gameplay/Target/ITargetFilter.cs` | 目标约束过滤器接口（纯函数，§5.1）✅ 已落地 |
| `Assets/Scripts/Gameplay/Card/CardTargetSource.cs` | 卡牌 ITargetSource 实现（CardModel.AsTargetSource 引用；装配静态 filter 链，§5.1） |
| `Assets/Scripts/Gameplay/Target/SelectionMask.cs` | 全屏暗色 Image + 点击取消（无放行重写） |
| `Assets/Scripts/Gameplay/Target/TargetResolver.cs` | 纯 C# 合法性解析 + 区域展开 |
| `Assets/Scripts/Gameplay/Target/TargetingSessionContext.cs` | 会话上下文（Reason/ValidIds/SelectedIds/FocusedId）✅ 已落地 |
| `Assets/Scripts/Gameplay/Card/Runtime/PlayZoneMask.cs` | 合法打出区域纯几何查询：ContainsScreenPoint（raycast 恒关、无事件）✅ 已落地；提交/取消由 ChoosingState.OnUpdate 轮询承担（§6.1） |
| `Assets/Scripts/Gameplay/Card/CardViewFSM/CardViewStates/PlayedState.cs` | 打出后等待态：OnEnter 直调 CardPlayer.OnPlayRequested（§6.2）✅ 已落地 |
| `Assets/Scripts/Gameplay/Target/TargetingSessionRequest.cs` | 会话请求 DTO（Source/Reason/HasCost/ArrowOrigin） |
| `Assets/Scripts/Gameplay/BattleField/ScreenPointGridMapper.cs` | 网格坐标反算（O(1)，战场轮询用） |
| `Assets/Scripts/Gameplay/BattleField/BattleFieldTargetingAdapter.cs` | 战场交互态桥接（经 BattleFieldView 分发 Enter/ExitTargetMode/OnValidSetChanged；订阅 NodeClickedEvent 转发 OnTargetClicked；仅注册 AnyNode——SelfCore/AnyCore 待 CoreView 落地） |
| `Assets/Scripts/Gameplay/Hand/HandTargetingAdapter.cs` | 手牌交互态桥接（SetInteractState 分发 + TargetCardClickedEvent 转发，§5.6） |
| `Assets/Scripts/Gameplay/BattleField/Core/CoreView.cs` | 核心 UIGO：图标 + InteractState 渲染 + 指针事件（⏸ 暂缓：核心位移未实施） |
| `Assets/Scripts/Gameplay/Card/CostSystem.cs` | 静态代价判定：CanPlay / CanCompletePayment + `CostData` + `CostFilter`（规格见 cost-system-architecture.md）✅ 已落地 |
| `Assets/Scripts/Gameplay/Card/ActionSteps/` | IActionStep / ActionContext / SelectCostStep / SelectTargetStep（详见 card-play-action-step-design.md） |

### 修改

| 文件 | 变更 |
|------|------|
| `TargetSelector.cs` | 重写为指挥中心：SceneSingleton、BeginTargetingAsync（TargetingSessionRequest 入参）、显示方案纯函数、Mask/箭头开关、事件广播、右键轮询、Finish 顺序（完成内部 TCS）、TargetResolver 填充 ValidIds、选择变化后重解析 + adapter OnValidSetChanged 通知（§3.7）；**移除**：实体/视图注册表、SetHighlight 驱动、放行查询转发、合法性计算 |
| `ITargetView.cs` | ✅ 已落地（SetInteractState + SetTargetingContext），无待办 |
| `ITargetSource.cs` | `Filters`（`IReadOnlyList<ITargetFilter>`，默认空，§5.1）；`Constraint` 已移除（TargetConstraint 删除） |
| `TargetType.cs` | ✅ 已落地（HighlightState 保留为视图内部词汇）；**TargetingMode 枚举不引入**（代码中不存在） |
| `NodeView.cs` | SetInteractState 渲染（暗化/绿色高亮/选中色 `_selectedColor`，优先级：Dimmed > Selected > Focused > Highlighted，悬浮不覆盖选中色）；OnPointerClick 一律发布 NodeClickedEvent（会话内由 BattleFieldTargetingAdapter 转发）；无 TargetSelector 直调、无 RegisterView、无 OnPointerEnter/Exit 上报 |
| `CoreInfo`（所在文件） | 实现 ITarget（EntityId = CoreId，纯身份） |
| `BattleFieldView.cs` | Enter/ExitTargetMode（SetTargetingContext 分发 + OnValidSetChanged 按 ValidIds 分发 InteractState + 外框光效 `_frameGlowImage`）+ Update 轮询判定节点（§3.5）+ 区域焦点预览（FocusedId → Expander 展开 → SetFocused 预览 diff，锚点缓存）+ 叠层/Badge 视觉管理 + 暴露 NodeViews（CoreView 生命周期暂缓） |
| `HandView.cs` | SyncHand 末尾逐牌 CanPlay → SetPlayable；EnterTargetMode 全部 SetPlayable(false)、ExitTargetMode 逐牌重算恢复；OnValidSetChanged 上下文分发（手牌卡唯一写入者，发起卡豁免（跳过 IsPlayed））；暴露 CardViewController 列表给 HandTargetingAdapter |
| `CardViewController.cs` | ✅ 已落地：ITargetView 实现（SetInteractState/SetTargetingContext/EnterDisabled/ExitDisabled/ClearSessionSelection）；IsPlayable 轴（SetPlayable 仅 HandView 写，§3.6）；IsPlayed + Play/CancelChoosing/NotifyCancelled（PlayedState 打出后等待）；UpdateChoosing（Choosing 手势轮询：右键取消 / 左键 + !IsPointerOver + PlayZoneMask 内提交，§6.1）；点击分支（Highlighted 经 TargetCardClickedEvent 上报 / Dimmed 吞掉 / 会话外翻转 IsSelected，不可交互时不翻转）；输入隔断守卫（IsDisabled/IsPlayed）；防穿透翻转仅会话外生效（§3.3）；TargetSelector 事件订阅与 CurrentChoosingCard 静态已删除；PlayedState.OnEnter 经 CardPlayer.Instance（SceneSingleton）直调 OnPlayRequested |
| `CardView.cs` | ✅ 已落地：描边三通道（playable 绿 / valid / selected 金 16 宽，ApplyOutline 优先级收敛，§3.3/§3.6）；操作锁（`IsOperating`/`IsThisOperating`/`SetOperating`）**保留**——仅由 CardViewController.Update 在会话外用于防穿透翻转（§3.3） |
| `CardViewFSM.cs` | ✅ 已落地：6 状态（+PlayedState）；Hover→Choosing/Hover→Drag 加 IsPlayable 门；手势统一（点击任意可打卡进 Choosing，分流交给 CardPlayer）；Drag/Choosing→Played 与 →Idle 谓词互斥（HashSet 无序）；Played→Idle 取消回位 |
| `CardViewPool.cs` | ✅ 已落地：纯池化（Get 时 Initialize / Release 时 Reset），无外部引用注入 |
| `ChoosingState.cs` | ✅ 已落地：无 TargetSelector 直调、无 Mask 开关；OnUpdate 轮询提交/取消（Owner.UpdateChoosing，§6.1）；出牌请求改由 PlayedState.OnEnter 发出 |
| `DragState.cs` | ✅ 已落地：拖拽跟手不变；松手合法区域判定在 OnEndDrag（Mask containment），提交打出经 PlayedState（不再从 DragState 直调 OnPlayRequested；OnPlayCancelled 已废除） |
| `CardPlayer.cs` | ✅ 已落地（SceneSingleton）：OnPlayRequested（CanPlay 校验 → Random 卡直连 RngSystem.CardTarget / 其余走 ActionStep 链）；PlayCardAsync（try/finally 对称 OnExit；catch OperationCanceledException → Payment.Cancel + NotifyCancelled）；提交边界 Payment.Commit → 动画 → PlayCard；无输入职责（Choosing 手势归 CardViewController.UpdateChoosing） |
| `Events.cs` | TargetingSessionStarted{Context}/SessionEnded ✅ 已落地；TargetCardClickedEvent{CardId} ✅ 已落地；NodeClickedEvent{NodeId} ✅ 已落地（节点点击上报，BattleFieldTargetingAdapter 转发，§5.4）；EnterTargetMode/ExitTargetMode 不引入（出牌意图改直调，§6） |
| `CardManager.cs` | `ConsumeCards`（原子 Hand→Discard + CardDiscardedEvent）与 `PlayCard`（Hand→Played），按 card-manager-architecture.md |
| `BoardGeometry.cs` | `GetArea(anchorId, AreaShape)`（None 锚点自身 / Cross 锚点+正交邻点越界裁剪 / Grid2x2 边缘收缩） |
| `RandomManager`（相关） | `CardTarget` 与 `CoreMove` 随机流（核心随机位移） |

### 删除

| 文件 | 说明 |
|------|------|
| `BackgroundClickHandler.cs` | ✅ 已删除；职责由 SelectionMask 承担 |
| `TargetingFilter.cs` / `TargetEqualityComparer.cs`（旧静态过滤与比较器） | ✅ 已删除；由 TargetResolver / ITargetFilter 取代（TargetSelector 旧实现仍引用二者，重写时一并清除） |
| `TargetConstraint.cs` | ✅ 已删除；无独立消费方——花色约束归 CostSystem / CostFilter，排除出牌卡由 `CostFilter` 构造注入 `excludeEntityId` |
| CardViewController 的 TargetSelector 事件订阅（OnTargetConfirmed/OnTargetCancelled）与 NotifyUsed 回调 | ✅ 已删除；取消统一由 CardPlayer 直调 NotifyCancelled（§6.4） |
| ~~SelectionMask 放行重写 / IsScreenPointOverValidTarget 通道~~ | 不引入（由背景/View 分层设计解决，§3.2） |

---

## 8. 验收标准

- [ ] 打出子弹（无代价）：箭头从卡牌原位指向鼠标；非法目标暗化（点击吞掉无操作）；悬停合法节点有反馈；点击确认；**无背景暗化（无 Mask）**
- [ ] 打出单目标有代价牌（地雷/照明弹）：箭头从卡牌原位指向鼠标；非法目标暗化（点击吞掉）；悬停合法节点有反馈；点击确认；背景暗化（Mask）
- [ ] 打出急袭（2 目标）：无箭头；合法节点高亮可点选、非法节点暗化（点击吞掉）、背景暗化；点满 2 个自动确认；已选再点取消
- [ ] 打出扫视：箭头跟随鼠标，悬停时 2×2 区域跟随预览（含边缘收缩），点击确认返回 4 节点
- [ ] 打出瞄准：两步点选（探查→攻击），每步箭头模式；任一步右键任意处取消 = 整牌回手牌（代价退回）
- [ ] 打出烟雾：一步选择——箭头模式选己方真实核心（CoreView 悬停反馈），结算后核心随机移动到相邻非摧毁节点
- [ ] 打出有代价牌：先 Cost 会话（合法手牌高亮、其余手牌暗化+吞点击、背景暗化、无箭头），再 Effect 会话；组合合法性由 PaymentSession 校验
- [ ] 点击空白区域（Mask）→ 取消；点击非法目标 → 吞掉无操作不取消
- [ ] 视图契约：SetInteractState 内部完成暗化/高亮 + raycastTarget 开关；无 SetHighlight 外部驱动；HighlightState 仅视图内部使用
- [ ] TargetSelector：无实体注册表、无视图注册表、无合法性计算、无放行查询、无渲染代码；ITarget 仅 EntityId；注册表仅会话适配定位
- [ ] 连续多步选择（瞄准两步）之间无残留：第一步 SessionEnded 后视图恢复 Normal、轮询停止，第二步 SessionStarted 重新激活（Finish 顺序保证）
- [ ] 战斗外可用：移除场景中两个 adapter 后 TargetingService 仍可正常挂载（BeginTargeting 查无 adapter → 警告拒绝，不报错）
- [ ] 代价验收（详见 cost-system-architecture.md §11）：取消出牌 → 支付牌未离开手牌、余烬无变化；CanPay=false 的卡不可打；Commit 与 PlayCard 独立按序
- [ ] 会话外预显示：可打出卡绿色描边；不可打出卡正常边框；拖拽/点击不可打出卡不进入 Drag/Choosing
- [ ] 会话开始：手牌绿色描边统一关闭；会话结束：按 CanPlay 逐牌恢复
- [ ] 急袭支付动态重判：初始候选（除发起卡）全 Highlighted；选 1 张非红（任意槽）后非红卡变 Dimmed；再点已选卡取消后恢复 Highlighted
- [ ] 手势统一：点击任意可打出卡 → Choosing；再点卡 / 右键任意位置（UpdateChoosing 轮询）取消回 Idle
- [ ] 点击合法区域（UpdateChoosing 轮询：左键 + !IsPointerOver + 鼠标在 PlayZoneMask 内，屏幕上方 3/4）→ Play() → PlayedState（卡保持放大上移等待）；会话成功由对象池回收、失败取消回 Idle
- [ ] 拖拽松手于合法区域内 → 打出；松手于手牌区（合法区域外）→ 归位取消
- [ ] PlayZoneMask 无射线（点击战场正常穿透）；右键任意位置（含 Mask 上方、其他卡上方、手牌区空白）→ 取消 Choosing；点卡探入 Mask 边界部分 → 取消而非提交（!IsPointerOver 守卫）
- [ ] 打出两阶段（Choosing/Drag）均无箭头；箭头仅在 Effect 单目标会话出现
- [ ] 发起卡在 Cost/Effect 会话全程保持 Played 状态（豁免分发，不被 Dimmed/Disabled 打断）
- [ ] Effect 会话期间手牌非发起卡全 Dimmed 且吞点击；会话结束恢复 Normal + Playable 视觉
- [ ] 防穿透翻转仅会话外生效：会话外手牌悬停/拖拽无穿透、无振荡；会话期间 Dimmed/Highlighted 卡保持 raycastTarget（吞点击/可点选）
- [ ] 重解析幂等：战场静态会话点选/取消不产生视觉变化；TargetSelector 无花色语义（剩余需求判定在 CostSystem/filter）
