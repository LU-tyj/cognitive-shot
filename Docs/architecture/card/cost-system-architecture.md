---
title: "CostSystem 代价系统架构设计"
status: reviewing
last_updated: 2026-08-25
last_published: null
related:
  - card-ugui-view-design.md
  - card-manager-architecture.md
  - card-play-targeting-design.md
  - ../target/target-system-architecture.md
  - ../plan/2026-08-21-target-selector-revision.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/core/02-core-rules.md
---

# CostSystem 代价系统架构设计

**项目：** Cognitive Shot
**版本：** v1.1
**状态：** Reviewing（待确认后实施）
**最后更新：** 2026-08-25

---

## 1. 概述

### 1.1 背景与目标

"选择效果目标"与"选择代价"在 UI 上都表现为"玩家选择一个对象"，但领域语义不同：

```text
选择效果目标：我要对什么对象使用效果？
选择代价：    我要付出什么资源才能使用这个效果？
```

二者必须由不同系统承载：**TargetSelector** 是通用选择服务（玩家这一步选择了什么），**CostSystem** 是代价规则与支付流程（为了做这件事需要付出什么、如何支付）。GDD 初始牌组（§4.6）已包含弃 1 张 / 弃 2 张 / 弃指定花色 / 多色组合（急袭 1 红 + 1 任意）等多档代价，且未来存在 HP 代价与混合代价——代价已构成独立游戏机制，不应作为 TargetSelector 的特殊 TargetType 存在。

### 1.2 一句话边界

| 模块 | 决定 |
|------|------|
| `CardPlayer` | 这张牌接下来要做什么 |
| `CostSystem` | 为了做这件事，需要付出什么，以及如何支付 |
| `TargetSelector` | 玩家这一步选择了什么 |
| `TargetResolver` | 哪些对象是合法可选择的 |
| `EffectSystem` | 选择完成后，游戏状态如何变化 |
| `View` | 选择状态如何显示以及如何接收玩家输入 |

### 1.3 设计决策索引

本系统规格与 `../plan/2026-08-21-target-selector-revision.md` v4.0 联动，对应决策：

| # | 决策 | 结论（详见对应章节） |
|---|------|---------------------|
| D29 | CostSystem 独立成系统 | 代价规则/支付流程与目标选择分离（§4） |
| D30 | 支付模型 | Select → Reserve → 整牌确认 → Commit；取消出牌 → Release 退回（§5） |
| D31 | TargetSelector 注册表收缩 | 改名为 TargetingViewAdapterRegistry，仅输入桥接路由（见计划文档 v4.0） |
| D34 | TargetConstraint.RequiredSuits | 与 CardCostSpec.RequiredSuits 对齐（§3.2） |
| D35 | 出牌卡与支付牌的提交边界 | Commit 只消耗支付牌，出牌卡经 PlayCard 进 Played 区（§6） |

---

## 2. 与 TargetSelector 的边界（语义无关）

TargetSelector 是**语义无关**的选择服务：它只认请求形状（`TargetType` / `RequiredCount` / `Constraint`），不知道 `CardInHand = 支付代价` 还是 `CardInHand = 奖励选卡`。语义由**会话发起者**决定——支付选牌会话的发起者是 **CostSystem**：

```text
CostSystem
    │ 构造 ITargetSource（CardInHand + RequiredCount + Constraint，计划文档 v4.0 §5.1）
    ▼
TargetSelector.BeginTargetingAsync(TargetingSessionRequest{Source, Reason=Cost, HasCost=true})
    │ 会话内：TargetResolver 解析 ValidIds、View 渲染、点击汇聚
    ▼
TargetResult.TargetIds → 回到 CostSystem（Reserve + 组合校验）
```

**TargetSelector 不承担**：代价规则、支付组合校验、弃牌执行、HP 扣除。**CostSystem 不承担**：选择会话管理、视图表现、输入处理——它只是会话的发起者与结果的消费者。

---

## 3. 数据模型

### 3.1 CardCostSpec（复用现有数据结构，不新造）

`card-ugui-view-design.md` §2.2 已定义 `CardCostSpec`（`[Serializable]` 纯 C#，嵌入 `CardDataSo`）。CostSystem 直接复用：

