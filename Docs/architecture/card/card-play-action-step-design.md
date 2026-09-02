---
title: ActionStep 卡牌打出异步步骤编排设计
status: draft
last_updated: 2026-08-25
last_published: null
related:
  - ../target/target-system-architecture.md
  - cost-system-architecture.md
  - card-play-targeting-design.md
  - ../turn/turn-system-architecture.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/05-combat-system.md
---

# ActionStep 卡牌打出异步步骤编排设计

**项目：** Cognitive Shot
**版本：** v0.2（构思稿）
**状态：** Draft（独立构思，待讨论确认后实施）
**最后更新：** 2026-08-25

---

## 1. 背景与目标

### 1.1 问题

现状（v4.0 计划 §5.9）下 CardPlayer 以手写协程编排出牌流程（CanPay → 支付选牌 → 目标步骤 → Commit → PlayCard → Execute），每步选择用 `TargetingRequest` 协程封装等待。存在以下问题：

1. **步骤生命周期不对称**：每个交互步骤都有"进入（高亮、提示）→ 等待输入 → 退出（清高亮）"三段式，手写协程中进入与退出散落、容易遗漏（多步卡牌尤甚）；
2. **多步与取消传播靠手工判断**：瞄准两步、取消在任一步骤发生时要整牌中止 + 代价退回，逻辑与正常流程纠缠；
3. **与 UniTask 风格不统一**：项目已引入 UniTask，出牌编排仍为协程/回调混合。

### 1.2 目标

用 `ActionStep` 数据结构封装回合阶段中的操作，CardPlayer 的 PlayCard 只做**组装与顺序执行**：

```csharp
public interface IActionStep<T> {
    void OnEnter(ActionContext ctx);   // 开始高亮、提示文字
    UniTask<T> ExecuteAsync();         // 等待玩家操作（点卡牌或点确认按钮）
    void OnExit();                     // 清除高亮
}
```

本文件为**独立构思稿**——接口骨架沿用用户草图，执行模型、取消语义、与 TargetSelector 的桥接为独立设计，待讨论（§9）。

---

## 2. 核心概念

### 2.1 ActionContext — 出牌流程共享上下文

```csharp
/// <summary>一次出牌流程的共享上下文：步骤间传递数据的最小载体（纯数据）。</summary>
public sealed class ActionContext
{
    public CardModel PlayedCard;         // 出牌卡
    public PaymentSession Payment;       // 代价会话（v4.0 D30；零代价牌为 null 或空 Spec）
    public CardPlayer Player;            // 编排者引用（视图通知等回调用）
    public List<TargetResult> StepResults = new();  // 按步序累积各步结果：多步卡（瞄准探查→攻击）结算时读取
}
```

保持最小：MVP 只需上述字段；未来效果引擎引入后按需扩展。

### 2.2 步骤种类（MVP）

| 步骤 | 返回 | 职责 |
|------|------|------|
| `SelectCostStep` | `TargetResult` | 构造 CostSystem.BuildTargetRequest + 组装 TargetingSessionRequest（Reason=Cost，HasCost=true）→ 发起手牌选择会话 → 等待确认/取消 |
| `SelectTargetStep` | `TargetResult` | 携带 ITargetSource + HasCost（TargetingReason.Effect）→ 发起目标会话 → 等待确认/取消 |

Random 卡牌（盲击/探风）**不经过步骤链**——无玩家输入等待，CardPlayer 直接 `TargetResolver.Resolve + RandomManager` 随机抽取结算（沿用 v4.0 D8/D23）。

---

## 3. 与 TargetSelector 的桥接

TargetSelector 入口已 async 化（target-system-architecture.md §5.3）——步骤直接 await，无需回调桥接：

