---
title: ActionStep 卡牌打出异步步骤编排设计
status: draft
last_updated: 2026-10-26
last_published: null
related:
  - card-cost-buff-design.md
  - ../target/target-system-architecture.md
  - cost-system-architecture.md
  - card-play-targeting-design.md
  - ../turn/turn-system-architecture.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/05-combat-system.md
---

# ActionStep 与卡牌统一提交

2026-10-26 已按 [临时属性设计](card-cost-buff-design.md) 接入实现；本版替代 PaymentSession.Commit → 动画回调 PlayCard 的旧方案。Unity 集成仍待验收。

## 一次出牌

1. `OnPlayRequested` 校验实际卡牌、当前玩家行动权限、归属、Run 存活和并发门控。
2. 创建 ActionContext，调用一次 InitializeCost，建立 ResolvedCost、采用来源及 PaymentSession。
3. CostSystem 检查可支付；`BuildSteps(ctx, origin, costs)` 按上下文 N>0 添加 SelectCostStep，再按效果顺序添加需要手选的 SelectTargetStep。
4. 每步 `OnEnter → await ExecuteAsync → 收集结果`，finally 调 OnExit。代价结果只 Reserve，其他结果写 StepResults。
5. `TryCommitPlay` 完成重校验和同步提交，状态一致后发布通知、装配效果、播放表现。
6. 外层 finally 清 `_active/_submitting` 并通知交互状态变化；不自动重放已提交卡牌。

## ActionContext 与选择

ActionContext 持有 PlayedCard（init）、Player、StepResults、Payment（只读初始化）、ResolvedCost、UsedModifierSourceIds 和内部 IsCommitted。费用与来源只能由 InitializeCost 初始化一次。视图和 Manager 不存放费用快照。

SelectCostStep 从当前上下文产生手牌选择源和 CostFilter，RequiredCount 为最终 N；PaymentSession 只保存 ReservedIds/Cancel，没有 Validate/Commit 资源入口。

SelectTargetStep 保留现有 TargetSelector.BeginTargetingAsync 桥接、箭头和遮罩逻辑。`TargetType.None/SelfPlayer/OpponentPlayer/SelfCarrier` 不产生人工选取步骤；HP-only 不走弃牌选择，仍进行实际 HP 支付。

## 提交边界

提交前全部验证：卡牌仍在本方 Hand、允许行动、队列非结算中、未重复提交；效果配置与目标合法；费用/来源与快照一致；支付数量、重复、归属、区域、花色、HP 全合法。

`CardPlayAssembler.ValidateTargets` 在支付前重查手选目标；随机/全量目标确认候选足够；MoveCore 检查本方真实核心仍在及非摧毁相邻目的地存在。此阶段不 Build 效果、不推进随机数。效果参数继续由 IEffect 持有。

```text
queue.BeginSubmission
  无回调：CostSystem.ApplyPayment → CardManager.ApplyPlayedCard → BuffManager.ConsumeUsedSources
  通知：支付/区域/HP → 已保存的 Buff 效果 → CardPlayed
  装配：本卡效果 Enqueue
  表现：PlayUseAnimation（只负责视觉回收）
finally queue.EndSubmission
```

ActionQueue 收集期间不启动驱动；支付/出牌反应依产生顺序保序，先于本卡效果。不是 Pause 的替代名称。通知监听者异常由 EventBus 隔离记录，不能吞掉已支付卡牌的后续提交逻辑。

ConsumeUsedSources 在提交内对预先存在的 CardPlayed 桶处理双响应器，先保存最后一次合法触发效果和来源，再统一判断耗尽；`CardPlayedEvent.ProcessedBy` 阻止后续通知再次处理。CardPlayed 载荷包含 PlayerId、CardId、CardType、UsedModifierSourceIds。

## 动画、取消与换场

HandView.RetainForUse 保留已出牌视图，区域 diff 从活动手牌移除它但暂不回池；动画回调仅 ReleaseAfterUse。异常和 HandView 销毁也释放保留视图；领域状态不由动画决定。

取消/失败准备不支付、不扣来源；费用/来源变化要求重新选择；CardPlayer 订阅 Modifier/Buff/HP/手牌变更，取消失效的未提交会话。目标会话结束增加重入保护，回池视图仅在仍绑定当前出牌模型时接收取消。结束回合取消未提交选择，结算或同步提交中拒绝结束回合请求。Battle 退出/销毁递增出牌 generation、取消选择并清队列；异步继续前检查 generation 和原 Battle/Run 引用，避免访问新战斗。

## 验证与剩余限制

见 [实施记录](../../plan/2026-10-26-card-modifier-implementation.md)。已执行真实 CardPlayer/CostSystem/CardManager/RunManager 行为检查，包括失败停止、一次提交、通知终态、HP、动画异常、目标不足无 RNG 消耗、CardPlayed 不重复次数响应。

执行器替换 Unity 引擎、选择输入、场景目标和视图边界；没有验证实际点击、动画时序、跨场景卸载或 Play Mode。完整 Run 终止界面和流程仍未实现。