```csharp
// 现有定义（card-ugui-view-design.md §2.2，此处仅引用运行时语义）
字段:
  DiscardCount (int)                 弃牌数量（0 = 无消耗代价）
  RequiredSuits (List<CardSuit>)     颜色要求（如地雷=[Red]；急袭=[Red] 表示 1 红 + 1 任意）
  HpCost (int)                       可选 HP 代价，0 = 无

派生:
  AnyCount => DiscardCount - RequiredSuits.Count   无色（任意）槽数
```

运行时语义对照（GDD §4.6 初始牌组）：

| 卡牌 | DiscardCount | RequiredSuits | HpCost | 语义 |
|------|-------------|---------------|--------|------|
| 盲击 / 探风 | 0 | [] | 0 | 零代价 |
| 子弹 | 0 | [] | 0 | 零代价（无支付会话；目标会话 = Effect 单节点：箭头、无 Mask，见 target-system-architecture.md §2） |
| 扫视 / 烟雾 | 1 | [] | 0 | 弃 1 张任意 |
| 瞄准 | 2 | [] | 0 | 弃 2 张任意 |
| 地雷 | 1 | [Red] | 0 | 弃 1 张红 |
| 照明弹 | 1 | [Blue] | 0 | 弃 1 张蓝 |
| 急袭 | 2 | [Red] | 0 | 弃 1 张红 + 1 张任意 |
| （未来 Run 奖励） | 任意 | 任意 | >0 | HP 代价 / 混合代价（HP = 余烬预算 × 2，GDD §2.4.2） |

- 不含余烬预算（EmberBudget）——仅设计期度量，不入运行时数据（与 card-ugui-view-design.md 一致）。
- 宝石槽最多 3 个（GDD 约束）；混合代价（弃牌 + HP）由同一 CostSpec 表达，一次支付流程内处理。

### 3.2 TargetConstraint.RequiredSuits（D34）

协议层 `TargetConstraint` 现有字段 `RequiredSuit`（单 `CardSuit`，2026-08-24 核实代码）无法表达急袭"1 红 + 1 任意"。实施时扩展为：

```csharp
public sealed class TargetConstraint
{
    public IReadOnlyList<CardSuit> RequiredSuits { get; }  // 空 = 无要求；与 CardCostSpec.RequiredSuits 对齐（D34）
    public int ExcludeEntityId { get; }             // -1 = 无；代价选择排除出牌卡自身
    public static TargetConstraint None { get; }
}
```

- 花色需求由 **CostSystem 写入、TargetResolver / PaymentSession 解释**——TargetSelector 只传递约束，不解读游戏语义。
- 排除字段保持现有语义不变（协议层 v3.0 已实现的部分最小化改动）；邻接字段 `AdjacentToEntityId` 随 Q4 决议移除（随机位移后无消费方，target-system-architecture.md §8）。

### 3.3 排除出牌卡自身

GDD §2.4.2："从手牌中消耗 X 张**其他牌**"——支付牌不能是出牌卡本身。支付选牌会话的 `Constraint.ExcludeEntityId = 出牌卡 EntityId`，由 CostSystem 在构造 ITargetSource 时写入。

---

## 4. 类形态（D20 判定 + D29）

按计划文档 §3.5 的类形态判定规则：

| 类 | 形态 | 职责 |
|----|------|------|
| `CostSystem` | **静态无状态规则服务**（纯 C#） | 规则计算：CanPay / ValidatePayment / BuildTargetRequest。依赖经参数显式传入，不持任何状态 |
| `PaymentSession` | **纯 C# 短生命周期状态对象** | 一次出牌内的支付流程状态：Spec / ReservedIds / State；由 CardPlayer 每次出牌创建持有 |

```csharp
public static class CostSystem
{
    // 可支付判定：手牌（花色/数量）+ 当前 HP。依赖显式传入（纯函数，D20 风格）
    public static bool CanPay(CardCostSpec spec, IReadOnlyList<CardModel> hand, int currentHp);

    // 组合校验：ReservedIds 能否一一满足 RequiredSuits + 剩余任意槽
    public static bool ValidatePayment(CardCostSpec spec, IReadOnlyList<CardModel> reservedCards);

    // 构造支付选牌会话的 ITargetSource（CardInHand + RequiredCount + RequiredSuits + 排除出牌卡）
    public static ITargetSource BuildTargetRequest(CardCostSpec spec, int excludeEntityId);
}

public sealed class PaymentSession
{
    public CardCostSpec Spec { get; }
    public List<int> ReservedIds { get; }    // 仅记录，不触发任何领域变更
    public PaymentState State { get; private set; }   // Selecting → Reserved → Committed / Cancelled

    public void Reserve(IEnumerable<int> cardIds);    // 玩家确认选牌后调用（组合校验在此或由 CardPlayer 显式调用）
    public void Commit();                             // ConsumeCards + HP 扣除（经领域服务，原子）
    public void Cancel();                             // Release——无领域变更
}
```

