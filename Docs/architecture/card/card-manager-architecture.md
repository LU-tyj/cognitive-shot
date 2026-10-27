---
title: "CardManager 卡牌生命周期与区域管理架构设计"
status: reviewing
last_updated: 2026-10-27
last_published: null
related:
  - card-view-architecture.md
  - card-ugui-view-design.md
  - card-play-targeting-design.md
  - ../turn/turn-system-architecture.md
  - ../infrastructure/random-manager-system.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/core/02-core-rules.md
---

# CardManager 卡牌生命周期与区域管理架构设计

## 2026-10-26 实现同步

当前卡牌费用事实源为 CardModel 的实例基础值和原始花色只读副本，见 [Modifier 设计](card-cost-buff-design.md)。CardModel 已移除 BaseCost/Cost/CostGemOrder 的运行时快捷入口；CardDataSo 的 `_baseCost` 仅保留序列化兼容。

新增内部 `CanApplyPlayedCard`、`ApplyConsumedCards`、`ApplyPlayedCard` 与事后通知入口。CardPlayer 在任何资源变更之前校验出牌卡和支付集合；低层 Apply 只操作已验证引用，不触发中途回调。公开 PlayCard/ConsumeCards 保留给既有管理器/测试入口，玩家正常出牌必须经过统一提交。

支付/出牌状态完成后才发区域和弃牌事件；HandView.RetainForUse 解决动画期间区域 diff 的提前回池问题。初始牌库在 InitBattle 按实际 LocalPlayerId 绑定归属。

费用/HP 和提交行为已通过引擎替身执行器及 Unity 引用程序集独立编译；真实区域视图/动画/场景仍未验证。详见 [实施记录](../../plan/2026-10-26-card-modifier-implementation.md)。下方旧章节的公开 API 契约继续保留，出牌编排以本节为准。


**项目：** Cognitive Shot
**版本：** v1.0
**状态：** Reviewing（待确认后实施）
**最后更新：** 2026-08-19

---

## 1. 概述

### 1.1 背景与目标

卡牌视图层（CardView / CardViewController / CardViewFSM / CardViewPool）已完成 UGUI 化，但卡牌的**逻辑层生命周期**尚未实现：抽牌、区域管理、消耗、打出、取回、子弹等操作都只有占位（`DrawCardAction` 空实现、`BattleManager` 中的接入点注释）。本文档定义 **CardManager 子系统**的完整架构：以 CardManager 为中心，管理玩家全部 `CardModel` 实例的区域归属与流转，并通过 EventBus 驱动视图层。

### 1.2 范围

**本次实现（MVP）：**

1. CardManager（Run 级场景单例）：区域管理、生命周期、抽牌/消耗/打出/取回/子弹全部底层操作
2. DeckManager（纯 C#）：洗牌、抽牌、Peek，随机源以委托注入（经 RandomManager）
3. EmberManager（纯 C#，BattleManager 持有）：余烬计数 + 取回编排（余烬环 UI 不做）
4. HandView 事件化改造（保留 Spline 布局与 CardViewPool，零改动）
5. DiscardZoneView / PlayedZoneView / DeckView（只读计数展示）
6. CardManagerConfig（ScriptableObject）+ DrawCardAction 补全
7. EventBus 接线：TurnFSM 抽牌钩子、牌库耗尽事件、战斗边界

**不在本次范围（下一轮专项）：**

- CardPlayer 出牌编排（代价检查、选牌支付交互、目标选择）
- 余烬环 UI 与弃牌堆平铺取回 UI
- 弃牌触发效果引擎（仅留事件钩子）
- CardDatabase（卡池目录，见 §11）
- 存档系统

### 1.3 设计决策记录