```csharp
public sealed class SelectTargetStep : IActionStep<TargetResult>
{
    private readonly TargetingSessionRequest _request;

    public SelectTargetStep(ITargetSource source, Transform arrowOrigin, bool hasCost)
    {
        // Q1 决议：HasCost 决定 Mask 判定（子弹 = 无代价 → 箭头、无 Mask）
        _request = new TargetingSessionRequest
        {
            Source = source,
            Reason = TargetingReason.Effect,
            HasCost = hasCost,
            ArrowOrigin = arrowOrigin,
        };
    }

    public void OnEnter(ActionContext ctx)
    {
        // 步骤级前置：提示文字等（高亮/暗化由 TargetSelector 会话机制 + adapter InteractState 承担，步骤不重复）
    }

    public async UniTask<TargetResult> ExecuteAsync()
    {
        // v5.1：入口 async 化——直接 await；取消经 OperationCanceledException 传播
        return await TargetSelector.Instance.BeginTargetingAsync(_request);
    }

    public void OnExit()
    {
        // 步骤级清理（会话本身的清理由 TargetSelector Finish 顺序约定保证）
    }
}
```

**边界约定**：

- 步骤只做"发起会话 + 等待结果"；**高亮/暗化/箭头/Mask 全部由 TargetSelector 会话机制承担**（target-system-architecture.md §3）——步骤的 OnEnter/OnExit 不直接操作视图视觉，避免与适配器职责重叠；
- 取消经 `Cancel()` → 内部 `TrySetCanceled`，await 方收到 `OperationCanceledException`（默认抛出），由链执行器统一捕获（§4）；
- TCS 完成发生在 Finish 顺序约定之后（Ended 广播先于完成），步骤拿到结果时视图已清理完毕——多步连续选择无残留。

`SelectCostStep` 同理（reason = `TargetingReason.Cost`、`HasCost = true`），构造时传入 `CardCostSpec + ExcludeEntityId`，内部经 `CostSystem.BuildTargetRequest` 生成 ITargetSource 并组装 `TargetingSessionRequest`（cost-system-architecture.md §4）。BuildTargetRequest 同时注入 `PaymentSuitFilter`（ITargetFilter）——会话内每次选择变化后动态重判候选（target-system-architecture.md §3.7）。

---

## 4. 链执行模型（独立设计）

### 4.1 执行器：CardPlayer 内联 + try/finally

MVP 不引入独立 StepRunner 类——链执行内联在 `PlayCardAsync` 中，`finally` 保证 OnExit 对称：

```csharp
private async UniTaskVoid PlayCardAsync(CardModel card)
{
    var ctx = new ActionContext { PlayedCard = card, Player = this };

    // ⓪ 可支付判定（D29）：不通过 → 拒绝出牌（卡不可打），不进入步骤链
    if (!CostSystem.CanPay(card.Cost, CardManager.Instance.HandModels, hp))
    {
        cardViewController.NotifyCancelled();
        return;
    }

    ctx.Payment = new PaymentSession(card.Cost);   // 零代价牌（子弹）为 null 或空 Spec
    var steps = BuildSteps(card);          // 按卡牌模板组装步骤序列（§5）

    try
    {
        foreach (var step in steps)
        {
            step.OnEnter(ctx);
            try
            {
                var result = await step.ExecuteAsync();
                HandleStepResult(step, result, ctx);     // 按步骤类型/顺序消费结果（§4.2）
            }
            finally
            {
                step.OnExit();
            }
        }

        // 提交边界（D35）：Commit（支付牌）→ PlayCard（出牌卡）→ 效果结算，独立按序
        ctx.Payment.Commit();
        CardManager.Instance.PlayCard(card.CardId);
        ExecuteCard(card, ctx);                          // Debug 级效果结算
        cardViewController.NotifyUsed();
    }
    catch (OperationCanceledException)
    {
        // 任一步骤取消 → 整牌取消：代价退回（Release，支付牌从未离开手牌）
        ctx.Payment.Cancel();
        cardViewController.NotifyCancelled();
    }
}
```

- OnEnter/OnExit 对称由执行器（finally）保证，步骤实现者不担心异常路径；
- 链上任何一步取消 → 立即中止（UniTask 取消语义自然传播），进入统一的整牌取消补偿路径；
- 步骤链空（理论不发生：Targeted 卡至少有一个目标步骤；Random 卡不经此链）。

### 4.2 结果消费：按构建顺序