**关键边界：`PaymentSession` 不是领域资源管理器。** 它只保存 `Spec / ReservedIds / State`；真正的领域操作由现有服务完成：

| 操作 | 执行者 | 说明 |
|------|--------|------|
| 弃置支付牌（Hand → Discard） | `CardManager.ConsumeCards(ids)` | 原子校验 + `CardZoneChangedEvent` + `CardDiscardedEvent(Consumed)`（card-manager-architecture.md §4.1） |
| HP 扣除 | Run 层 HP 服务（**待接入**） | 当前代码无 HP 门面（BattleManager 141 行无 HP 接口，2026-08-24 核实）；初始牌组无 HP 牌（GDD §4.6），Commit 的 HP 扣除接口预留，HP 系统落地时接入 |
| 余烬 +1 | `EmberManager`（经 `CardDiscardedEvent` 自动） | CostSystem 不直调 |
| 弃牌触发效果 | 未来效果引擎（经 `CardDiscardedEvent` 钩子） | CostSystem 不实现触发 |

---

## 5. 支付流程（D30）

### 5.1 状态机

```text
                 CanPay=false → 拒绝出牌（卡不可打）
                       │
CanPay=true ──→ Select（发起 CardInHand 选择会话，TargetSelector）
                       │ 确认（点满 RequiredCount）
                       ▼
                 Reserve（PaymentSession 仅记录 id，无领域变更）
                       │ ValidatePayment 不通过 → 整牌取消 + 日志
                       ▼
              整牌确认（全部目标步骤完成）
                       │
                       ▼
                  Commit（ConsumeCards + HP 扣除，原子）
                       │
                       ▼
                 Committed（不可回滚）

取消（任一步骤：代价选牌中 / Reserve 后目标选择中）→ Cancel → Released
```

### 5.2 取消退回规则（权威定义）

> **取消卡牌使用时，已经选择的代价全部退回——代价未发生。**

- **Release 语义**：ReservedIds 仅被丢弃，领域状态零变更——支付牌从未离开手牌、不计余烬、不触发弃牌效果。
- **Commit 语义**：支付牌进入弃牌堆即为终态（余烬已计、弃牌触发已挂），**不回滚**。
- 这一规则由 D30 的 Select → Reserve → Commit 模型保证：只要 Commit 晚于"整牌确认"，就不存在"支付后目标选择取消导致代价悬空"的不确定性。

### 5.3 支付顺序

混合代价（弃牌 + HP）不分两步提交：先完成选牌（Reserve），HP 扣除与弃牌在 **Commit 内一次原子完成**。HP 扣除失败（如血量不足）在 CanPay 前置检查中即已排除；Commit 内 HP 服务拒绝视为异常路径 → 整牌取消 + 日志（此时弃牌尚未发生，保持原子）。

---

## 6. 与 CardPlayer 的编排契约（D35）

CardPlayer 不实现代价逻辑、不判断目标合法性，只按卡牌定义编排顺序。出牌流程骨架：

```text
PlayCardRoutine(card):
  ⓪ 可支付判定：CostSystem.CanPay(spec, CardManager.HandModels, hp) → false → 拒绝出牌（卡不可打）
  ① 代价步骤（若 DiscardCount > 0）：
     session = new PaymentSession(spec)
     SelectCostStep(BuildTargetRequest(spec, excludeEntityId=出牌卡))   // TargetingReason.Cost，HasCost=true（card-play-action-step-design.md）
       → 确认 → session.Reserve(result.TargetIds)
       → CostSystem.ValidatePayment(spec, reserved) 不通过 → 整牌取消 + 日志
  ② 战场目标步骤（按卡牌效果定义，可多步——多步由 CardPlayer 编排，非 TargetSelector 职责）
  ③ 任一步骤取消 → 整牌取消：session.Cancel()（Release）→ CardViewController.NotifyCancelled()，卡回手牌
  ④ 全部步骤完成 → session.Commit()                         // 只消耗支付牌
                   → CardManager.PlayCard(cardId)            // 出牌卡 Hand → Played 区
                   → EffectSystem.Execute(效果结算)           // MVP 为 Debug 级
```

