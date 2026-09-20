---
title: "CostSystem 代价系统架构设计"
status: reviewing
last_updated: 2026-09-20
last_published: null
related:
  - ../target/target-system-architecture.md
  - card-play-action-step-design.md
  - card-manager-architecture.md
  - card-ugui-view-design.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/core/02-core-rules.md
---

# CostSystem 代价系统架构设计

**项目：** Cognitive Shot
**版本：** v2.0
**状态：** Reviewing（待确认后实施）
**最后更新：** 2026-08-26

---

## 1. 概述

### 1.1 定位

CostSystem 是**代价合法性判定服务**，回答两个问题：

1. **整牌可打**：这张牌现在能否打出？（手牌能否凑出代价要求的弃牌组合，HP 是否足够）
2. **支付候选**：代价选牌会话中，这张手牌是否仍是合法候选？（已选集合上再选它，支付是否仍能补全）

形态为**静态无状态纯函数**（纯 C#，硬编码算法）：依赖经参数显式传入，不持有状态、不订阅/发布事件、不触碰视图、不执行领域变更。

### 1.2 职责边界

| 模块 | 决定 |
|------|------|
| `CostSystem` | 这张牌能不能打；这张手牌能不能作为支付候选 |
| `HandView` | 会话外逐牌调 `CanPlay`，写入 CardViewController 的 Playable 状态 |
| `TargetResolver` | Cost 会话候选解析时应用代价 filter（判定委托 CostSystem） |
| `CardPlayer` | 支付流程编排：发起会话、收集已选牌、整牌确认后调 `CardManager.ConsumeCards` |
| `CardManager` | 支付牌消耗（Hand → Discard，原子） |
| `CardView` | Playable 绿色描边渲染 |

CostSystem **不负责**：支付流程状态管理（已选牌记录在 TargetSelector 会话上下文中）、支付执行（消耗归 CardManager）、会话发起（归 CardPlayer / SelectCostStep）。

---

## 2. 数据模型

### 2.1 CostData（代价数据，与 CostSystem 同置）

`Assets/Scripts/Gameplay/Card/CostData.cs`，`[Serializable]` 纯 C#，由 `CardDataSo` 内嵌引用（Data → Gameplay 的跨层引用为既定调整）：

```csharp
字段:
  DiscardCount (int)                  弃牌数量（0 = 无弃牌代价）
  RequiredSuits (List<CardSuit>)      花色要求（地雷 = [Red]；急袭 = [Red] 表示 1 红 + 1 任意）
  HpCost (int)                        可选 HP 代价（0 = 无）

派生:
  AnyCount => DiscardCount - RequiredSuits.Count   任意槽数（无色槽）
```

GDD §4.6 初始牌组代价语义：

| 卡牌 | DiscardCount | RequiredSuits | HpCost | 语义 |
|------|-------------|---------------|--------|------|
| 盲击 / 探风 | 0 | [] | 0 | 零代价 |
| 子弹 | 0 | [] | 0 | 零代价 |
| 扫视 / 烟雾 | 1 | [] | 0 | 弃 1 张任意 |
| 瞄准 | 2 | [] | 0 | 弃 2 张任意 |
| 地雷 | 1 | [Red] | 0 | 弃 1 张红 |
| 照明弹 | 1 | [Blue] | 0 | 弃 1 张蓝 |
| 急袭 | 2 | [Red] | 0 | 弃 1 张红 + 1 张任意 |
| （未来 Run 奖励） | 任意 | 任意 | > 0 | HP 代价 / 混合代价 |

- 宝石槽最多 3 个（GDD 约束）；HP 代价为未来内容，接口已含 `HpCost` 占位。
- `CardSuit` 为 `[Flags]`（Silver / Blue / Red / Green），一张牌可含多色——匹配花色槽时按位判断。

### 2.2 候选过滤：ITargetFilter（代价会话）

代价选牌会话的候选合法性以 `ITargetFilter` 随会话请求注入（接口定义见 target-system-architecture.md §5.1）：

```csharp
public interface ITargetFilter
{
    bool IsValid(int candidateEntityId, IReadOnlyCollection<int> selectedIds);
}
```

- 代价会话的 filter（`CostFilter`）持有本次出牌的代价形状——CostData 快照 + 排除出牌卡 CardId——判定委托 `CostSystem.CanCompletePayment`；
- 排除出牌卡（GDD §2.4.2：消耗"其他牌"，支付牌不能是出牌卡本身）在 filter 谓词内实现：candidate == 出牌卡 CardId → false；
- 会话的 ITargetSource：TargetType = `CardInHand`、RequiredCount = `cost.DiscardCount`，由会话发起方（CardPlayer / SelectCostStep）组装——CostSystem 不构造源、不构造 filter；
- TargetSelector / TargetResolver 只重跑 filter、不解读花色语义——全部代价数学封装在 CostSystem 内。

---

## 3. API 与算法

### 3.1 API