MVP 步骤返回值统一为 `TargetResult`，链执行器按**构建顺序**解释结果（构建顺序 = 语义顺序，CardPlayer 自己组装，天然知情）：

```csharp
private void HandleStepResult(IActionStep<TargetResult> step, TargetResult result, ActionContext ctx)
{
    switch (step)
    {
        case SelectCostStep:
            ctx.Payment.Reserve(result.TargetIds);          // D30：仅记录，无领域变更（TargetIds 见 target-system-architecture.md §5.7）
            if (!CostSystem.ValidatePayment(ctx.Payment.Spec, reservedCards))
                throw new OperationCanceledException();      // 兜底 → 整牌取消（正常操作下 CanPay 已排除）
            break;
        case SelectTargetStep:
            ctx.StepResults.Add(result);                    // 多步卡牌：按步序累积（§2.1），结算时读取
            break;
    }
}
```

备选（列为讨论点 §9-A）：步骤自消费结果（构造时绑定 onResult 闭包），CardPlayer 不区分步骤类型——更内聚但编排逻辑离开 PlayCard 主流程。

### 4.3 取消语义总结

| 取消来源 | 转译 | 链行为 |
|---------|------|--------|
| 右键任意处（TargetSelector 轮询） | `Cancel()` → 内部 `TrySetCanceled` | await 方收到取消 → 链中止 |
| Mask 点击（有代价会话） | 同上 | 同上 |
| CardViewController FSM 退出 Choosing / 拖拽取消（卡回手） | CardPlayer 经 `OnPlayCancelled` 调 `TargetSelector.Cancel()` | 同上 |
| ValidatePayment 兜底失败 | 直接抛取消异常 | 同上 |

所有路径收敛到 `PlayCardAsync` 的 catch 块：`Payment.Commit` 之前发生的取消 → Release 退回（代价未发生，D30 权威规则）；`Commit` 之后无取消路径。

---

## 5. CardPlayer 步骤组装

### 5.1 按卡牌模板组装（D22 延续）

```csharp
private IReadOnlyList<IActionStep<TargetResult>> BuildSteps(CardModel card)
{
    var origin = cardViewController.Transform;    // 箭头原点 = 卡牌原位
    switch (card.TemplateId)            // 模板 ID 常量分支（D22：c5=瞄准、c6=烟雾…）
    {
        case TemplateIds.Aim:            // 瞄准：弃2任意 → 探查 → 攻击
            return new List<IActionStep<TargetResult>>
            {
                new SelectCostStep(card.Cost, excludeEntityId: card.CardId),
                new SelectTargetStep(card.AsTargetSource(probeNode),  origin, hasCost: true),
                new SelectTargetStep(card.AsTargetSource(attackNode), origin, hasCost: true),
            };
        case TemplateIds.Smoke:          // 烟雾：弃1任意 → 选己方真实核心（随机位移结算，D39）
            return new List<IActionStep<TargetResult>>
            {
                new SelectCostStep(card.Cost, excludeEntityId: card.CardId),
                new SelectTargetStep(card.AsTargetSource(selfCore), origin, hasCost: true),
            };
        case TemplateIds.Raid:           // 急袭：弃1红+1任意 → 2 节点多选
            return new List<IActionStep<TargetResult>>
            {
                new SelectCostStep(card.Cost, excludeEntityId: card.CardId),
                new SelectTargetStep(card.AsTargetSource(anyNode2), origin, hasCost: true),
            };
        default:                         // 地雷/照明弹/扫视：弃牌 → 单目标（或区域）
            return new List<IActionStep<TargetResult>>
            {
                new SelectCostStep(card.Cost, excludeEntityId: card.CardId),
                new SelectTargetStep(card.AsTargetSource(anyNode1), origin, hasCost: true),
            };
    }
}
```