| # | 决策 | 依据 |
|---|------|------|
| 1 | 方案 A：集中式 CardManager + 枚举区域 + 事件流（弃 Zone 对象化） | 4 个区域语义差异大，多态无复用收益；未来需求增长再整改 |
| 2 | 弃牌堆**永不回洗**进牌库 | "有限牌库 = 自然倒计时"核心设计；取回（余烬/卡牌效果）是唯一回收途径 |
| 3 | **子弹就是一张普通卡牌**：位于手牌区、被弃置进弃牌堆、跨回合积攒、参与手牌上限与溢出。无 Bullet 区域 | 用户判定 GDD §2.4.1 子弹表述有误（"独立于手牌区、不累积、回合结束清零"作废），子弹按普通瞬态卡处理 |
| 4 | 新增 **Played（已打出区）**：任意区域（Deck/Hand/Discard）均可进入 | 打出牌有归宿展示（尤其 Power 牌持续效果可见）；预留"从弃牌堆/牌库直接打出"的未来卡牌效果 |
| 5 | 战斗结束**回洗进牌库**（弃"依赖存档读档恢复"方案） | 内存牌库始终 = 玩家 Run 拥有全部牌；回洗逻辑约 15 行，依赖存档则同会话内多场战斗即错；存档系统落地时序列化目标只是单一牌库 |
| 6 | 回洗时机在 **InitBattle（战斗开始）** 而非 BattleEnded | 自愈：战斗异常中断未走到 BattleEnded 时，下一场开始仍能归位；单一入口 |
| 7 | 进 Hand 还是溢出的判断在 CardManager 内部**单一入口 `AddToHand`** 同步完成，不用事件路由 | EventBus 无响应通道；对外事件必须是终态；避免 Deck→Hand→Discard 双事件中间态 |
| 8 | 余烬 +1 走**事件响应**（EmberManager 订阅 CardDiscardedEvent），弃牌区不直接调用 | Run 级 CardManager 不得反向依赖战斗级 EmberManager；独立系统标准耦合；多消费者免费 |
| 9 | 不设 Bootstrap | 用户决定：CardManager 由场景预放置接线（EmberManager 改纯 C# 后无场景接线） |
| 10 | CardManager 用 `SceneSingleton<CardManager>`（场景级单例），弃 `Singleton` 的 DontDestroyOnLoad | Multi-Scene：CardManager 置于 **Run 持久场景**，Run 期间该场景不卸载——实例随场景存活即覆盖整个 Run 生命周期，无需跨场景根迁移 |
| 11 | EmberManager 为纯 C# 类，由 BattleManager 持有（创建 / 清零 / Dispose） | 与 TurnManager / ActionQueue 先例一致；战斗级生命周期随 BM（战斗场景卸载即销毁）；少一个场景预放置对象与 serialized 引用；TryRetrieve 经 BM 门面暴露 |
| 12 | 随机统一走 RandomManager（种子 + 子系统计数，SL 重放模型），CardManager 不再持有 `System.Random` | 与杀戮尖塔同款"有限随机性"：同种子 + 同操作序列 ⇒ 同结果；DeckManager 以 `nextInt` 委托注入保持纯 C# 零依赖；`RngSystem.CardShuffle` 洗牌、`CardDraw` 预留；详见 random-manager-system.md |

---

## 2. 区域模型

### 2.1 区域枚举

```csharp
// Assets/Scripts/Gameplay/Card/CardZone.cs
public enum CardZone { None, Deck, Hand, Discard, Played }  // None = 实例尚未入任何区域（新建 CardModel 初始值、瞬态卡移除后）

public enum DiscardReason { Consumed, Overflow }  // 打出不再有 reason——打出走 Played 区，结构上区分弃置与打出
```

- `CardModel` 新增 `public CardZone CurrentZone { get; internal set; }`——**CardManager 是唯一写入者**，区域集合是唯一事实源，`CurrentZone` 只是查询便利。
- 四个区域集合为 CardManager 内的 `List<CardModel>` × 4。
- 瞬态卡（子弹）用 CardManager 内 `HashSet<string> _transientCardIds` 标记，不修改 CardModel 数据类。

### 2.2 区域流转表

