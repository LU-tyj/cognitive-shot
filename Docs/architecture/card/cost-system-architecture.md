---
title: "CostSystem 代价系统架构设计"
status: reviewing
last_updated: 2026-10-26
last_published: null
related:
  - card-cost-buff-design.md
  - ../target/target-system-architecture.md
  - card-play-action-step-design.md
  - card-manager-architecture.md
  - card-ugui-view-design.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/core/02-core-rules.md
---

# CostSystem 费用解析与支付

2026-10-26 代码已落地；Unity 场景集成待验收。最终命名与边界见 [临时属性设计](card-cost-buff-design.md)。本版替代原静态 CostData 判定器及 PaymentSession.Commit 方案。

## 职责与事实源

- `CardDataSo.Cost` 是序列化配置；旧 `_baseCost` 仅保留资产兼容，不参与运行时。旧 `BaseCost/CostGemOrder` 运行时入口和 `CostData.GetGemOrder/AnyCount` 已删除。
- `CardModel` 构造时复制 DiscardCount、HpCost、原始重复花色槽；`GetBaseStat` 和 `RequiredSuits` 只读。效果参数仍在 IEffect 副本。
- `CardModifierManager` 登记规则并选择来源；`CardResolver` 以 double 中间值计算 `(base + sum(Add)) * product(Mul)`，最后 clamp 0、ceil 一次。非法配置、正乘积/最终值下溢、溢出均拒绝，不变为免费；显式 Mul 0 有效。
- `CostSystem(CardManager, RunManager, CardResolver)` 是纯 C# 服务，不持有另一套资源。静态匹配核心无副作用。
- `RunManager` 持有真实 HP，`CardManager` 持有区域；`PaymentSession` 仅保存选择。

## 快照与预览

`ActionContext.InitializeCost` 在开始出牌时唯一构造 `ResolvedCost`（internal 构造器，源码调用点需持续审计），同次初始化记录 `UsedModifierSourceIds`。快照只含最终弃牌数、HP 和独立只读原始花色槽；初始化重复调用抛异常。

PaymentSession、SelectCostStep、CostFilter 读取同一个上下文。预览调用 `GetFinalStat`，以数值和花色调用 `CanPlay`，不创建快照或临时 ActionContext。HandView 的动态卡面和高亮使用相同数值。

## 一套花色匹配算法

N 为最终弃牌数，M 为完整原始槽数（重复槽分别计数）：

| 条件 | 必须满足 |
|---|---|
| N=0 | 不约束花色，仍检查和支付 HP |
| 0<N<M | 所有 N 张一一匹配任选 N 个不同原始槽 |
| N=M | M 个槽全部一一匹配 |
| N>M | M 个槽全匹配，另外 N-M 张任意 |

每张双色/银色牌最多填一个槽；Silver 沿用万能谓词。候选手牌仅取正确玩家、Hand 区、排除出牌自身。枚举恰好 N 张集合，再用二分图增广匹配判断匹配数是否达到 min(N,M)，不截取前 N 槽。

`CanPlay`、`CanCompletePayment`、`ValidatePayment` 共用此核心。候选必须能补全；最终支付恰好 N 张且无重复，不接受缺失、自付、错误归属/区域。

## 同步支付协议

`TryPreparePayment(ActionContext, out PreparedPayment)` 为内部准备入口：重新查询当前数值和来源集合，与上下文比较；完全校验所选牌和当前 HP。费用变化或来源替换，即使新来源同价也拒绝，不重建快照。

PreparedPayment 只在本次提交栈内存在，不跨 await。CardPlayer 先验证出牌区域/行动权限、效果配置和目标，再准备支付；失败没有资源或次数副作用。

同步无回调段：`ApplyPayment`（内部 ApplyConsumedCards + ApplyHpCost）→ `ApplyPlayedCard` → `ConsumeUsedSources`。状态完成后 `PublishPayment` 和其他通知才发生；PaymentSession 没有公开 Commit。零弃牌不会走 ConsumeCards 空列表失败分支。

HP 在 RunManager.Awake 以 `_initialHp` 初始化（默认 25，可配置），InitializePlayer 只绑定玩家，不重置 HP；TryGetCurrentHp 验证玩家。允许恰好花至 0，IsRunOver 会阻止后续玩家行动；完整 Run 结束/结算/存档流程尚未实现。

## 验证与限制

[实施验证记录](../../plan/2026-10-26-card-modifier-implementation.md) 列出命令和证据。无外部测试包的执行器链接真实费用、上下文、CardPlayer、区域和 HP 代码，覆盖精确集合、重复/双色/银色、候选补全、失败不消费、HP-only/混合、来源变化和重复提交。

使用 Unity 引用程序集的独立编译通过，不能代替 Editor 导入、场景或 Play Mode 验收。HP HUD/完整 Run 结束、卡牌内容资产配置不在本次实现内。