- 零代价卡牌（子弹，2026-08-25 Q1 决议）：链仅含 `SelectTargetStep`（`hasCost: false` → 箭头、无 Mask）——`Cost` 步骤的有无由 `CardCostSpec.DiscardCount/HpCost` 决定，而非硬编码分支；
- 无需目标选择的卡（2026-08-25 用户修正）：链仅含 SelectCostStep；出牌入口为 DragState 拖出（拖出→选代价→释放），不经 ChoosingState（§6）；
- 扫视的 Grid2x2 区域语义在 `AsTargetSource` 的 `AreaShape` 中表达（TargetResolver.ExpandSelection 展开），步骤层不感知；
- 瞄准两步的"探查节点 ≠ 攻击节点"约束（D1）不体现在步骤上——两步各自独立会话，CardPlayer 结算时读取 `ctx.StepResults`（§2.1）序列。

### 5.2 步骤序列 vs 效果结算

MVP 边界：**只有等待玩家输入的交互环节步骤化**（SelectCost / SelectTarget）；提交与结算（Commit → PlayCard → Execute）保持普通方法调用。理由：

- 提交边界（D35）是顺序调用，无输入等待，步骤化无收益；
- 效果引擎落地后，结算可自然演进为"入队 GameAction"（turn-system-architecture.md §5 的 ActionQueue），ActionStep 与 ActionQueue 的分工届时明确：**ActionStep 等输入，ActionQueue 执行效果**。

---

## 6. 与既有系统的关系

| 系统 | 关系 |
|------|------|
| TargetSelector | 步骤是会话发起者（BeginTargetingAsync(TargetingSessionRequest)，v5.1）；直接 await，取消经 OperationCanceledException 传播（§3） |
| CostSystem / PaymentSession | SelectCostStep 只做"选牌等待"；Reserve/Validate/Commit/Cancel 由 CardPlayer 链执行器消费结果时调用（§4.2）——与 cost-system-architecture.md §6 编排契约一致 |
| CardViewController（持 FSM，CardView 仅渲染） | 出牌意图直调：Choosing/Drag 提交 → Play() → PlayedState.OnEnter → NotifyPlayRequested → `CardPlayer.OnPlayRequested`（CardPlayer 为 SceneSingleton，经静态 Instance 访问）；NotifyCancelled 收尾由 CardPlayer 调 CardViewController |
| ActionQueue（BattleManager） | 不同概念：ActionQueue 执行效果（GameAction 队列），ActionStep 等待输入。MVP 无交互；未来效果结算经 ActionQueue 入队 |
| TargetingRequest（v4.0 协程封装） | **废弃**：被 ActionStep + UniTask 取代（不再实现） |

---

## 7. 文件清单

| 操作 | 文件 | 内容 |
|------|------|------|
| 新增 | `Assets/Scripts/Gameplay/Card/ActionSteps/IActionStep.cs` | 泛型步骤接口（用户草图三方法） |
| 新增 | `Assets/Scripts/Gameplay/Card/ActionSteps/ActionContext.cs` | 出牌流程共享上下文（纯数据） |
| 新增 | `Assets/Scripts/Gameplay/Card/ActionSteps/SelectCostStep.cs` | 代价选牌步骤（TargetingReason.Cost） |
| 新增 | `Assets/Scripts/Gameplay/Card/ActionSteps/SelectTargetStep.cs` | 目标选择步骤（TargetingReason.Effect） |
| 修改 | `Assets/Scripts/Gameplay/Card/CardPlayer.cs` | PlayCard 改为 PlayCardAsync 步骤链（§4/§5）；移除手写协程与 TargetingRequest |
| 不新增 | TargetingRequest.cs | 方案废弃，不落地 |

无 Editor 接线步骤（纯 C# 类）。

---

## 8. 验收标准

- [ ] 打出瞄准：三步链（Cost → 探查 → 攻击）顺序执行；每步进入时视图高亮正确、退出时无残留
- [ ] 任一步骤右键取消：链立即中止，`OnExit` 对称执行，代价退回（支付牌未离开手牌、余烬无变化），卡回手牌
- [ ] 支付选牌后 ValidatePayment 兜底失败 → 整牌取消 + 日志
- [ ] 全部步骤完成：Commit（支付牌 Hand→Discard）→ PlayCard（出牌卡 Hand→Played）独立按序，无双重移除
- [ ] 零代价卡牌（子弹）：步骤链省略 Cost 步骤，仅 SelectTargetStep（hasCost=false → 箭头、无 Mask），流程正常
- [ ] 瞄准两步之间无高亮/轮询残留（依赖 TargetSelector Finish 顺序约定，target-system-architecture.md §5.3）
- [ ] Random 卡牌（盲击/探风）不经步骤链，直接随机结算（日志可见）
- [ ] CardPlayer 不实现代价规则、不判断目标合法性（CostSystem / TargetResolver 职责不变）
- [ ] 无需目标卡牌：DragState 拖出直调 → 仅 Cost 步骤 → 释放后结算（不经 Choosing）；拖拽取消 → 代价退回