| 转移 | 触发 | 校验 / 后果 |
|---|---|---|
| Deck → Hand（抽牌） | 初始 5 张；每回合 1 张；未来卡牌效果"抽 X 张" | 牌库空 → `DrawFailedEvent`（不转移）；手牌满 → 溢出进 Discard |
| 生成 → Hand（获得子弹） | 每回合 PlayerTurn 开始 `GainBullet()` | 新建子弹 CardModel（标记瞬态）；手牌满 → 溢出进 Discard |
| Hand → Discard（弃置） | 消耗代价 `ConsumeCards`；手牌溢出 | 卡必须在手牌；计余烬；弃牌触发效果钩子（未来） |
| 任意区 → Played（打出） | `PlayCard(cardId)`：常规从手牌；未来"从弃牌堆打出""从牌库直接打出" | 卡必须在 Deck/Hand/Discard 之一（已在 Played 则拒绝） |
| Discard → Hand（取回） | 余烬取回（EmberManager 编排） | 卡在弃牌堆 + 手牌未满；**手牌满时拒绝**（返回 false，不付余烬——与 GDD §2.4.5 "取回手牌已满溢出"字面条目不同，见 §11） |
| Hand/Discard/Played → Deck（回洗） | `InitBattle()` 清场 | 瞬态卡（子弹）例外：直接移除，永不进牌库 |

- 弃置（Discard）与打出（Played）在结构上分离：余烬只计进入 Discard 的牌；弃牌触发效果只响应 `DiscardReason.Consumed / Overflow`。
- 牌库顺序不跨战斗保留（每场战斗开始重新洗牌）；牌库内容跨战斗持久。

---

## 3. 事件契约

`Assets/Scripts/Utils/EventBus/Events.cs` 新增 4 个事件：

```csharp
public struct CardZoneChangedEvent : IEvent { public string CardId; public CardZone FromZone; public CardZone ToZone; }
public struct CardDiscardedEvent  : IEvent { public string CardId; public DiscardReason Reason; } // 进入 Discard 时附加发布
public struct DrawFailedEvent     : IEvent { public int FailedCount; }  // 加速终结钩子（牌库空）
public struct EmberChangedEvent   : IEvent { public int Ember; }        // EmberManager 发布
```

**通信约定**：事件是**事后通知**（携带终态事实），不做路由裁决；视图层订阅通知后**拉取** CardManager 快照获取当前状态。区域不变量（手牌上限、溢出）由 CardManager 在变更时同步强制执行。

复用现有事件：`CoresDeployedEvent`（战斗开始）、`TurnPhaseEvent(PlayerTurn)`（回合开始）、`BattleEndedEvent`（战斗结束）。`PlayerTurnEndRequestedEvent` 对 CardManager 无作用（子弹跨回合积攒）。

---

## 4. 组件职责

### 4.1 CardManager（Run 级场景单例）

`Assets/Scripts/Managers/CardManager.cs`，继承 `SceneSingleton<CardManager>`（`Singleton.cs` 已有基类：无 DontDestroyOnLoad、实例随所在场景销毁、场景内重复实例自动销毁），预放置于 **Run 持久场景**（无 Bootstrap）。

**Multi-Scene 约定**：一个 Run 中 CardManager 所在持久场景全程不卸载；战斗场景（BattleManager / BattleFieldController / HandView 等）按场 additive 加载/卸载。跨场景通信一律走静态 EventBus 与 `CardManager.Instance`，不依赖跨场景 serialized 引用；持久场景须先于战斗场景加载。

**持有**：`CardManagerConfig`（serialized）、`DeckManager`（纯 C#）、4 区域 `List<CardModel>`、`_transientCardIds`、`_drawFailedCount`。随机经 `RandomManager.Instance`（不持有 RNG；Config `RngSeed` 非 0 时 Awake 注入调试种子）。

**公开操作**：