```csharp
public static class CostSystem
{
    // 整牌可打：手牌（排除 excludeCardId）能否凑出 cost 的弃牌组合，且 HpCost ≤ currentHp。
    // 消费方：HandView（会话外 Playable 判定）、CardPlayer（出牌前置）。
    public static bool CanPlay(CostData cost, IReadOnlyList<CardModel> hand,
                               int currentHp, int excludeCardId);

    // 支付候选：在已选 selectedIds 的基础上，candidateId 是否仍属于某个合法支付集合。
    // 消费方：CostFilter（代价会话候选过滤，§2.2）。
    public static bool CanCompletePayment(CostData cost, IReadOnlyCollection<int> selectedIds,
                                          int candidateId, IReadOnlyList<CardModel> hand,
                                          int excludeEntityId);
}
```

### 3.2 核心算法（硬编码）

代价判定统一为**存在性搜索**：给定花色槽（RequiredSuits）与任意槽（AnyCount），手牌中是否存在一个恰好填满全部槽位的支付集合 P。

- 花色槽：P 中须有牌满足每个 required suit（按位判断，多色牌可满足任一单色槽）；
- 任意槽：由剩余牌数补齐；
- 规模：手牌 ≤ 12、代价 ≤ 3，回溯搜索直接可行。

两个 API 是同一核心的两种包装：

- `CanPlay` = 存在支付集 P ⊆ 手牌 − {excludeCardId}，且 HpCost ≤ currentHp；
- `CanCompletePayment` = 存在支付集 P 且 `Selected ∪ {candidate} ⊆ P`——已选牌与候选先占入槽位，再在剩余牌中搜索补全。

**候选不变式**：每次点选都经 `CanCompletePayment` 判定，则任意时刻已选集合都能补全为合法支付；点满（|Selected| = RequiredCount）时补全集合与已选集合恰好相等——**点满即合法，无需额外校验**。

### 3.3 示例

- **地雷（[Red]）**：仅红牌为候选——非红牌无法补全红槽，`CanCompletePayment` = false，不进入 ValidIds。
- **急袭（[Red, 任意]）**：手牌 {红 A, 蓝 B, 蓝 C}。选蓝 B（占任意槽）后，红槽仍需红牌 → 蓝 C 不再合法；取消蓝 B → 蓝 C 恢复合法。手牌无红时 `CanPlay` = false，整牌不可打。
- **零代价（DiscardCount = 0）**：P = ∅ 恒存在 → 恒可打（无 HP 代价时）。

---

## 4. 消费方

### 4.1 视觉显示：HandView（会话外 Playable 轴）

非目标选择阶段（会话外），HandView 逐牌判定可打性（费用判定 + 回合门控）并写入视图状态：

| 环节 | 约定 |
|------|------|
| 时机 | `HandView.RefreshPlayable`（`CardZoneChangedEvent → SyncHand` 末尾、`PlayerTurnStarted/EndedEvent` 后），对手牌每张卡调 `CanPlay(card.Cost, CardManager.HandModels, hp, card.CardId)`。HP 服务未落地，MVP 传 0（初始牌组无 HP 代价牌，落地后经同一入口接入） |
| 回合门控 | 非玩家回合（PlayerTurnEnded 之后）`IsPlayable` 一律 false——卡牌仅可 Hover（FSM Idle→Hover 不看 IsPlayable）；费用判定只在玩家回合内生效，回合开始（PlayerTurnStarted）后 RefreshPlayable 恢复 |
| 写入 | `CardViewController.SetPlayable(bool)`——**HandView 是唯一写入者**；CardPlayer / CostSystem 不直接碰视图 |
| 表现 | 可打 = **绿色描边**；不可打 = **边框不变**（不灰化、不变暗） |
| FSM 门 | `Hover→Drag` / `Hover→Choosing` 过渡条件追加 `IsPlayable`——不可打牌无法进入拖拽/选择 |
| 会话期间 | `HandView.EnterTargetMode`（SessionStarted）→ 全部手牌 `SetPlayable(false)`——绿色描边统一关闭；Playable 语义即"现在能否打出"，会话中确实不能打 |
| 会话结束 | `HandView.ExitTargetMode`（SessionEnded）→ `RefreshPlayable` 恢复各卡状态（SessionEnded 广播先于会话完成，恢复必达） |

会话内视觉完全由 InteractState 轴承担（高亮/暗化），与 Playable 轴不叠加。

### 4.2 算法提供：Cost 会话动态候选（ITargetFilter）

代价选牌会话中，候选合法性经 `CostFilter`（§2.2）注入，TargetResolver 在每次选择变化后的重解析里对 CardInHand 候选逐一调用 `filter.IsValid`（重解析机制见 target-system-architecture.md §3.7）：

- 合法候选 = 已选集合上仍可补全为合法支付的牌；结果写入会话 ValidIds，经 adapter 分发视图高亮/暗化；
- 再点已选牌取消同样触发重判（需求变松，部分牌恢复合法）；
- `CostFilter` 只做委托——全部代价数学（花色匹配、补全判定）封装在 CostSystem 内；TargetResolver 不实现花色匹配逻辑。