---

## 9. 待讨论点

| # | 问题 | 候选方案 | 构思稿倾向 |
|---|------|---------|-----------|
| A | 步骤结果的消费位置 | ① 链执行器按构建顺序 switch（§4.2）；② 步骤构造时绑定 onResult 闭包自消费 | ①：编排逻辑集中在 PlayCardAsync 一处，多步卡牌语义可读 |
| B | 泛型 `<T>` 的必要性 | MVP 步骤均返回 `TargetResult`；未来确认按钮类步骤可能返回 bool/数值 | 保留泛型（用户草图），链上统一用 `IActionStep<TargetResult>` |
| C | 执行器形态 | 内联 try/finally（§4.1）vs 独立 StepRunner 类 | 内联：MVP 仅 CardPlayer 一处使用，StepRunner 属 YAGNI；复用需求出现再提取 |
| D | Commit/PlayCard/Execute 是否也步骤化 | ① 保持方法调用；② 全部步骤化获得统一链模型 | ①：无输入等待的环节不步骤化；效果引擎落地后再评估 ExecuteEffectStep |
| E | ActionContext 传递 OnEnter 还是构造传入 | ① OnEnter(ctx)（用户草图）；② 构造注入 | ①：ctx 生命周期随出牌流程，OnEnter 时机绑定更灵活 |
| F | 多步中间结算的归属 | 瞄准第一步（探查）的 Debug 结算发生在链中还是链后 | 构思稿：链后统一结算（读 `ctx.StepResults`，§2.1）；若需"探查结果影响第二步约束"再改链中 |
| G | UniTask 取消 token 来源 | ① TrySetCanceled 隐式（§3）；② CardPlayer 传 CancellationToken 给步骤 | ①：会话取消即步骤取消，MVP 无外部取消源 |
| H | 多步异类选择（未来 Core 定点移动） | — | **已解答（2026-08-25）**：混合使用 ActionStep 与 GameAction 解决，实现与 TargetSelector 无关；本文件不覆盖、不预留机制 |

---

## 10. 变更日志

| 日期 | 变更 |
|------|------|
| 2026-08-25 | v0.1 构思稿：IActionStep 三方法接口（用户草图）、ActionContext、UniTaskCompletionSource 桥接 TargetSelector、链执行模型（内联 try/finally + 按构建顺序消费结果 + 统一取消补偿）、SelectCostStep/SelectTargetStep 规格、按卡牌模板组装步骤（D22 延续）、与 ActionQueue 的边界区分、TargetingRequest 废弃 |
| 2026-08-25 | v0.2：TargetSelector 入口 async 化同步（§3 移除 TCS 桥接，直接 await BeginTargetingAsync）；出牌意图改直调（CardViewController 直调 CardPlayer，EnterTargetMode/ExitTargetMode 移除；DragState 拖出 = 无需目标卡入口：拖出→选代价→释放）；取消表与既有系统关系表更新；CardView（纯渲染）/CardViewController（持 FSM）职责区分；Q1/Q4 决议同步——ActionContext.StepResults（§2.1）、SelectTargetStep 携带 HasCost 组装 TargetingSessionRequest（§3）、HandleStepResult 写 StepResults / Reserve(TargetIds)（§4.2）、子弹零代价链（§5.1）；§9 待讨论 F 更新 + H（多步异类选择经 AS+GA 混合解决，已解答） |
| 2026-08-25 | v0.3：SelectCostStep 携带 PaymentSuitFilter（动态候选重判，target-system-architecture.md §3.7 联动） |