| 方法 | 行为 | 发布事件 |
|---|---|---|
| `InitBattle()` | 清场回洗（非瞬态卡 → Deck，瞬态卡移除）→ `Shuffle`（RandomManager `CardShuffle`）→ 抽初始 5 张 | 每次移动 ×`CardZoneChangedEvent` |
| `DrawCard()` | 牌库空 → `DrawFailedEvent(FailedCount++)`；否则取顶牌 → `AddToHand` | `CardZoneChangedEvent` / `DrawFailedEvent` |
| `GainBullet()` | 新建子弹 CardModel（Config.BulletCard，标记瞬态）→ `AddToHand` | 同上 |
| `PlayCard(cardId)` | 卡在 Deck/Hand/Discard 任一 → Played；否则拒绝（返回 bool） | `CardZoneChangedEvent` |
| `ConsumeCards(ids)` | 原子校验：全部在手牌 → 逐个 Hand→Discard（Consumed）；任一不合法整体拒绝 | `CardZoneChangedEvent` + `CardDiscardedEvent(Consumed)` |
| `RetrieveCard(cardId)` | 校验在弃牌堆 + 手牌未满 → Discard→Hand；返回 bool | `CardZoneChangedEvent` |
| `AddCardToDeck(CardDataSo)` | 模板 → `ToModel()`（CurrentZone=None）→ 牌库堆底（Run 奖励入口，战后 3 选 1 等） | `CardZoneChangedEvent`（FromZone=None → Deck） |

**查询**：`HandModels` / `DiscardModels` / `PlayedModels`（`IReadOnlyList<CardModel>` 快照）、`DeckCount`、`HandCount` 等。

**私有核心入口 `AddToHand(CardModel)`**（决策 #7）：所有入牌路径共用——手牌未满进 Hand；满则进 Discard 并附加发布 `CardDiscardedEvent(Overflow)`。

**订阅**：`CoresDeployedEvent` → `InitBattle()`；`TurnPhaseEvent(PlayerTurn)` → `DrawCard()` + `GainBullet()`。

**CardManager 不做**：代价可支付判定、选牌支付交互、目标选择、余烬计数、效果执行（分属 CardPlayer / EmberManager / 未来效果引擎）。

### 4.2 DeckManager（纯 C#）

`Assets/Scripts/Gameplay/Card/DeckManager.cs`。有序 `List<CardModel>`：index 0 = 堆底、末尾 = 堆顶。

- `Shuffle(Func<int,int> nextInt)`：Fisher-Yates，[0, i+1) 由注入委托提供
- `DrawTop()`：取末尾（堆顶），空返回 null
- `AddToBottom(model)`：插 index 0（堆底；奖励卡落位，语义无关紧要但保持确定性）
- `PeekTop(n)`：看堆顶 n 张（未来侦察类效果预留）
- `Count`

随机源由 CardManager 以 `nextInt` 委托注入：`max => RandomManager.Instance.GetNextInt(RngSystem.CardShuffle, 0, max)`。种子与计数统一由 RandomManager 管理，支持 SL 重放（详见 random-manager-system.md）。

### 4.3 EmberManager（纯 C#，BattleManager 持有）

`Assets/Scripts/Gameplay/Battle/EmberManager.cs`，非 MonoBehaviour。

- **创建**：`BattleManager.Awake`（与 TurnManager 同刻创建）；`BattleManager.OnDestroy` → `EmberManager.Dispose()`（退订全部事件，防战斗场景卸载后幽灵订阅）
- **清零**：`BattleManager.OnCoresDeployed()` 直接调 `Reset()`（在发布 `CoresDeployedEvent` 之前；BM 重置自己持有的战斗级数据属组合根职责，无需订阅事件）
- 订阅 `CardDiscardedEvent` → 余烬 +1 → `EmberChangedEvent`
- 订阅 `TurnPhaseEvent` 跟踪 `_isPlayerTurn`（取回时机限制：仅己方回合）
- `TryRetrieve(cardId)`：校验余烬 ≥4 + 己方回合 + 手牌未满 → `CardManager.Instance.RetrieveCard` 成功则 −4 → `EmberChangedEvent`；失败无副作用
- 经 `BattleManager` 门面暴露：`TryRetrieveCard(cardId)`、`Ember` 属性（符合 BM = 系统间交互方法提供者的定位；余烬环 UI 未来经此消费）
- 余烬环 UI 后续专项，本次不做

### 4.4 HandView（改造，保留类名）

`Assets/Scripts/Gameplay/Hand/HandView.cs`。