**出牌卡与支付牌的提交边界（D35）**：

| 操作 | 对象 | 执行者 | 结果 |
|------|------|--------|------|
| `Commit` | **支付牌**（ReservedIds） | CostSystem（内部经 CardManager.ConsumeCards） | Hand → Discard（Consumed），计余烬 |
| `PlayCard(cardId)` | **出牌卡** | CardPlayer 直接调用 | Hand → Played，不计余烬 |

- 两个操作**独立、按序**（Commit → PlayCard），不存在合并的"整个出牌提交动作"——避免双重移除与状态时序问题。
- 两者对象集合不重叠：支付选择恒排除出牌卡（§3.3）。
- `ConsumeCards` 原子拒绝（支付牌已不在手牌）→ 整牌取消路径（§9）。

---

## 7. 与现有系统的交互

| 系统 | 方向 | 内容 | 通道 |
|------|------|------|------|
| `TargetSelector` | CostSystem → TargetSelector | `BeginTargetingAsync`（支付选牌会话发起者；await 收 TargetResult.TargetIds） | 方法调用（静态 Instance） |
| `CardManager` | CostSystem → CardManager | `HandModels` 查询（CanPay 参数由 CardPlayer 提供）；`ConsumeCards(ids)`（Commit 内部） | 方法调用（静态 Instance） |
| HP 服务 | CostSystem → HP 服务 | `HpCost` 扣除（Commit 内部） | 待 HP 系统落地接入（§4） |
| `EmberManager` | CardManager → EmberManager | 弃置计余烬（`CardDiscardedEvent` 自动） | EventBus（CostSystem 不直调） |
| 弃牌触发引擎 | CardManager → 引擎 | 弃牌触发钩子（`CardDiscardedEvent`，仅 Consumed/Overflow） | EventBus（未来实现） |

- CostSystem **不持有视图引用**、**不订阅/发布领域事件**——它只读领域查询 + 调用领域命令，领域变更事件一律由 CardManager 等既有服务发布。
- 支付选牌会话的视觉效果（Dim 暗化 + 手牌描边）完全由 TargetSelector 会话机制 + 视图自渲染承担（计划文档 v4.0 §5.7），CostSystem 无渲染代码。

---

## 8. 多色匹配与候选集语义（MVP 折中）

### 8.1 问题

多色支付（急袭 `[Red, Any]`）是组合约束：`ValidIds` 若定义为"单卡即满足全部约束的集合"，则不存在这样的单卡——约束由**所选集合整体**满足，且随已选变化（先选任意槽后，剩余需求收紧为纯红）。

### 8.2 MVP 折中（已确认）

- **`ValidIds` 语义修订**：支付选牌会话中，`ValidIds` = **支付候选牌池**（手牌 − 排除出牌卡），含义为"允许用户参与本次支付选择的候选实体集合"，**不再承诺**"满足全部最终支付约束"。普通目标选择（AnyNode 等）的 ValidIds 语义不变（= 满足约束的合法目标）。
- **组合合法性归 PaymentSession**：确认回调中 `CostSystem.ValidatePayment` 校验（CanPay 已前置保证解存在，校验为兜底）。不通过 → 整牌取消 + 日志（MVP 不做"提示重选"）。
- **TargetSelector 不承担组合规则**：它只保证"点选 ∈ ValidIds + 数量达标"；`RequiredSuits` 对它只是不透明的约束数据。

```text
TargetSelector  = "用户选了哪些牌？"
PaymentSession  = "这些牌能不能组成合法支付？"
CostSystem      = "这次支付规则是什么？"
CardManager     = "真正扣牌。"
```

### 8.3 未来演进（不在本次范围）

按已选动态约束（每次选择后重新 Resolve 收紧 ValidIds）留待后续阶段——需要 TargetSelector 支持"会话中重新解析合法集"，当前"SessionStarted 一次 Resolve"的设计不引入该机制。

---

## 9. 边界情况