### 4.3 支付执行（不在 CostSystem 职责内）

- **消耗时机**：全部选择步骤完成后，CardPlayer 调 `CardManager.ConsumeCards(ids)`（原子：Hand → Discard，`CardZoneChangedEvent` + `CardDiscardedEvent`，余烬经事件自动累计）；
- **取消**：不调 ConsumeCards——支付牌从未离开手牌，无任何回退操作；
- **HP**：`HpCost` 仅在 CanPlay 判定中检查；扣除动作待 HP 系统落地（当前代码无 HP 门面）。

---

## 5. 演进方向：代价规则策略化

当前硬编码算法覆盖 GDD 初始牌组的全部代价形态（弃牌 N 张 / 指定花色 / 多色组合；HP 代价已占位）。当代价类型与规则持续增长（HP 落地、新资源、混合代价、条件代价）时，将判定规则策略化：

```csharp
public interface ICostRule
{
    bool IsSatisfied(CostJudgeContext ctx);   // 单规则判定（弃牌满足 / HP 满足 / …）
}

// 静态注册表：CostSystem 遍历已注册规则求与；新增代价类型 = 新增 ICostRule 实现并注册
```

- 触发条件：出现第三种以上代价类型，或规则间出现组合语义（如"弃 1 红 或 付 2 HP"）时再引入；MVP 不实现。
- 对外 API（CanPlay / CanCompletePayment）形态不变，演进只发生在 CostSystem 内部。

---

## 6. 文件清单

| 操作 | 文件 | 内容 |
|------|------|------|
| 新增 | `Assets/Scripts/Gameplay/Card/CostSystem.cs` | 静态纯函数：CanPlay / CanCompletePayment + 内部存在性搜索核心（无 MonoBehaviour、无状态） |
| 新增 | `Assets/Scripts/Gameplay/Card/CostData.cs` | 代价数据（`[Serializable]`），自 Data/Card 迁入并更名（§2.1） |
| 新增 | `Assets/Scripts/Gameplay/Card/CostFilter.cs` | ITargetFilter 实现：持有 CostData 快照 + 排除出牌卡，判定委托 CostSystem（§2.2） |
| 修改 | `Assets/Scripts/Data/Card/CardDataSo.cs` | 内嵌代价字段类型 CardCostSpec → CostData（§2.1） |
| 修改 | `Assets/Scripts/Gameplay/Card/CardModel.cs` | Cost 属性类型 CardCostSpec → CostData |
| 删除 | `Assets/Scripts/Data/Card/CardCostSpec.cs` | 迁入 Gameplay/Card 并更名 CostData |
| 修改 | `Assets/Scripts/Gameplay/Hand/HandView.cs` | SyncHand 末尾逐牌 CanPlay → CardViewController.SetPlayable（§4.1） |
| 修改 | `Assets/Scripts/Gameplay/Card/CardViewController.cs` | 新增 `IsPlayable` 标志 + `SetPlayable(bool)`（仅 HandView 写） |
| 修改 | `Assets/Scripts/Gameplay/Card/CardViewFSM.cs` | Hover→Drag / Hover→Choosing 追加 `IsPlayable && 会话外` 门（§4.1） |
| 修改 | `Assets/Scripts/Gameplay/Card/CardView.cs` | Playable 描边改绿色（现有 SetPlayableHighlight 换色） |
| 修改 | `Assets/Scripts/Gameplay/Target/TargetResolver.cs` | Cost 会话重解析对候选跑 CostFilter（§4.2） |

无 Editor 接线步骤（纯 C# 类）。

---

## 7. 验收标准

- [ ] 会话外：手牌中可打出的卡绿色描边；不可打出的卡边框不变（不灰化）
- [ ] 非玩家回合：全手牌不可打（无绿色描边），仅可 Hover；回合开始后 RefreshPlayable 恢复
- [ ] 不可打出的卡无法进入 Drag / Choosing（FSM 门拦截）；可打出的卡正常拖拽/点选
- [ ] 手牌变化（抽牌/弃牌）后 Playable 状态即时刷新（CardZoneChangedEvent → SyncHand）
- [ ] 急袭（1 红 + 1 任意）：手牌无红 → 不可打；Cost 会话中选 1 张非红后，其余非红候选变非法；取消该选择后恢复
- [ ] 地雷（1 红）：Cost 会话仅红牌为候选
- [ ] 零代价牌（盲击/探风/子弹）：恒可打（HP 为 0 时），无 Cost 会话
- [ ] 瞄准（弃 2 任意）：手牌仅剩自身 + 1 张时不可打
- [ ] CostSystem 为纯静态类：无状态、无视图引用、无事件、无领域写入
- [ ] 取消出牌：支付牌未离开手牌、余烬无变化（未调 ConsumeCards）