- 持有：`CardViewPool`（Awake 构造；现有纯 C# 类**零改动**）；CardManager 经 `CardManager.Instance` 静态访问（跨场景无 serialized 引用）
- 订阅 `CardZoneChangedEvent`（From/To 含 Hand）→ 拉 `HandModels` 快照 → 按 CardId diff 现有视图列表 → 新增 `pool.Get + Initialize`、移除 `Reset + Release` → `UpdateCardPositions()`（现有 Spline 布局逻辑原样保留）
- 公开 `AddCard` / `RemoveCard` 删除（改私有 diff 内部使用），外部不再直接喂卡
- 模型列表顺序 = 手牌显示顺序

### 4.5 区域只读视图（新建，轻量）

`Assets/Scripts/Gameplay/Hand/` 下：

| 类 | 职责 |
|---|---|
| `DiscardZoneView` | 订阅事件 → 拉取弃牌堆快照 → 更新弃牌计数；保持只读。 |
| `EmberRetrieveController` | 监听取回按钮，使用 ShowCardPanel 的可选选牌回调展示 DiscardModels；通过 BattleManager.TryRetrieveCard 取回，右键取消，成功后关闭。费用在 BattleManager.RetrieveCost 配置（默认 4，Ember ≥ 费用）。 |
| `PlayedZoneView` | 同上，已打出区计数 |
| `DeckView` | 牌库计数 |

### 4.6 CardManagerConfig（ScriptableObject）

`Assets/Scripts/Data/Card/CardManagerConfig.cs`，`CreateAssetMenu` 提供。

| 字段 | 默认 |
|---|---|
| `InitialDeck`：`List<CardCountEntry>`（CardDataSo × count） | 8 种卡 × 15 张（GDD §4.6） |
| `BulletCard`：CardDataSo | 用户创建（银色花色、零代价） |
| `InitialHandSize` | 5 |
| `MaxHandSize` | 10 |
| `RngSeed` | 0 = 不设种子（RandomManager 降级纯随机）；非 0 = 调试种子，Awake 注入 `SetSeed` |

### 4.7 CardViewTester（改造）与 DrawCardAction（补全）

- `CardViewTester`：debug 入口改调 CardManager（抽牌/子弹/消耗/打出/取回按钮），不再直接 Instantiate。
- `DrawCardAction`（现有空占位）：`Execute` → `CardManager.Instance.DrawCard()`；`Validate` → 牌库非空。

---

## 5. 数据流

| 流程 | 事件链 |
|---|---|
| 战斗开始 | `BM.OnCoresDeployed` 先同步 `EmberManager.Reset()` → 发布 `CoresDeployedEvent` → `InitBattle`（清场回洗→洗牌→抽 5）→ 5×`CardZoneChangedEvent` → HandView diff ×5 |
| 每回合开始 | `TurnPhaseEvent(PlayerTurn)` → `DrawCard` + `GainBullet` → 手牌 +2 |
| 消耗 | `ConsumeCards([ids])` → N×（`CardZoneChangedEvent` + `CardDiscardedEvent(Consumed)`）→ Ember +N、视图刷新、HandView Release 回池 |
| 打出 | `PlayCard(id)` → Hand→Played → PlayedZoneView +1、HandView 移除 |
| 取回 | `BattleManager.TryRetrieveCard` → EmberManager 校验 → `CardManager.RetrieveCard` → Discard→Hand、余烬 −4 |
| 回合结束 | `PlayerTurnEndRequestedEvent` → CardManager **无操作**（子弹积攒） |
| 战斗结束 | `BattleEndedEvent` → CardManager 无操作（回洗移到下一场 InitBattle） |
| 牌库耗尽 | 抽牌时牌库空 → `DrawFailedEvent`（计数 1,2,3…递增，加速终结 §5.7 未来接入） |

---

## 6. 边界情况