| 场景 | 处理 |
|------|------|
| 手牌不足 / 花色不足（急袭手牌无红） | `CanPay` = false → 卡不可打（可打出边框不亮），不发起支付会话 |
| HP 不足 | `CanPay` = false → 同上（HP 牌为未来内容，接口预留） |
| 支付选牌中点满自动确认后组合不满足 | `ValidatePayment` 兜底 → 整牌取消 + 日志（正常操作下 CanPay 已排除） |
| Reserve 后目标选择取消 | `session.Cancel()` → Release：支付牌从未离开手牌、不计余烬、不触发弃牌效果（§5.2） |
| Commit 时支付牌已不在手牌 | `ConsumeCards` 原子拒绝 → 整牌取消路径（会话期间卡牌交互被锁定，理论不可发生，防御兜底） |
| **用带弃牌触发的牌支付代价（如盲击/探风）** | **触发其弃牌效果**——GDD §4.6 弃牌触发响应一切弃置，CardManager 触发钩子响应 Consumed。规则使然，非 bug；设计卡牌代价时须注意 |
| 混合代价（弃牌 + HP） | Commit 内一次原子完成（§5.3）；任一部分失败 → 整牌取消 |
| 零代价牌（盲击/探风/子弹） | 无支付会话；流程跳过 ① 直接进入目标步骤（盲击/探风 = Random 直接结算；子弹 = Effect 目标会话：箭头、无 Mask，见 target-system-architecture.md §2） |

---

## 10. 文件清单

| 操作 | 文件 | 内容 |
|------|------|------|
| 新增 | `Assets/Scripts/Gameplay/Card/CostSystem.cs` | 静态规则服务：CanPay / ValidatePayment / BuildTargetRequest（纯 C#，无 MonoBehaviour） |
| 新增 | `Assets/Scripts/Gameplay/Card/PaymentSession.cs` | 支付会话状态对象：Spec / ReservedIds / State 机（Reserve / Commit / Cancel） |
| 修改 | `Assets/Scripts/Gameplay/Target/TargetConstraint.cs` | `RequiredSuit` → `RequiredSuits`（D34） |
| 修改 | `Assets/Scripts/Gameplay/Card/CardPlayer.cs` | 编排接入：CanPay 前置 → PaymentSession → Commit → PlayCard → Execute（计划文档 v4.0 §5.9） |
| 修改 | `Assets/Scripts/Data/Card/CardDataSo.cs` | 无改动（CardCostSpec 已存在）；确认资产代价数据与 GDD §4.6 一致 |
| 延后 | HP 服务 | Run 层 HP 状态与扣除接口，HP 系统落地时接入（§4） |

无 Editor 接线步骤（纯 C# 类，随 CardPlayer 使用）。

---

## 11. 验收标准

- [ ] 取消出牌（代价选牌中 / Reserve 后任一目标步骤）→ 支付牌未离开手牌、余烬无变化、无弃牌触发效果
- [ ] `CanPay` = false 的卡不可打（无支付会话发起）；手牌不足/花色不足/HP 不足分别拒绝
- [ ] 急袭选 2 张非红 → `ValidatePayment` 兜底 → 整牌取消 + 日志
- [ ] 地雷选 1 张红支付 → Commit 后：支付牌进弃牌堆、余烬 +1（`CardDiscardedEvent`）、出牌卡进 Played 区（`PlayCard`）、效果结算
- [ ] 混合代价：弃牌 + HP 扣除在 Commit 一次完成
- [ ] 支付弃牌触发牌（盲击/探风）→ 触发其效果（规则预期行为，日志可见）
- [ ] CostSystem / PaymentSession 无视图引用、无事件发布（领域事件全部经 CardManager）、无渲染代码
- [ ] TargetSelector 代码零感知"支付"——支付会话与任何 CardInHand 选择会话处理路径一致

---

## 12. 变更日志

| 日期 | 变更 |
|------|------|
| 2026-08-24 | v1.0 初稿：CostSystem 独立系统规格（D29）；CardCostSpec 复用（card-ugui-view-design.md §2.2）；PaymentSession 状态机（Select→Reserve→Commit，D30，取消退回权威规则）；TargetConstraint.RequiredSuits 对齐（D34）；出牌卡与支付牌提交边界（D35）；多色匹配 MVP 折中（候选集语义 + ValidatePayment 兜底）；与 CardManager/EmberManager/弃牌触发/HP 服务（预留）的交互契约 |
| 2026-08-25 | v1.1：子弹行补入代价语义表（零代价，无支付会话）；`TargetConstraint` 移除 `AdjacentToEntityId`（Q4 决议）；零代价边界扩为含子弹（Effect 目标会话：箭头、无 Mask）；BeginTargeting 引用同步 async 化（BeginTargetingAsync + TargetingSessionRequest）；§6 编排契约 TargetingRequest → SelectCostStep、CardView → CardViewController |