| 场景 | 处理 |
|---|---|
| 手牌满时抽牌/得子弹 | 溢出进弃牌堆（Overflow），计余烬 |
| 手牌满时取回 | **拒绝**（返回 false，不扣余烬） |
| `ConsumeCards` 含不在手牌的 id | 原子拒绝：全部合法才执行，不部分执行 |
| `PlayCard` 卡已在 Played / 不存在 | 拒绝（返回 false） |
| 牌库 <5 时 InitBattle | 抽到几张算几张，`DrawFailedEvent` 照发 |
| InitBattle 重复触发 | 不加守卫——`CoresDeployedEvent` 事件契约保证每场一次 |
| 同帧多事件 | HandView 多次全量 diff，手牌 ≤10 无性能问题 |
| 瞬态卡（子弹）去向 | 手牌/弃牌堆/已打出区均可能；战斗回洗时一律移除，永不进牌库 |
| Config 缺失 | Awake LogError 明确提示（fail loud），操作直接拒绝 |
| CardManager.Instance 为 null | 仅可能因持久场景未加载/已卸载；约定持久场景先于战斗场景加载、Run 结束前不卸载 |

---

## 7. 文件清单

| 操作 | 文件 |
|---|---|
| 新增 | `Managers/CardManager.cs`、`Gameplay/Battle/EmberManager.cs`（纯 C#）、`Gameplay/Card/DeckManager.cs`、`Gameplay/Card/CardZone.cs`（含 `DiscardReason`）、`Data/Card/CardManagerConfig.cs`、`Gameplay/Hand/DiscardZoneView.cs`、`Gameplay/Hand/PlayedZoneView.cs`、`Gameplay/Hand/DeckView.cs` |
| 修改 | `Gameplay/Card/CardModel.cs`（+`CurrentZone`）、`Gameplay/Hand/HandView.cs`（事件化改造）、`Test/CardViewTester.cs`（改调 CardManager）、`Utils/EventBus/Events.cs`（+4 事件）、`Gameplay/Battle/ActionQueue/GameAction.cs`（DrawCardAction 补全）、`Managers/BattleManager.cs`（Awake 创建 EmberManager、OnDestroy Dispose、OnCoresDeployed 同步清零、TryRetrieveCard/Ember 门面；`EndPlayerTurn` 子弹清零接入点注释作废） |
| 零改动 | `CardView` / `CardViewController` / `CardViewFSM` + 5 States / `CardViewPool` |

---

## 8. Editor 接线清单（用户手动完成，不改 .unity / .prefab）

1. 创建 `CardManagerConfig` 资产（`Assets/Data/Card/`）：8 种卡 ×15 张、`BulletCard` 资产（银色花色、零代价）、参数确认
2. **Run 持久场景**创建 GameObject 挂 `CardManager` + 绑 Config（该场景 Run 期间不卸载，先于战斗场景加载）
3. `HandView`：对象池 prefab / 父节点 / 初始容量（CardManager 经 Instance 访问，无需绑定）
4. UI：`DeckView` / `DiscardZoneView` / `PlayedZoneView` 挂到对应 TMP 计数文本
5. `CardViewTester` 按钮改绑新 debug 入口
6. EmberManager 为纯 C# 随 BattleManager 创建，无场景接线

---

## 9. 验收标准

- [ ] 部署完成自动洗牌 + 初始 5 张扇形排开
- [ ] 每回合抽 1 张 + 1 发子弹进手牌；子弹跨回合积攒、回合结束不清除
- [ ] 手牌满 10 抽牌/得子弹 → 弃牌堆计数 +1、余烬 +1
- [ ] 消耗/打出 → 视图 diff 正确、对象池回收无泄漏、已打出区计数正确
- [ ] 取回（经 `BattleManager.TryRetrieveCard`）：余烬 ≥4 成功且 −4；不足/手牌满失败无副作用
- [ ] 牌库抽空 → DrawFailed 日志、计数递增
- [ ] 下一场 InitBattle 后牌库完整（上场散区回洗）、瞬态子弹移除
- [ ] `CardView`/`CardViewController`/`CardViewFSM`+States/`CardViewPool` 零改动，无编译错误
- [ ] 固定种子洗牌结果可复现（RandomManager 设置 `RngSeed` 后同操作序列牌序一致）
- [ ] 卸载并重新加载战斗场景：CardManager 数据保留（牌库不重建）、余烬归零、EmberManager 随 BM 销毁退订（无事件泄漏）

---

## 10. 与现有文档 / GDD 的差异

| 差异点 | 依据 |
|---|---|
| GDD §2.4.1 / §2.3：子弹"独立于手牌区、不累积、回合结束清零" | **GDD 表述有误（用户判定）**：子弹即普通卡牌——位于手牌区、弃置进弃牌堆、跨回合积攒。**已同步 GDD（2026-08-19，[v2.10 修订]：§2.3 / §2.4.1 / §2.4.2 / §2.4.3 / §5.3 / §5.7）** |
| GDD §2.4.5：取回时手牌满 → 溢出并获余烬 | 本设计为**拒绝**（避免支付 4 余烬打水漂）。**已同步 GDD（2026-08-19，[v2.10 修订]：§2.4.5 余烬取回特例、§2.4.6 取回操作）** |
| GDD 未定义"已打出区" | 新增 Played 区域（决策 #4），打出牌有归宿展示；打出不计余烬由此结构上成立。**已同步 GDD（2026-08-19，[v2.10 新增]：§2.4.5 卡牌区域小节）** |
| GDD §2.4.3 / §5.7：加速终结触发条件"抽牌堆 + 弃牌堆均为空"（隐含弃牌堆可回洗） | 弃牌堆**永不回洗**进牌库，触发条件即"牌库为空"。**已同步 GDD（2026-08-19，[v2.10 修订]：§2.4.3 / §5.7）** |
| `turn-system-architecture.md` §3.1：`BM.EndPlayerTurn()` 子弹清零接入点 | 作废（子弹跨回合积攒）。**已修订（2026-08-19：§3.1 / §8 更新）** |
| `card-play-targeting-design.md`：`HandManager` 拆解方案（HandManager + CardPlayer） | 本设计以 CardManager 承担区域管理，HandView 事件化；CardPlayer 出牌编排下一轮专项 |

---

## 11. 未来扩展（本轮不做，仅记录方向）

- **CardPlayer**：出牌编排（代价检查 `CostSpec` 可支付判定 + 选牌支付交互 + 目标选择确认）→ 调 `CardManager.PlayCard`
- **CardDatabase**（卡池目录）：全部 CardDataSo 模板注册表 + 权重随机（稀有度 75/20/5）+ 去重（"3 张互不相同"比较模板 ID）。与 CardManager 的桥梁就是 `AddCardToDeck`：数据库掷模板 → 玩家选择 → CardManager 实例化。模板 ID（种类）与实例 ID（GUID）是两个 ID 空间
- **弃牌触发效果引擎**：订阅 `CardDiscardedEvent`，仅响应 Consumed/Overflow
- **余烬环 UI / 弃牌堆平铺取回 UI**：挂在 DiscardZoneView 扩展，消费 `EmberChangedEvent`，经 `BattleManager.TryRetrieveCard` 发起取回
- **加速终结**：BattleManager 侧消费 `DrawFailedEvent`，按计数摧毁空节点（GameAction 入队）
- **存档系统**：序列化目标 = CardManager 牌库单一集合 + Run 层状态

---

## 12. 变更日志

| 日期 | 变更 |
|------|------|
| 2026-08-19 | 初稿：方案 A 集中式架构、区域模型（Deck/Hand/Discard/Played）、子弹即卡牌、事件契约、组件职责、战斗边界回洗 |
| 2026-08-19 | GDD 同步 [v2.10 修订]：01/02/05/07 章（子弹即卡牌、卡牌区域、永不回洗、取回拒绝、余烬仅计弃置）；turn-system-architecture.md §3.1/§8 修订；Docs/README.md 索引登记本文档 |
| 2026-08-19 | Multi-Scene 适配：CardManager 改 `SceneSingleton<CardManager>`（Run 持久场景承载，弃 DontDestroyOnLoad）；EmberManager 改纯 C# 由 BattleManager 持有（门面暴露 TryRetrieveCard/Ember，OnCoresDeployed 同步清零，OnDestroy 退订）；跨场景访问统一 `CardManager.Instance`，视图删 serialized 引用 |
| 2026-08-20 | 随机接入 RandomManager（决策 #12）：CardManager 移除内部 `System.Random`，洗牌转调 `RngSystem.CardShuffle`；DeckManager.Shuffle 改注入 `nextInt` 委托；Config `RngSeed` 语义改为调试种子 |
