---
title: "代码架构重设计讨论"
status: draft
last_updated: 2026-07-13
last_published: null
related: ["Docs/architecture/code-module-architecture.html"]
---

## 背景

当前 v4.0 架构存在以下问题：
1. 模块过于详细（如 AI 层拆分为 AIBrain / ScanResolver / ProbabilityMatrix / IntentResolver 等）
2. 五层架构看似分离实则混杂，模块太细导致架构图基本没用
3. 应以功能为着眼点，先列举需要实现的系统，再划分层级和模块
4. 很多模块（ActionQueue、AI、FSM）不需要单独介绍
5. 需要避免高耦合、难扩展的设计

## GDD v2.8 系统需求总结

### 核心玩法
- 5×5 棋盘，25 节点，每方 3 个核心（一击即毁）
- 代价献祭制（消耗手牌 / HP / 子弹 / 敌方增益）
- 三学派：Scout（侦察/蓝）、Bombard（攻击/红）、Obscure（遮蔽/绿）
- 子弹系统：每回合 1 发免费攻击，银色万能花色
- 余烬系统：弃牌积累进度，4 段环满可取回 1 张

### 回合流程 (5+1 阶段 FSM)
BattleInit → Intent → Draw → Play → Enemy Turn → End

### 需要实现的系统（按功能划分）

**战斗内系统：**
1. 卡牌系统 — 牌库/手牌/弃牌堆管理、出牌校验、代价支付、余烬取回
2. 战场系统 — 5×5 网格、节点状态、核心部署/移动、攻击判定、扫描解析
3. 回合系统 — 5+1 阶段 FSM 编排 + ActionQueue 结算调度 + GameAction 原子操作
4. AI 系统 — 概率矩阵维护、Utility AI 打分决策、意图输出

**Run 层系统：**
5. 肉鸽地图系统 — DAG 生成、节点类型配比、路径选择
6. 经济系统 — HP/金币管理、商店交易、战斗奖励结算
7. 遗物系统 — Run 级被动加成、事件触发+反应插队
8. Run 状态管理 — 跨战斗持久化数据聚合

**横切系统：**
9. 事件总线 — 跨系统通信
10. 存档系统 — Run 状态序列化/反序列化

**表现层：**
11. 卡牌表现 — CardView MVC、手牌布局、贝塞尔箭头
12. 战场表现 — 棋盘渲染、节点叠层（黄/绿/红）、核心动画
13. 地图表现 — 肉鸽地图 UI、节点交互
14. 战斗 UI — 回合阶段指示、余烬环、意图面板、标记板

---

## Agent 讨论记录

> 以下由各程序 agent 填入讨论内容。注意：各 agent 独立分析，术语可能不完全一致（如 System vs Manager 后缀），最终统一方案见文档末尾「最终架构方案」。

### 技术总监评审

> 评审人：Technical Director
> 评审对象：v4.0 代码架构（`code-module-architecture.html`，5层42模块）
> 评审日期：2026-07-13
> 评审基准：GDD v2.8 + 当前代码现状（仅 CardView MVC / EventBus / ObjectPool / StateMachine 已实现）

---

#### 1. 架构哲学定调

**核心原则：以"系统垂直拥有"替代"层级水平切分"**

v4.0 的正确判断：
- "一切效果皆 Action，Action 进队列"——这是战斗结算的正确范式。ActionQueue 提供了插队能力（遗物反应）、可追溯性（调试/回放）、以及"数值只有 Action 能改"的单一写入口。这个方向应该坚持。
- "一切规则皆数据"——ScriptableObject 驱动所有策划参数，改数值不碰代码。这是 Unity 项目的工程常识，v4.0 做得很彻底。

v4.0 的根本问题不是机制选错了，而是**组织哲学错了**：它用"层"作为第一级组织维度，强迫每个系统把自己的 Manager / Engine / Resolver 拆分到 L3/L4 两个不同的层里。这导致：
- AI 被撕成 AIBrain(L4) + ProbabilityMatrix(L4) + ScanResolver(L4) + IntentResolver(L4) 四个模块，但它们实际上是一个紧密协作的整体——AI 决策时同时读概率矩阵、调扫描解析、生成意图，拆开只是制造了"看起来解耦"的假象。
- 同理，结算也被拆成 RewardResolver + IntentResolver + ScanResolver 三个独立模块，但实际上它们分别属于经济系统、AI 系统、战场系统——放在同一个"层"里毫无意义。

**推荐的架构哲学："系统即边界"（System-as-Boundary）**

```
每个系统 = 一个命名空间 / 程序集
├── 数据（SO / Model）     ← 该系统拥有的数据
├── 逻辑（Manager / Engine / Resolver）  ← 该系统的行为
└── 接口（Event 定义 + 公共查询 API）   ← 对外暴露的契约
```

系统之间通过 EventBus 通信，不允许直接调用对方的内部类。同一个系统内部，Manager 直接调用 Engine 完全可以——它们是同一个模块的内聚体，拆散它们反而破坏可读性。

**Manager of Managers 模式**：GameManager 是唯一的顶级入口，按 Run/Battle 作用域创建和销毁子 Manager。子系统之间不互相持有引用，协作一律走 EventBus（推 Action 入 TurnManager 的队列除外）。

**为什么不选 ECS：** ECS（Entity-Component-System）适合数千个同质实体的场景（子弹、粒子、RTS 单位），这个游戏的实体种类少（卡牌 < 20 种、敌人 1 个/关、核心 6 个、节点 25 个），ECS 的"以数据重组替代类继承"优势在这里不存在。用 GameObject + MonoBehaviour + 纯 C# Manager 足以应对。

**为什么不选"一切皆 Event"：** 有些操作天然是同步的。TurnFSM 进入 Draw 阶段 → 抽牌，这是一个确定性的同步调用，不应该经过"发布事件 → 等待订阅者处理"的异步路径——除非你需要多个系统同时响应"抽了一张牌"这个事实（遗物、余烬、成就等）。区分"命令"（command，走直接调用）和"事件"（event，走 EventBus）是关键。

---

#### 2. 分层建议

**推荐：3 层 + 横切，共 4 个层级**

| 层 | 名称 | 一句话职责 | 依赖方向 |
|----|------|-----------|---------|
| L0 | 基础设施 (Infra) | 无游戏知识的通用工具：EventBus / ObjectPool / SaveService / BaseStateMachine | 被任意层依赖 |
| L1 | 数据与配置 (Data) | ScriptableObject 模板 + 运行时 Model：纯数据，无跨帧行为 | 被 L2 读取，不依赖任何层 |
| L2 | 领域 (Domain) | 按功能域划分的 Manager 模块，每个 Manager 拥有自己的数据+逻辑+事件 | Manager 间仅通过 EventBus 通信；内部自由组织 |
| L3 | 表现 (View) | MonoBehaviour 驱动的视觉层：订阅 EventBus 播放动画/更新 UI，不做规则判断 | 依赖 L1 + L2 的事件/数据 |

**关键归属问题的裁决：**

| 模块 | v4.0 归属 | 建议归属 | 理由 |
|------|----------|---------|------|
| AIBrain + ProbabilityMatrix + IntentResolver | L4 行动层（3个独立模块） | L2 **AIManager**（1个模块，内部可含多个类） | AI 是战斗子系统，不是独立层。概率矩阵只有 AI 读、意图只是 AI 决策的格式化输出——三者必然紧耦合，聚合为 AIManager 更诚实 |
| ScanResolver | L4 行动层 | L2 **BattlefieldManager** | 扫描解析计算的是"给定模式覆盖哪些节点"——这是战场几何运算，不是 AI 专属。玩家也可以用扫描牌（探风/扫视），应该共享同一份扫描逻辑 |
| CardEffectEngine + ModifierCalculator | L4 行动层（2个模块） | L2 **CardManager**（内部 Engine） | ModifierCalculator 只服务于卡牌效果修正值计算，从未被其他系统查询——拆分不具备独立价值 |
| RewardResolver | L4 行动层 | L2 **EconomyManager**（内部方法） | 奖励计算只有一个调用方（战斗结算），拆成独立模块增加文件数但不增加复用 |
| TurnFSM | L3 管理层 | L2 **TurnManager** | TurnFSM 是战斗编排的核心，不是"管理层"——它直接驱动 Draw/Play/EnemyTurn 阶段的转换，是逻辑而非管理 |
| ActionQueue + GameAction 体系 | L4 行动层 | L2 **TurnManager** 内部机制 | ActionQueue 不应该是独立层——它是战斗系统内部的结算机制。但因为多个 Manager（CardManager / AIManager / RelicManager）都要往里面推 Action，TurnManager 暴露 `Enqueue()` / `InsertFront()` 作为唯一跨模块直接调用的例外 |

**修正后的 L2 领域 Manager 清单（9 个）：**

```
L2 领域层：
  Battle 作用域（进入战斗创建，结算后销毁）：
    1. CardManager        — 牌库/手牌/弃牌/出牌校验/代价支付/效果→Action翻译/余烬
    2. BattlefieldManager — 5×5 网格的节点状态/核心位置/扫描解析/部署/移动 的唯一权威
    3. TurnManager        — TurnFSM 回合编排 + ActionQueue 结算调度 + GameAction 原子操作定义
    4. AIManager           — 概率矩阵维护 + Utility AI 打分 + 意图格式化

  Run 作用域（跨战斗持久化）：
    5. MapManager         — DAG 生成/节点状态/路径选择
    6. EconomyManager     — HP/金币管理 + 战斗奖励计算 + 商店交易
    7. RelicManager       — 遗物容器 + EventBus 监听 + 插队 Action 构造
    8. RunStateManager    — 跨战斗持久化数据聚合（卡组/遗物/金币/层数）

  横切：
    9. SaveService        — 序列化/反序列化文件 I/O（L0 工具，由 GameManager 按需调用）
```

注意：这个清单从 v4.0 的 42 个模块缩减到 9 个 L2 Manager + 若干 L1 数据 SO + 若干 L3 View 模块。缩减不是目的，但"少"意味着每个 Manager 有足够的内聚度，不会被"层"强行拆散。

---

#### 3. 模块颗粒度标准

**拆出独立模块的三条标准（AND，非 OR）：**

1. **独立数据所有权**：该模块拥有自己独享的数据结构，不是从别的模块"借用"数据。反例：IntentResolver 只是把 AIBrain 的决策结果格式化为字符串——它不拥有任何数据，不应该独立存在。

2. **多消费者**：至少 2 个不相关的系统会调用它。反例：ProbabilityMatrix 只有 AIBrain 读取——即使它有复杂的贝叶斯更新逻辑，也是 AI 内部的私有数据结构，不构成独立模块。

3. **独立可测试**：该模块可以用 Mock 依赖独立进行单元测试，且测试有意义（不是"测了等于没测"的 trivial 测试）。反例：将 RewardResolver 拆出来单独测试 `goldRewardPerBattleType[Normal]` 的查表逻辑——这本质上是在测试数据配置，不是测试行为逻辑。

**不应该拆出独立模块的情况（保持为父系统内部类/方法）：**

- 只有一个调用方（即使逻辑很复杂）
- 少于 150 行代码（文件数膨胀的成本 > 收益）
- 高度依赖父系统的内部数据表示（拆开后接口设计会泄露内部实现）
- "拆出来是为了以后可能复用"——YAGNI。等真正有第二个调用方时再拆，成本极低

**具体裁决（对 v4.0 中争议模块）：**

| 模块 | 裁决 | 原因 |
|------|------|------|
| ScanResolver | **拆出**（归属 BattlefieldManager 内部） | 玩家卡牌（探风/扫视）和 AI 扫描都需要计算"覆盖哪些节点"——有 2 个消费者 |
| ProbabilityMatrix | **不拆** | 只有 AI 读。作为 AIManager 的私有数据结构 |
| IntentResolver | **不拆** | 只有 AI 用。作为 AIBrain 的 `FormatIntent()` 方法 |
| RewardResolver | **不拆** | 只有战斗结算调用。作为 EconomyManager 的 `CalculateReward()` 方法 |
| ModifierCalculator | **不拆** | 只有 CardEffectEngine 查询修正值。合并进 CardManager |
| AIBrain | **不拆** | 它就是 AIManager 的核心，不需要再被包一层 |
| CardPlayer + TargetSelector | **可拆** | CardPlayer 是"出牌流程协调者"、TargetSelector 是"目标选择会话"——两者职责不同且都较复杂（150+ 行），拆开合理。但都属于 CardManager |
| RelicManager | **独立 Manager** | 遗物系统监听 EventBus、构造 Action、调用 InsertFront——这是一个具备独立生命周期和复杂逻辑的系统，不是某个系统的附属 |

---

#### 4. 耦合风险评估

**风险 1（高）：TurnFSM 直接持有 HandManager/DeckManager/CoreManager 等 6+ 个 Manager 的引用**

v4.0 文档明确说 TurnFSM 对 HandManager/DeckManager 是"直接同步调用（战斗内部紧耦合关系，不经 EventBus）"。问题不是"该不该直接调"（Draw 阶段抽牌是同步命令，直接调是对的），而是 TurnFSM 因此需要持有半打 Manager 的引用——它成了战斗系统的"上帝对象"。

**缓解方案**：TurnFSM 不直接持有任何子 Manager 引用。TurnFSM 只广播 `TurnPhaseEnteredEvent`（如 `TurnPhaseEnteredEvent(Draw)`），由 CardManager 自己订阅并执行抽牌逻辑。TurnFSM 的职责回归为"阶段转换 + 等待条件满足"。

```
// TurnFSM 的职责：编排阶段转换
TurnFSM.OnPhaseEnter(Draw):
    EventBus.Raise(new TurnPhaseEnteredEvent(Draw))  // CardManager 订阅 → 抽牌
    // TurnFSM 等待 "DrawComplete" 事件 → 自动进入 Play

// 而不是：
TurnFSM.OnPhaseEnter(Draw):
    deckManager.DrawCard()  // ← TurnFSM 需要知道 DeckManager 存在
    handManager.AddCard()
```

**风险 2（中）：GameAction.Execute() 直接调用 Model 修改数值，但没有统一的"目标合法性校验"**

当前设计：Action 的 Execute() 直接修改 Model（DamageAction 直接扣 HP、MoveCoreAction 直接改坐标）。如果某个 Action 执行时目标已非法（核心已死、节点已被占），谁来负责拒绝？

**缓解方案**：每个 Action.Execute() 的第一步是 `Validate()` ——检查目标是否仍然合法。如果非法，返回 false 并由 ActionQueue 跳过（广播 `ActionSkipped` 事件）。

**风险 3（中）：AIBrain + ProbabilityMatrix + BattlefieldModel 的三向依赖**

AIBrain 需要读 ProbabilityMatrix（概率数据）和 BattlefieldModel（节点状态）来做决策，ProbabilityMatrix 的更新又来自 BattlefieldModel 的扫描事件。三者之间没有明确的"谁拥有什么数据"的边界。

**缓解方案**：明确定义数据所有权。
- BattlefieldModel 是**唯一权威**：节点上有无核心、扫描标记、已攻击标记。
- ProbabilityMatrix 是**派生数据**：基于 BattlefieldModel 的事件（扫描结果）+ 贝叶斯公式计算出的"AI 对玩家核心位置的信念"。它不是权威数据，丢了可以重新计算。
- 当两者冲突时（比如玩家用 Obscure 牌污染信息），ProbabilityMatrix 可能"错误"，但 BattlefieldModel 永远正确。
- AIManager 内部：AIBrain 是决策入口，ProbabilityMatrix 是 AIManager 私有的衍生数据缓存。外部只能通过 AIManager 的查询接口获取 AI 相关信息。

**风险 4（低，但需注意）：EventBus 事件类型膨胀**

如果每个 Action 执行完都广播一个专属事件（DamageApplied / CardDrawn / CoreMoved / CoreDestroyed / ScanPerformed / ModifierAttached / ModifierExpired / ...），EventBus 很快会有 30+ 种事件类型。订阅方（RelicManager、View 层）需要了解大量具体事件。

**缓解方案**：事件类型设计采用"粗粒度核心事件 + 细粒度可选事件"。核心事件：`ActionExecuted(actionType, target, result)` ——所有系统都能收到。细粒度事件作为语法糖，仅 View 层使用。RelicManager 只订阅核心事件，通过 actionType 判断是否需要反应。

---

#### 5. 扩展性检查清单

用三个典型场景检验系统边界是否合理。

**场景 A：新加一张攻击牌（如"狙击"——攻击 1 个指定节点，如果节点处于 Detected 状态则伤害翻倍）**

| 需要的改动 | 涉及的模块 | 是否合理 |
|-----------|-----------|---------|
| 在 CardDataSO 新增一条配置 | L1 数据层 | 正常——策划配置 |
| 如果"Detected 翻倍"是已有 GameAction 不支持的逻辑：新增一个 `ConditionalDamageAction` 实现 | TurnManager | 正常——新增 Action 类型 |
| 在 CardEffectEngine 注册表增加映射 | CardManager | 正常——效果→Action 翻译 |
| **不改** TurnFSM | — | 正确——回合流程与具体卡牌无关 |
| **不改** AIManager | — | 正确——AI 不需要知道玩家有什么牌 |
| **不改** BattlefieldManager | — | 正确——战场不关心攻击来源 |

**评价**：通过。新增卡牌只涉及 CardManager 内部 + 数据配置。

**场景 B：新加一个敌人类型（如"渗透者"——优先攻击玩家手牌最多的花色对应的节点）**

| 需要的改动 | 涉及的模块 | 是否合理 |
|-----------|-----------|---------|
| 新增 EnemyConfigSO + AIProfileSO | L1 数据层 | 正常——策划配置 |
| AIProfileSO 中需要新增"手牌花色分布"作为打分因子 | AIManager | 合理——AI 决策的数据源扩展 |
| AIBrain 需要读取手牌花色信息来打分 | AIManager（通过 EventBus 查询 CardManager） | 需要注意——AIManager 需要订阅 CardManager 的手牌变化事件以获取花色分布 |

**潜在问题**：AIProfileSO 的权重体系需要足够通用，否则每加一种敌人的"新想法"就要改 AIBrain 的代码。

**缓解方案**：AIBrain 内部维护一份"可用情报源"注册表（当前位置概率、节点扫描状态、手牌花色分布、HP 差……），新情报源通过注册接口添加。AIProfileSO 中的权重指定"这个敌人关心哪些情报源以及权重"。这样新敌人类型只需要配表，不需改 AIBrain。

**评价**：基本通过，但 AIProfileSO 的抽象层级需要比当前文档描述的更高一级——不是"调整权重参数"，而是"选择情报源 + 调权重"。

**场景 C：新加一种遗物（如"战术护盾"——受到核心伤害时，有 30% 概率将伤害转移至相邻空节点，摧毁该节点）**

| 需要的改动 | 涉及的模块 | 是否合理 |
|-----------|-----------|---------|
| 新增 RelicConfigSO 配置 | L1 数据层 | 正常 |
| 需要新增一个 GameAction 类型：`TransferDamageAction` | TurnManager | 正常——新逻辑需要新 Action |
| RelicConfigSO 中指定触发条件 + 效果 | RelicManager | 合理——遗物系统按配置构造 Action |

**细节问题**：概率触发（30%）应该在 RelicManager 里判定还是在 Action.Execute() 里判定？

**裁决**：概率判定应在 Action.Execute() 的开头做（与 Validate() 并列）。这样可以保证"执行时条件"是最新的。RelicManager 只负责"满足触发条件 → 构造 Action 并插队"，不负责预判 Action 是否一定会执行成功。

**评价**：通过。新遗物只涉及 RelicConfigSO + 可能的 Action 类型扩展。RelicManager 代码不需要改。

**综合结论**：三个场景都通过，但都暴露了同一个问题——**扩展性依赖于"Action 类型的表达力"和"配置文件的信息维度"**。当新内容的效果逻辑可以被已有 Action 组合表达时，零代码改动。当需要全新的效果范式时，需要新增 Action 类型（预期频率：初期每两周一次，稳定后每月一次）。这是可接受的——完全避免新增 Action 类型意味着过度抽象，反而不如"写一个新 Action 类"清晰。

---

#### 6. 对 v4.0 的重构策略

**结论：不是全面推倒。v4.0 的核心思想（ActionQueue 结算、Utility AI、EventBus 通信、FSM 精简至 2 例）是正确的，需要修正的是模块组织方式和命名。**

**合并清单（降低模块数，提升内聚度）：**

| 合并后 | 合并前（v4.0 独立模块） | 理由 |
|--------|----------------------|------|
| **CardManager** | CardEffectEngine + ModifierCalculator + CardPlayer + TargetSelector + HandManager + DeckManager + EmberManager | 这些模块围绕"卡牌"这一概念协作，拆散到 L3/L4 两个层里不增加任何价值。CardPlayer/TargetSelector 保留为内部独立类，但属于同一 Manager。 |
| **AIManager** | AIBrain + ProbabilityMatrix + IntentResolver | AI 决策的三个环节在同一个 Manager 中，对外只暴露决策请求和意图输出两个接口。 |
| **BattlefieldManager** | BattlefieldModel + CoreManager + ScanResolver | 战场是数据的权威源。扫描解析是战场几何运算，属于战场系统而非 AI。 |
| **EconomyManager** | RewardResolver + EconomyConfigSO 的运行时读写 | 合并后负责一切"资源流动"：HP 扣减、金币获取、卡牌奖励计算、商店交易。 |
| **TurnManager** | TurnFSM + ActionQueue + GameAction 体系 | TurnFSM 编排回合，ActionQueue 是回合内的结算机制——两者是同一流程的不同阶段。 |

**不变清单（v4.0 设计正确，保留）：**

| 模块 | 保留理由 |
|------|---------|
| EventBus | 已实现，接口稳定 |
| ObjectPool | 已实现，纯基础设施 |
| BaseStateMachine | 已实现，仅供 TurnFSM / CardViewFSM 使用 |
| SaveService | 正确的横切定位（文件 I/O 工具，非 Manager） |
| 所有 SO 配置 | 策划可配，方向正确 |
| GameManager / BattleManager | 生命周期根节点，MOM 模式正确 |
| RelicManager | 独立 Manager 定位正确，EventBus + InsertFront 模式清晰 |
| MapManager | 独立领域，DAG 生成 + 节点状态管理 |
| RunStateManager | 跨战斗聚合根，职责清晰 |
| CardView MVC | 已实现，稳定的 View 层 |
| 其他 View 模块 | 纯表现，方向正确 |

**重构执行建议（按优先级）：**

1. **第一步（立刻）**：采纳本文档的 Manager 清单作为"目标架构"。新的代码按新 Manager 边界写，不往 v4.0 的 L3/L4 拆分模式靠。
2. **第二步（当前迭代）**：将已实现的 CardView MVC / EventBus / ObjectPool / StateMachine 作为 L0 和 L3 的已有资产，不动它们。新写的 Manager 按系统内聚原则组织。
3. **第三步（后续迭代）**：当第一个需要跨 Manager 协作的场景（如"AI 决定攻击某节点 → 扫描解析 → GameAction 入队 → 效果结算 → View 动画"）实现时，用实际代码验证 EventBus + ActionQueue 的协作是否顺畅。
4. **第四步（不紧急）**：本文档的架构定调确认后，重写 `code-module-architecture.html` 为 v5.0，用新的 3 层 + Manager of Managers 组织。旧的 v4.0 HTML 移入 `plan/archive/`。

**不推荐做的事：**
- 不要在新架构完全验证前，去重构已经工作的 CardView FSM / EventBus / ObjectPool。它们不属于架构问题域。
- 不要为了"统一美观"把所有现有代码移动到新的命名空间/文件夹。等新 Manager 实现时自然建立目录结构。
- 不要在 MVP 阶段引入 DI 容器（Zenject/VContainer）。当前 Manager 数 < 15，GameManager/BattleManager 手动构造 + EventBus 解耦已经足够。

---

### 首席程序员分析

> **分析人**: 首席程序员
> **分析日期**: 2026-07-13
> **基于**: GDD v2.8 + v4.0 架构文档审查 + 技术总监评审
> **核心主张**: 以功能系统为着眼点划分模块，3 层架构，Manager of Managers 生命周期，系统间仅通过 EventBus 通信

---

#### 1. 核心模块划分（14 个模块）

按 GDD v2.8 的功能需求归纳，每个模块一句话说清职责。粒度原则：一个"策划会讨论到的完整功能"就是一个模块，不按技术角色（数据/管理/执行）拆分。GameManager / BattleManager 直接管理的顶层模块使用 `Manager` 后缀。

| # | 模块 | 作用域 | 一句话职责 |
|---|------|--------|-----------|
| 1 | **CardManager** | Battle（牌库构成跨 Battle 持久化） | 牌库构成、手牌、弃牌堆、余烬环的全部 CRUD 与生命周期；出牌校验与代价支付的入口协调；卡牌效果定义到 GameAction 的翻译；Modifier 叠加计算 |
| 2 | **BattlefieldManager** | Battle | 5x5 棋盘 25 节点的 InfoState（UnDetected/Detected）管理；核心部署/移动/摧毁；攻击概率判定；扫描区域解析（邻域/路径/扇区/度数筛选/精确侦察）；三色叠层（黄 Ephemeral/绿 Persistent/红 摧毁）生命周期 |
| 3 | **TurnManager** | Battle | 6 阶段回合 FSM（BattleInit/Intent/Draw/Play/EnemyTurn/End）编排；GameAction 原子操作体系定义与 ActionQueue 统一调度执行（含遗物插队）；胜负条件检查 |
| 4 | **AIManager** | Battle | 贝叶斯概率矩阵维护与更新；Utility AI 候选行动打分（读 AIProfileSO）；意图数据生成供 UI 展示 |
| 5 | **MapManager** | Run | 3 层 DAG 地图生成（每层 3-4 阶）；节点类型配比（战斗/精英/休息/商店/事件/升级）；路径选择与节点状态管理 |
| 6 | **EconomyManager** | Run | HP 与金币的收支管理；商店交易计价；战斗奖励结算计算（双向结算：胜利扣 HP + 奖励，失败扣 HP 跳过） |
| 7 | **RelicManager** | Run | 已装备遗物运行时容器；订阅 EventBus 战斗事件，匹配 RelicConfigSO 触发条件，构造 GameAction 并调用 TurnManager.InsertFront() 插队 |
| 8 | **RunStateManager** | Run | 跨战斗持久化数据的聚合根：HP、金币、牌库构成、遗物列表、地图进度。纯数据容器，各 Run-scope Manager 写入自己部分，SaveService 以此为序列化入口 |
| 9 | **EventBus** | 全局基础设施 | 全局发布-订阅总线，所有跨 Manager 通信的唯一通道。无领域知识 |
| 10 | **ObjectPool** | 全局基础设施 | 通用 Component 对象池，管理取用/回收/扩容 |
| 11 | **SaveService** | 全局基础设施 | RunStateManager 的序列化/反序列化文件 I/O；在明确时机（进出节点、退出游戏）由 GameManager 调用 |
| 12 | **CardView** | 表现 | 单卡 MVC（含 CardViewFSM 五态交互）；手牌 Spline 布局；贝塞尔引导箭头；CardView 对象池。纯表现，不做规则判断 |
| 13 | **BattleView** | 表现 | 5x5 棋盘渲染 + 节点三色叠层 + 核心动画；余烬环 + 意图面板 + 回合阶段指示器；手动标记板。纯表现，直接映射 TurnManager 阶段与 BattlefieldManager 数据 |
| 14 | **MapView** | 表现 | 肉鸽地图 UI：节点展示、悬停/点击交互、已通过标记、路径动画。纯表现，直接读取 MapManager 数据 |

**与技术总监方案的对比**: 技术总监提出 9 个 L2 Manager（CardManager / BattlefieldManager / TurnManager / AIManager / MapManager / EconomyManager / RelicManager / RunStateManager / SaveService），本方案在此基础上做了以下调整：
- 将 CardEffectEngine + ModifierCalculator 归入 CardManager 而非 TurnManager——效果翻译和修正值计算服务于"出一张牌"这个流程，天然属于卡牌系统
- 将 SaveService 定位为 L1 基础设施（非 Manager），把"知道存什么"的逻辑分散到各 Run-scope Manager 自身——避免 SaveService 成为需要了解所有系统内部数据的上帝对象
- 将表现层 3 个模块（CardView / BattleView / MapView）明确列出，因为它们本身就是独立的功能交付单元

#### 2. 三层架构

v4.0 的五层（Core/Data/Managers/Actions/View）按**技术角色**分层，导致同一个功能系统的代码散落在 3-4 层。例如"卡牌打出"跨越 L2(CardDataSO) -> L3(HandManager/DeckManager/CardPlayer/EmberManager) -> L4(CardEffectEngine/ModifierCalculator)，阅读和修改都需要跨层跳转——这恰恰是用户反馈的"五层看似分离实则混杂"。

**本方案：三层，按功能垂直内聚。GameManager 通过 Manager of Managers 模式管理所有子 Manager。**

```
┌──────────────────────────────────────────────────────────────┐
│ L3  表现层 (Presentation)                                    │
│                                                              │
│  CardView  │  BattleView  │  MapView                         │
│                                                              │
│  职责：渲染 + 输入转发 + 动画播放。禁止任何规则判断。          │
│  依赖：读 L2 Manager 数据 / 订阅 EventBus 事件                │
│        / 调用 L2 Manager 暴露的协调 API（如"请求出牌"）        │
├──────────────────────────────────────────────────────────────┤
│ L2  领域层 (Domain) — Manager of Managers                    │
│                                                              │
│  ┌─ Run 作用域（跨战斗持久化）────┐  ┌─ Battle 作用域 ──────┐  │
│  │  GameManager 直接持有：        │  │  BattleManager 持有： │  │
│  │                                │  │                      │  │
│  │  MapManager                    │  │  CardManager         │  │
│  │  EconomyManager                │  │  BattlefieldManager  │  │
│  │  RelicManager                  │  │  TurnManager         │  │
│  │  RunStateManager（聚合根）     │  │  AIManager           │  │
│  │                                │  │                      │  │
│  └────────────────────────────────┘  └──────────────────────┘  │
│                                                              │
│  职责：全部游戏规则、状态管理、数值计算。                       │
│  依赖：仅 L1。Manager 间通过 EventBus 通信，内部直接方法调用。  │
│  数据与逻辑同层共置——不拆分"数据层"和"逻辑层"。                │
├──────────────────────────────────────────────────────────────┤
│ L1  基础设施 (Infrastructure)                                │
│                                                              │
│  EventBus  │  ObjectPool  │  BaseStateMachine  │  SaveService│
│                                                              │
│  职责：纯工具能力，无游戏领域知识。可被任何层直接使用。          │
│  依赖：仅 Unity/C# 标准库。                                   │
└──────────────────────────────────────────────────────────────┘
```

**依赖方向**: L3 -> L2 -> L1。严格单向，不可反向。L1 被所有层依赖（虚线边框 = 无领域知识的纯基础设施）。

**与 v4.0 的关键差异**:
- 不再有独立的"数据层"（v4.0 L2）——数据（CardModel、BattlefieldModel、各种 ConfigSO）归入所属领域 Manager。数据驱动通过 ScriptableObject 实现，不靠架构分层。
- 不再有独立的"行动层"（v4.0 L4）——GameAction 体系和 ActionQueue 是 TurnManager 的内部结算机制。CardEffectEngine 属于 CardManager。它们不作为独立模块暴露。
- 不再有独立的"管理层"（v4.0 L3）——Manager 是 MOM 模式中的角色，在架构图中按功能域展示，不按"都是 Manager"归为一层。

#### 3. 模块归属表

| 模块 | 所属层 | 作用域 | 生命周期管理者 | 对外通信方式 |
|------|--------|--------|---------------|-------------|
| EventBus | L1 基础设施 | 全局 | 常驻 | 直接调用（全局静态） |
| ObjectPool | L1 基础设施 | 全局 | 常驻 | 直接调用 |
| BaseStateMachine | L1 基础设施 | 全局 | 常驻 | 继承使用 |
| SaveService | L1 基础设施 | 全局 | GameManager 按需调用 | 直接调用 |
| MapManager | L2 领域 | Run | GameManager | EventBus |
| EconomyManager | L2 领域 | Run | GameManager | EventBus |
| RelicManager | L2 领域 | Run | GameManager | EventBus（监听）+ TurnManager.InsertFront() |
| RunStateManager | L2 领域 | Run | GameManager | 被各 Run-scope Manager 直接读写 |
| CardManager | L2 领域 | Battle(+Run 牌库) | BattleManager | EventBus + TurnManager.Enqueue() |
| BattlefieldManager | L2 领域 | Battle | BattleManager | EventBus |
| TurnManager | L2 领域 | Battle | BattleManager | EventBus + 对外暴露 Enqueue()/InsertFront() |
| AIManager | L2 领域 | Battle | BattleManager | TurnManager.Enqueue() |
| CardView | L3 表现 | 表现 | 随场景生命周期 | 读 CardManager 数据 + EventBus 订阅 |
| BattleView | L3 表现 | 表现 | 随战场生命周期 | 读 BattlefieldManager 数据 + EventBus 订阅 |
| MapView | L3 表现 | 表现 | 随 MapManager 生命周期 | 读 MapManager 数据 |

**生命周期树（Manager of Managers）：**

```
GameManager（应用级，唯一顶层入口）
├── SaveService（横切工具，按需调用）
├── RunStateManager（Run 作用域聚合根）
├── MapManager（Run 作用域）
├── EconomyManager（Run 作用域）
├── RelicManager（Run 作用域）
└── BattleManager（Battle 作用域根：进入战斗创建，结算后销毁）
    ├── TurnManager（含 ActionQueue 实例 + TurnFSM）
    ├── CardManager（含 DeckManager / HandManager / CardPlayer / EmberManager / CardEffectEngine / ModifierCalculator）
    ├── BattlefieldManager（含 BattlefieldModel + ScanResolver）
    └── AIManager（含 ProbabilityMatrix + AIBrain）
```

**归属判断规则**（延续 v4.0 的正确判断标准）：一个状态如果"输掉这场战斗后还有意义"（金币、卡组构成、遗物列表、地图进度），归 GameManager 直接持有的 Run 作用域 Manager；如果"战斗一结束就该清空"（手牌、余烬、当前 ActionQueue），归 BattleManager 创建的 Battle 作用域 Manager。

#### 4. 关键设计原则

**原则 1: 系统内聚，系统间解耦**

一个功能系统的数据、逻辑、配置全部放在一起。CardManager 内部可以包含 CardModel、HandManager、DeckManager、CardPlayer、EmberManager、CardEffectEngine——这些是实现细节，在架构文档中不单独列出。Manager 对外只暴露少量协调 API（如 `RequestPlayCard()`、`GetHandCards()`）和 EventBus 事件。Manager 之间不互相持有引用——AIManager 不持有 BattlefieldManager 的引用，需要信息时通过 EventBus 查询或订阅。

**原则 2: EventBus 是唯一的 Manager 间通信通道**

两个领域 Manager 之间不直接调用方法。唯一的例外是 TurnManager 暴露的 `Enqueue(GameAction)` 和 `InsertFront(GameAction)`——这是领域层内部的结算基础设施，多个 Manager（CardManager、AIManager、RelicManager）都需要往队列推 Action。调用方只传 Action 对象，不操作队列本身。区分"命令"（command，少量协调 API 直接调用）和"事件"（event，走 EventBus 广播），避免"一切皆事件"的过度解耦。

**原则 3: 数据驱动靠配置表，不靠架构分层**

v4.0 把"数据层"单独列为一层。本方案：数据（Model/ScriptableObject）就放在使用它的 Manager 里。"新卡牌只需加配置"靠的是 CardDataSO 的字段完备性和 CardEffectEngine 的效果类型注册机制，不靠把数据拆到独立层。同样，"新敌人 AI 风格只需加配置"靠的是 AIProfileSO 的情报源选择 + 权重参数，不靠 AI 拆成多个层。

**原则 4: 扩展点内置于 Manager，不做全局扩展机制**

每种扩展需求由所属 Manager 自行消化：
- 新卡牌效果类型 -> CardManager 新增 GameAction 子类 + 效果翻译注册
- 新遗物 -> 新增 RelicConfigSO 资产，RelicManager 代码不动
- 新敌人 AI 风格 -> 新增 AIProfileSO 资产，AIManager 代码不动
- 新扫描模式 -> BattlefieldManager 新增 IScanPattern 实现
- 新地图节点类型 -> MapManager 扩展 NodeType 枚举 + 配比配置

共同规律：数据差异走配置，行为差异走接口实现，核心调度流程不变。

**原则 5: FSM 和 ActionQueue 是实现机制，不是架构模块**

v4.0 中 TurnFSM、ActionQueue 作为独立架构模块列出，且有专属章节。本方案：TurnManager **内部使用** BaseStateMachine 实现 6 阶段编排，**内部使用** ActionQueue 实现结算调度——架构文档不出现"FSM"和"ActionQueue"作为独立条目。如果有人问"回合怎么编排的"，答"TurnManager 内部用了 FSM"；但如果问"架构有哪些模块"，答"TurnManager"。同样，BaseStateMachine 保留在 L1 基础设施因为它确实是可复用的通用引擎，但它不配拥有专属架构章节——它和 `List<T>` 一样是"你用的工具"，不是"你架构的一部分"。

#### 5. 对 v4.0 的具体改进建议

**5.1 应合并的模块（降低模块数，提升内聚度）**

| v4.0 模块（分散在多层） | 合并后 | 理由 |
|------------------------|--------|------|
| HandManager + DeckManager + CardPlayer + EmberManager + CardEffectEngine + ModifierCalculator + CardDataSO/CardModel + TargetSelector | **CardManager** | 这些全部围绕"卡牌"这一概念协作。CardEffectEngine 属于 CardManager 而非 TurnManager。TargetSelector 是出牌流程的一个步骤，不独立于出牌存在 |
| CoreManager + BattlefieldModel + NodeData + ScanResolver | **BattlefieldManager** | 战场是一个完整功能。ScanResolver 的扫描是战场空间查询（玩家扫描牌和 AI 扫描都用），不是 AI 专属 |
| TurnFSM + ActionQueue + GameAction 体系 | **TurnManager** | TurnFSM 编排回合阶段，ActionQueue 是回合内的结算机制——同一个流程的不同环节 |
| AIBrain + ProbabilityMatrix + IntentResolver | **AIManager** | AI 的三个环节：追踪 -> 决策 -> 输出。内部紧密协作，对外只暴露决策请求和意图输出 |
| BattlefieldView + NodeView + MarkingBoard + BattleUI(EmberUI/IntentPanel) | **BattleView** | 玩家看到的是"一个战场"，内部用子组件组织代码 |
| CardView MVC + CardViewPool + BezierArrows + HandView | **CardView** | 手牌布局和选择箭头是卡牌交互的一部分，不是一个独立系统 |
| RewardResolver + EconomyConfigSO | **EconomyManager** | 奖励结算是经济系统的一个方法，不独立存在 |

**5.2 应去掉的模块 / 章节**

| v4.0 内容 | 处理方式 | 理由 |
|----------|---------|------|
| ActionQueue 独立模块 + 专属章节（~50 行） | 融入 TurnManager 内部机制，不单独成节 | ActionQueue 是 GameAction 的执行调度器——没有 GameAction 它没有独立存在的意义 |
| AI 架构专属章节（~35 行 + 对比表） | 融入 AIManager 描述 | AI 是 14 个功能系统之一，地位平等，不需要专属架构章节 |
| FSM 精简专属章节（~20 行 + 对比表） | 删除章节，FSM 使用判断移至编码规范文档 | "系统是否该用 FSM"是编码规范问题，不是架构问题 |
| EmberConfigSO / EconomyConfigSO / AIProfileSO / RelicConfigSO 作为独立架构模块 | 归入所属 Manager 的数据定义，不在架构层列出 | ScriptableObject 是 Unity 配置机制。架构文档应关注"策划可以配置什么"，而非"用什么 Unity 类型" |
| 命名规范章节 | 移至 `Docs/architecture/csharp-naming-conventions.md` | 命名规范是编码标准，不是架构设计 |
| TargetSelector 独立模块 | 融入 CardManager（出牌流程的一部分） | 不存在独立于出牌之外的目标选择场景 |

**5.3 v4.0 中保留并延续的设计决策**

- **Manager of Managers 生命周期树**: GameManager -> BattleManager -> Battle 子系统。层次化生命周期管理，方向正确。
- **效果即 Action，Action 进队列**: 所有战斗效果封装为 GameAction，统一调度。核心逻辑保留，只是 ActionQueue 不作为独立架构模块暴露。
- **RelicManager 的插队机制**: 遗物通过订阅事件 + InsertFront 实现反应式效果。正确的设计。
- **一切规则皆数据**: ScriptableObject 驱动数值。保留原则，但不再为此单独分一层。
- **归属判断规则** ("输掉战斗后还有意义" -> Run 作用域): 清晰的边界判断标准。
- **FSM 只保留 2 个**: TurnFSM（TurnManager 内部）和 CardViewFSM（CardView 内部）。精简方向正确。

**5.4 架构文档重写建议结构**

若基于此分析重写 `code-module-architecture.html`（建议版本号 v5.0），推荐的章节结构：

1. **设计理念**（半页）—— 3 层单向依赖、Manager of Managers、EventBus 通信、数据驱动
2. **层级架构总览**（一页图）—— 3 层，14 个模块的位置与颜色编码
3. **生命周期归属**（半页）—— GameManager 持有树，Run vs Battle 作用域
4. **模块详情**（主体，14 个卡片）—— 每个模块：职责一句话 + 边界约束 + 扩展方式
5. **扩展点速查表**（半页）—— 新卡牌/新遗物/新敌人/新扫描模式/新地图节点分别只需做什么

不再需要的独立章节：ActionQueue 结算机制（融入 TurnManager）、AI 架构（融入 AIManager）、FSM 精简（移至编码规范）、命名规范（移至编码规范文档）。

---

### Unity 专家分析

> **分析人**: Unity 引擎专家
> **分析日期**: 2026-07-13
> **分析基准**: GDD v2.8 + 当前代码库现状 + 技术总监评审 + 首席程序员分析
> **核心主张**: 在首席程序员 3 层 14 模块的架构基础上，从 Unity 引擎实现角度给出 MonoBehaviour/纯C# 选择、ScriptableObject 配置设计、生命周期管理、EventBus 规范、现有代码重用评估和性能建议

---

#### 1. MonoBehaviour vs 纯 C# 类的选择

**核心原则：逻辑是纯 C#，表现是 MonoBehaviour。** 凡是只操作数据、不需要 Transform/GameObject/协程的类，都应写为纯 C#，由 Manager 持有。

**纯 C# 类（由 Manager 构造和管理，零 Unity 依赖）：**

| 所属 Manager | 纯 C# 内部实现 | 说明 |
|-------------|---------------|------|
| **CardManager** | `DeckModel`、`HandModel`、`CostResolver`、`CardEffectEngine`、`ModifierCalculator` | 牌库/手牌/弃牌堆是纯数据容器；代价校验/颜色匹配是纯算法；效果→Action 翻译是纯数据映射 |
| **BattlefieldManager** | `BattlefieldModel`、`NodeModel`、`ScanResolver` | 25 节点状态、核心位置、InfoState 均为数据；扫描几何运算（邻域/路径/扇区）是纯数学 |
| **TurnManager** | `TurnFSM`、`ActionQueue`、`GameAction` 及其子类 | TurnFSM 继承 `BaseStateMachine`（L1），已是纯 C#；ActionQueue 是纯数据结构队列调度 |
| **AIManager** | `AIBrain`、`ProbabilityMatrix` | 贝叶斯矩阵(C(25,3)=2300 布局)是纯数据+纯算法；Utility AI 打分是纯数学 |
| **EconomyManager** | `EconomyCalculator` | HP/金币计算、奖励结算——纯数据查表+算术 |
| **RelicManager** | `RelicTriggerEvaluator` | EventBus 订阅+条件评估+Action 构造，全部在代码中，无 Transform 依赖 |
| **MapManager** | `MapGenerator`、`MapState` | DAG 生成纯算法；节点状态纯数据 |
| **RunStateManager** | `RunState` 聚合模型 | 数据聚合根，纯 C# 可序列化 struct/class |
| **EventBus** | 已实现 | 纯 C# 静态泛型类 |
| **ObjectPool** | 已实现 | 纯 C# 泛型类 |
| **BaseStateMachine** | 已实现 | 纯 C# 通用 FSM 引擎 |
| **SaveService** | 待实现 | 文件 I/O 工具，纯 C# |

**MonoBehaviour 类（需要场景挂载 / Transform / SpriteRenderer / 协程 / Collider）：**

| 所属 View | MB 实现类 | 说明 |
|----------|----------|------|
| **CardView** (L3) | `CardView` + `CardViewController` + `HandView` | 已实现。CardView 是纯显示原语（DOTween/SpriteRenderer）；CardViewController 处理 6 个 Unity 输入接口；HandView 做 Spline 布局 |
| **CardView** (L3) | `BezierArrows` (单例 MB) | 待重建（文件已在重构中删除）。使用 Unity Splines 包绘制曲线箭头 |
| **CardView** (L3) | `CardViewPool` (纯 C# 池管理器) | 已实现。管理 CardViewController 的取用/回收。虽然是纯 C#，但管理的是 MB 实例 |
| **BattleView** (L3) | `BattlefieldView` + `NodeView[25]` | BattlefieldView 管理 5x5 网格根节点；NodeView 处理单节点 SpriteRenderer + Collider + 三色叠层子 SR |
| **BattleView** (L3) | `EmberRingUI`、`IntentPanelUI`、`MarkingBoardUI`、`BulletUI`、`BattleUI`、`TurnPhaseIndicator` | 全部待新建。UGUI 或 UI Toolkit 实现 |
| **MapView** (L3) | `RoguelikeMapUI` | 待新建 |
| **生命周期根** | `GameManager` (MB, DontDestroyOnLoad) | 待新建。唯一跨场景 MB |
| **生命周期根** | `BattleManager` (MB, Battle 场景内) | 待新建。在 Awake() 中 new 所有 Battle 域纯 C# 子系统 |

**决策规则——满足任一条件则必须是 MB：**
1. 需要访问 `transform`（移动/旋转/缩放/父子层级）
2. 需要 Unity 生命周期回调（`Awake`/`Start`/`Update`/`OnEnable`/`OnDisable`）
3. 需要 `[SerializeField]` 在检视面板引用场景中的其他对象或 Prefab
4. 需要使用协程（`StartCoroutine`）
5. 需要 `Instantiate`/`Destroy` GameObject（虽然可从纯 C# 调用，但通常由 MB 管理生命周期更自然）
6. 需要挂载 Collider 接收物理/UI 射线检测

否则，纯 C#。

---

#### 2. ScriptableObject 配置架构

采用**"按实体类型分散小 SO + 少量单例全局配置表"** 的混合模式。

**按实体类型的分散 SO（每实体一个 `.asset` 文件，支持多人并行编辑不冲突）：**

```
Assets/Data/Card/               ← 每张卡牌一个 CardDataSO.asset
  ├── BlindStrike.asset          （盲击 · Common · 红 · 零代价 · 弃牌触发 · 随机攻击1节点）
  ├── ProbeWind.asset            （探风 · Common · 蓝 · 零代价 · 弃牌触发 · 随机侦察2节点）
  ├── ScanGrid.asset             （扫视 · Common · 蓝 · 弃1张 · 田字2x2扫描4节点）
  ├── Aim.asset                  （瞄准 · Common · 红蓝双色 · 弃2张 · 查1打1）
  ├── Smoke.asset                （烟雾 · Common · 绿 · 弃1张 · 移动己方核心）
  ├── Mine.asset                 （地雷 · Common · 红绿 · 弃1红 · 红色假核心）
  ├── Flare.asset                （照明弹 · Common · 蓝绿 · 弃1蓝 · 蓝色假核心）
  └── Rush.asset                 （急袭 · Common · 红 · 弃1红+1其他 · 攻击2节点）

Assets/Data/Enemy/              ← 每个敌人类型一个 EnemyConfigSO.asset
  ├── Grunt.asset                （行动循环、TOP-K 参数、条件触发分支）
  ├── EliteSniper.asset
  └── BossWarden.asset

Assets/Data/Relic/              ← 每个遗物一个 RelicConfigSO.asset
Assets/Data/Event/              ← 每个肉鸽地图事件一个 EventConfigSO.asset
```

**单例全局配置 SO（每个仅一个 `.asset` 实例，策划调数值的集中入口）：**

```
Assets/Data/Config/
  ├── EconomyConfig.asset        ← GDD §5.6：hpLossPerCoreLost[]、goldRewardMap、cardRewardRarityWeights[]
  ├── BattleConfig.asset         ← 棋盘大小(5x5)、核心数(3)、手牌上限(10)、初始手牌(5)、初始牌组定义
  ├── MapConfig.asset            ← DAG 参数、各层节点类型配比（GDD §6.2）
  └── CardPoolConfig.asset       ← 稀有度权重[0.75,0.20,0.05]、各稀有度卡池 AssetReference 列表
```

**CardDataSO 字段从旧版迁移到 GDD v2.8：**

```csharp
// 旧字段 — 全部废弃（能量/伤害模型已不使用）
// BaseCost、BaseDamage — 删除

// GDD v2.8 新字段
[SerializeField] private Suit[] _suits;                  // 自身花色（Blue/Red/Green/Silver）
[SerializeField] private CostType _costType;              // Consume / HP / EnemyBuff
[SerializeField] private int _consumeCount;               // 需消耗牌数
[SerializeField] private Suit[] _colorRequirements;       // 颜色费用要求，长度==_consumeCount（如[Red, Blue, Any]）
[SerializeField] private float _emberBudget;              // 余烬预算（设计师度量值，不对玩家展示）
[SerializeField] private Rarity _rarity;                  // Common / Uncommon / Rare
[SerializeField] private EffectDescriptor[] _effects;     // 效果描述符列表
[SerializeField] private bool _hasDiscardTrigger;         // 是否带弃牌触发效果（盲击/探风为true）
[SerializeField] private EffectDescriptor _discardEffect; // 弃牌时触发的效果（必须为随机目标，防止退化循环）
```

**EnemyConfigSO 关键字段（数据驱动 AI 行为）：**

```csharp
[SerializeField] private string _enemyId;
[SerializeField] private ActionStep[] _actionLoop;       // 行动循环："侦察→攻击"、"攻击→攻击→移动"等
[SerializeField] private int _topK;                       // TOP-K 瞄准参数，K越小越精确（难度越高）
[SerializeField] private ConditionalAction[] _conditions; // 条件触发分支（如"玩家核心被确认→追加攻击"）
```

**SO 设计原则：**
- SO 之间不互相引用（通过 string ID/枚举 + 运行时查找），避免 Unity 资源引用图膨胀和循环依赖。
- 所有 SO 通过 Addressables 的 `AssetReference` 加载，禁止 `Resources.Load()`。
- 经济/战斗数值集中在单例 Config SO 中，策划在一个文件调数值。
- 卡牌/敌人/遗物各一个 `.asset` 文件，支持多人并行编辑不冲突。
- 每个 SO 类型标注 `[CreateAssetMenu(menuName = "Cognitive Shot/...")]`，在 Unity Editor 的 Create 菜单中可见。

---

#### 3. 生命周期管理

基于首席程序员的生命周期树，补充 Unity 场景内的具体管理方式。

**场景层级结构（BattleScene 加载时）：**

```
BattleScene (Unity Scene)
│
├── [MB] GameManager (DontDestroyOnLoad，从启动场景带过来)
│   │   持有：RunStateManager、EconomyManager、RelicManager、MapManager、SaveService
│   │   职责：Run 层生命周期 + 场景加载/卸载
│   │
│   └── [MB] BattleManager (场景中预放置或 GameManager 动态实例化)
│       │   在 Awake() 中构造所有 Battle 域纯 C# 子系统：
│       │
│       ├── [纯C#] BattlefieldModel     ← new BattlefieldModel(battleConfig)
│       ├── [纯C#] CardManager          ← new CardManager(startingDeck, battleConfig)
│       │   ├── DeckModel               ← 内部创建
│       │   ├── HandModel               ← 内部创建
│       │   ├── CostResolver            ← 内部创建
│       │   ├── CardEffectEngine        ← 内部创建
│       │   └── ModifierCalculator      ← 内部创建
│       ├── [纯C#] TurnManager          ← new TurnManager()
│       │   ├── TurnFSM                 ← 内部创建，继承 BaseStateMachine
│       │   └── ActionQueue             ← 内部创建
│       ├── [纯C#] AIManager            ← new AIManager(enemyConfig)
│       │   ├── ProbabilityMatrix       ← 内部创建
│       │   └── AIBrain                 ← 内部创建
│       └── 注入依赖：CardEffectEngine.ActionQueue = TurnManager.ActionQueue
│                     AIManager.BattlefieldModel = BattlefieldModel
│                     ...
│
├── [MB] BattlefieldView (场景中预放置，Inspector 中拖入 NodeView Prefab 引用)
│   └── [MB] NodeView[25] (由 BattlefieldView 在 Awake 时通过 ObjectPool 生成)
│
├── [MB] HandArea (场景中预放置)
│   ├── [MB] HandView (引用 SplineContainer)
│   └── [纯C#] CardViewPool (在 HandArea.Awake 时构造，预热 15 个 CardViewController)
│
├── [MB] UI Canvas (场景中预放置，UI Toolkit 或 UGUI)
│   ├── [MB] EmberRingUI       ← 订阅 EmberProgressChangedEvent
│   ├── [MB] IntentPanelUI     ← 订阅 IntentRevealedEvent
│   ├── [MB] MarkingBoardUI    ← 读 BattlefieldManager 数据 + 玩家点击
│   ├── [MB] BulletUI          ← 订阅 TurnPhaseEnteredEvent
│   └── [MB] BattleUI          ← 订阅 TurnPhaseEnteredEvent、HPChangedEvent
│
├── [MB] TargetSelector (单例，场景中预放置)
│   └── [MB] BezierArrows (单例，由 TargetSelector 或 CardViewController 激活)
```

**创建/销毁规则表：**

| 对象类型 | 创建时机 | 销毁时机 | 管理者 |
|---------|---------|---------|--------|
| 纯 C# 子系统 | `BattleManager.Awake()` 中 `new` | `BattleManager.OnDestroy()` 中 Dispose/Clear | `BattleManager` |
| `NodeView` (池化) | `BattlefieldView.Awake()` 时预热 25 个 | 场景卸载时 `ObjectPool` 清空 | `BattlefieldView` |
| `CardView` (池化) | `CardViewPool` 构造时预热 15 个 | 场景卸载时池清空 | `CardViewPool` |
| UI 面板 (MB) | 场景中预放置 | 场景卸载（Unity 自动管理） | Unity 场景管理 |
| `GameManager` (MB) | 启动场景 `Awake`，标记 `DontDestroyOnLoad` | Run 结束 | 自身 |
| `BattleManager` (MB) | 战斗场景加载时 `Awake` | 战斗结束 `OnDestroy`（GameManager 卸载场景触发） | `GameManager` |
| BezierArrows (MB) | 场景中预放置 | 场景卸载 | Unity 场景管理 |

**关键生命周期规则：**

1. **唯一跨场景对象**：`GameManager` 是唯一使用 `DontDestroyOnLoad` 的 MB。它持有 `RunStateManager` 及所有 Run 域的纯 C# 系统。战斗间这些数据不销毁。

2. **纯 C# 系统不碰 Unity API**：纯 C# 子系统通过构造函数注入依赖（SO 配置、接口引用），绝对不在纯 C# 类中调用 `FindObjectOfType<>()`、`GameObject.Find()`、`GetComponent<>()`。

3. **对象池预热时机**：CardView 池（15 个）和 NodeView 池（25 个）在各自管理者的 `Awake()` 中预热（`ObjectPool` 构造函数的 `defaultCapacity` 参数），避免首帧 `Instantiate` 卡顿。

4. **协程归属**：协程只在 Manager MB 上启动。纯 C# 有异步需求时：(a) 首选通过 EventBus 事件驱动（TurnFSM 等下一阶段不是"等 N 秒"，而是"等条件满足"）；(b) 需要定时等待用 `UniTask.Delay`（需添加 UniTask 包依赖）；(c) 简单的 DOTween 动画在 CardView/NodView 的 MB 中直接使用 `.OnComplete()` 回调。

5. **战斗间清理**：BattleManager.OnDestroy 必须：(a) 清空所有 EventBus 订阅（Battle 域系统在构造时订阅，Dispose 时取消）；(b) 清空 ActionQueue；(c) 通知 CardViewPool/NodeView 池回收所有活跃对象。

---

#### 4. EventBus 使用规范

当前 EventBus 实现正确（泛型静态总线、struct 事件零 GC、快照+存活校验），以下定义使用边界。

**事件定义组织：**

```
Assets/Scripts/Events/           ← 所有事件 struct 定义
  ├── CardEvents.cs              ← CardPlayed、CardDiscarded、CardDrawn、EmberProgressChanged
  ├── BattleEvents.cs            ← CoreDestroyed、NodeDestroyed、ScanPerformed、AttackResolved
  ├── TurnEvents.cs              ← TurnPhaseEntered、TurnPhaseExited、BattleStarted、BattleEnded
  └── AIEvents.cs                ← IntentRevealed、EnemyActionExecuted
```

**典型事件定义示例：**

```csharp
// 使用 struct 实现 IEvent，栈分配零 GC
public struct CardPlayedEvent : IEvent {
    public string CardId;
    public int[] TargetNodeIds;       // 最多 N 个目标
    public CostType CostPaid;         // 实际支付的代价类型
}

public struct ScanPerformedEvent : IEvent {
    public int[] ScannedNodeIds;      // 被扫描覆盖的节点
    public int CoreCount;             // 扫描返回的核心数
    public ScanPersistence Persistence; // Ephemeral / Persistent
}

public struct CoreDestroyedEvent : IEvent {
    public int NodeId;
    public int OwnerPlayerId;         // 哪方核心被摧毁
    public bool IsFakeCore;           // 是否假核心被摧毁
}
```

**走 EventBus 的场景（跨 Manager、松耦合、一对多通知）：**

| 事件 | 发布者 | 主要订阅者 |
|------|--------|-----------|
| `CardPlayedEvent` | CardManager | BattlefieldView(播放攻击/扫描动画)、HandView(移除手牌)、EmberRingUI(更新余烬)、AIManager(记录玩家操作) |
| `CardDiscardedEvent` | CostResolver | EmberRingUI(余烬进度+1段)、DeckModel(移入弃牌堆)、RelicManager(触发弃牌相关遗物) |
| `CoreDestroyedEvent` | TurnManager/ActionQueue | BattlefieldView(红色骷髅图标、核心计数徽章更新)、EconomyManager(结算用)、AIManager(自排除推理) |
| `ScanPerformedEvent` | CardEffectEngine | BattlefieldView(黄色/绿色叠层动画+徽章弹出)、ProbabilityMatrix(AI更新贝叶斯)、RelicManager |
| `TurnPhaseEnteredEvent` | TurnFSM | 所有UI(启用/禁用对应交互)、HandView(手牌可拖拽性)、BulletUI(子弹获取动画)、AIManager(Intent阶段锁定决策) |
| `IntentRevealedEvent` | AIManager | IntentPanelUI(显示意图文本)、BattlefieldView(目标节点预览高亮) |
| `BattleEndedEvent` | BattleManager | EconomyManager(结算HP/金币)、GameManager(触发场景切换)、SaveService(存档) |

**走直接方法调用（同 Manager 内、紧耦合、需要同步返回值）：**

```
BattleManager → TurnManager.TurnFSM.TransitionTo(Phase.Draw)  // 编排层的同步命令
BattleManager → BattlefieldModel.GetNodeState(id)               // 需要同步返回值
CardManager.CostResolver → CardManager.HandModel.GetPlayableCards()  // 同 Manager 内查询
AIManager.AIBrain → AIManager.ProbabilityMatrix.GetTopK(k)      // AI 内部数据流
CardEffectEngine → TurnManager.ActionQueue.Enqueue(action)      // CardManager 往 TurnManager 的队列推 Action（跨 Manager 但是结算基础设施）
BattlefieldView → BattlefieldModel (只读查询)                    // View 读 Model 纯数据
```

**判断规则：**

1. "调用者必须在调用后立刻得到同步返回值吗？" -- 是，直接调用。
2. "这个消息需要同时通知 3 个以上不同的 Manager 吗？" -- 是，EventBus。
3. "这是同一个 Manager 内部的类间调用吗？" -- 是，直接调用（系统内聚）。
4. "这是两个不同领域 Manager 之间的通信，且不是往 ActionQueue 推 Action？" -- 是，EventBus。

**注意事项：**
- struct 事件字段用 `public` 而非属性（减少 IL 大小，栈分配无装箱）。
- MB 订阅者在 `OnEnable` 订阅、`OnDisable` 取消。纯 C# 系统在构造时订阅、在 `Dispose()` 中取消。
- 不要在 `Publish` 的回调中再次 `Publish` 同类型事件（可能导致非预期的递归逻辑）。

---

#### 5. 对现有代码的重用评估

基于当前代码库（`Assets/Scripts/` 目录下已实现的文件），逐项评估重用价值：

| 现有模块 | 文件位置 | 评估 | 建议操作 |
|---------|---------|------|---------|
| **CardView (MB)** | `Gameplay/Card/CardView.cs` (~95行) | **优秀。** 职责干净：纯显示原语（DOTween 动画 + 颜色控制 + 排序层级 + 全局操作锁）。零游戏逻辑。接口稳定。 | **直接保留，零修改。** `MoveTo`/`RotateTo`/`ScaleTo`/`SetColor`/`SetAlpha`/`SetSortingOrder`/`SetOperating`/`KillAll` 已覆盖所有 GDD 表现需求。 |
| **CardViewController (MB)** | `Gameplay/Card/CardViewController.cs` (~267行) | **良好。** MVC Controller 层。持有 CardView + CardViewFSM + CardModel。实现 6 个 Unity 输入接口。职责明确但需为 GDD v2.8 扩展。 | **保留核心结构，需扩展：** (1) 添加 `SetPlayableBorder(Color)` 根据 CostResolver 的代价可支付性显示绿/红边框；(2) 添加 `PlayedState` 处理出牌后动画→移入弃牌堆；(3) 扩展 CardModel 绑定新字段（花色、代价类型）；(4) ChoosingState 集成重建后的 BezierArrows。 |
| **CardViewFSM (纯 C#)** | `Gameplay/Card/CardViewFSM/CardViewFSM.cs` (~90行) | **优秀。** 5 状态，转换条件集中在 `RegisterTransitions()` 一处声明。使用 `FuncPredicate` lambda 读标志位。 | **直接保留。** 需添加 `PlayedState`（出牌结算动画态），在 `RegisterTransitions()` 加一行转换。现有 Idle/Hover/Drag/Choosing/Disabled 五态无需改动。 |
| **CardViewState + 5 子类** | `Gameplay/Card/CardViewFSM/CardViewState.cs` + `CardViewStates/*.cs` | **优秀。** 每个 State 只调 View 的 `SetXxx()`/`ClearXxx()` 方法，极简。 | **保留全部 5 个 State。** 新增 `PlayedState : CardViewState`，OnEnter 调缩放淡出动画。 |
| **CardModel (纯 C#)** | `Gameplay/Card/CardModel.cs` (~27行) | **结构正确，字段过时。** 纯 C# 方向正确。当前字段为旧版能量/伤害模型。 | **保留纯 C# 结构，字段需重大扩展：** (1) 添加 `Suit[]`、`CostType`、`ConsumeCount`、`ColorRequirements`、`EmberBudget`；(2) 添加 `CardZone CurrentZone` 枚举；(3) 添加 `List<IModifier> Modifiers`。 |
| **CardDataSO (SO)** | `Data/Card/CardDataSo.cs` (~38行) | **模式正确，字段全部过时。** SO 作为卡牌模板配置的方向正确。 | **保留 SO 模式，字段完全重新设计。** 见上文 §2 的新字段 Schema。添加 `[CreateAssetMenu]` 属性。 |
| **HandView (MB)** | `UI/HandView.cs` (~60行) | **优秀。** Spline 手牌布局，简洁高效。`AddCard`/`RemoveCard`/`UpdateCardPositions` 接口清晰。 | **保留。** 需扩展：(1) `SetAllPlayableBorders(Color)` 根据代价可支付性批量更新卡牌边框；(2) 公开卡牌位置查询接口供余烬取回动画使用；(3) 移除卡牌时发布 EventBus 通知。 |
| **BaseStateMachine (纯 C#)** | `Utils/StateMachine/BaseStateMachine.cs` (~121行) | **优秀。** 通用 FSM，At/Any 转换 + FuncPredicate 优先级评估。独立于 Unity。 | **直接复用。** TurnFSM 的 6 阶段继承 BaseStateMachine 实现。是项目标准 FSM 引擎。 |
| **IState/ITransition/IPredicate 等** | `Utils/StateMachine/*.cs` (5 个文件) | **完善。** 接口定义干净，FuncPredicate 包装 lambda。 | **全部保留。** TurnFSM 各阶段实现 IState，条件用 FuncPredicate。 |
| **EventBus** | `Utils/EventBus/*.cs` (5 个文件) | **优秀。** 泛型静态总线、struct 事件零 GC、快照+存活校验、IL2CPP 兼容。 | **直接使用，零修改。** 按上文 §4 规范在 `Assets/Scripts/Events/` 下定义事件。 |
| **ObjectPool** | `Utils/ObjectPool.cs` (~83行) | **良好。** 泛型对象池，支持预热、maxSize 限制、自动扩容。 | **直接复用。** CardView 池已用。NodeView 池需新建。 |
| **TargetSelector (MB)** | `Gameplay/Target/TargetSelector.cs` (~150行) | **中等。** 单例 MB。已实现目标注册/高亮/选择/取消流程框架，但有多处 TODO。 | **保留并完善。** (1) 补全 `BeginTargeting`/`Cancel`/`Finish` 中的 TODO；(2) 额外发布 EventBus 事件；(3) 集成 BezierArrows 的 Show/Hide。 |
| **BezierArrows** | 文件已删除 | **不存在。** 在重构中移除，需要从头重建。 | **必须重建。** 使用 Unity Splines 包（已集成），2 BezierKnots 定义曲线。接口：`Show(from, to)` / `Hide()` / `UpdateTarget(Vector3 mousePos)`。 |
| **NodeView (MB)** | `Gameplay/Node/NodeView.cs` | **基础可用。** 单节点显示组件，有基本 SpriteRenderer。 | **保留结构，大幅扩展：** (1) 添加子 SpriteRenderer 实现三色叠层（红>绿>黄优先级）；(2) 核心计数徽章（TextMeshPro）；(3) DOTween 淡出/弹入动画；(4) 实现 `ITargetView` 接口。 |
| **CardViewPool (纯 C#)** | `Gameplay/Card/CardViewPool.cs` (~30行) | **良好。** 封装 ObjectPool，提供 `Get(model)` / `Release(view)` 接口。 | **保留。** 无需修改。 |
| **BackGroundClickHandler (MB)** | `Gameplay/BackGroundClickHandler.cs` | **可用。** 检测点击空白区域。 | **保留。** 用于取消选择/关闭面板。 |
| **CardPlayer (MB)** | `Gameplay/Card/CardPlayer.cs` | **待评估。** 出牌流程相关。 | **可能需要重构。** 出牌核心逻辑应移至纯 C# 的 `CardManager` 中。如果 CardPlayer 有表现层职责可保留为 L3 View 辅助，否则废弃并迁移逻辑。 |
| **ITarget / ITargetView / TargetType 等** | `Gameplay/Target/*.cs` (8 个文件) | **基础框架可用。** 接口定义方向正确。 | **保留接口体系。** ITarget 由 NodeModel 实现（纯 C#），ITargetView 由 NodeView 实现（MB）。TargetType 枚举需对齐 GDD。 |

**总结：核心架构组件（FSM 引擎、EventBus、ObjectPool、CardView MVC、HandView）全部可直接保留。主要新工作在于：**
1. **CardDataSO / CardModel 字段迁移**到 GDD v2.8（代价系统、花色系统、余烬预算）
2. **BezierArrows 重建**（ChoosingState 和 TargetSelector 依赖）
3. **NodeView 大扩展**（三色叠层渲染 + 核心计数徽章 + DOTween 动画）
4. **新建纯 C# 游戏逻辑层**：BattlefieldModel、DeckModel/HandModel、CostResolver、CardEffectEngine、TurnFSM、AIManager、ActionQueue、EconomyCalculator 等
5. **新建全部 UI 面板**：EmberRingUI、IntentPanelUI、MarkingBoardUI、BulletUI、BattleUI、RoguelikeMapUI

---

#### 6. 性能考量

**25 节点棋盘：零性能风险。**

- 25 个 GameObject + SpriteRenderer + BoxCollider，Unity 轻松处理。
- 优化建议：网格背景使用单张静态 Sprite（标记 `static` 启用静态批处理），交互层用 25 个独立 NodeView（需要独立 Collider 接收点击）。
- 三色叠层（黄/绿/红）：MVP 阶段在每个 NodeView 下挂 1-2 个子 SpriteRenderer（最多 50 个额外 SR），通过 `sortingOrder` 控制渲染优先级。这在 25 节点规模下零性能压力。
- DOTween 动画（淡出 0.5s、弹入 0.3s）同时最多 25 个并行 Tween，DOTween 内部有对象池，不会产生 GC 压力。

**卡牌渲染：已优化。**

- 手牌上限 10 张 + 子弹 1 个 = 最多 11 个 CardView。已使用 `ObjectPool<CardViewController>`，避免 `Instantiate`/`Destroy` 的 GC。
- DOTween 动画仅在手牌布局变化时触发（约 0.2s 的 MoveTo），调用频率低。

**AI 贝叶斯计算（C(25,3)=2300 种布局）：算法层面无需特殊优化。**

- 2300 种布局，即使每次全量枚举和贝叶斯更新，现代 CPU 在 <1ms 内完成。
- **关键优化不是算法复杂度，而是触发时机**：使用脏标记模式，只在约束变化时重算（新扫描/新攻击/核心被摧毁），不在 `Update()` 中每帧计算。

```csharp
// ProbabilityMatrix.cs — 脏标记模式，避免无效计算
public class ProbabilityMatrix {
    private bool _isDirty = true;
    private float[] _cachedProbabilities = new float[25];  // 复用数组，零分配

    public void OnConstraintChanged(IScanConstraint constraint) {
        _isDirty = true;  // 标记需要重算，但不立即计算
    }

    public float GetProbability(int nodeId) {
        if (_isDirty) Recalculate();
        return _cachedProbabilities[nodeId];
    }

    private void Recalculate() {
        // 遍历 2300 种预计算布局组合，检查约束，更新概率
        // 结果写入已分配的 _cachedProbabilities，零 GC
        _isDirty = false;
    }
}
```

- 2300 种布局组合在 AI 初始化时一次性预计算为 `int[2300][3]`，后续只需遍历检查。零动态内存分配。
- 扩展性评估：BOSS 战 4 核心 C(25,4)=12,650，5 核心 C(25,5)=53,130，仍在毫秒级。仅当超过 C(25,6)=177,100 时（如未来扩展到 6 核心），才需考虑 Job System + Burst 编译并行化。当前无需。

**EventBus 发布性能：**

- struct 事件栈分配，零 GC。
- `Publish()` 中快照创建在每次发布时分配一个小 HashSet（通常订阅者 1-5 个，GC 可忽略）。
- 回合切换事件（`TurnPhaseEnteredEvent`）每回合仅几次发布，不在热路径上。

**通用 Unity 性能纪律（全员遵守）：**

1. `Update()` 第一行必须是 early-exit 守卫（`if (!_isDirty) return;` 或 `if (_fsm == null) return;`）。
2. 遍历集合用 `for (int i = 0; i < list.Count; i++)` 而非 `foreach`，避免迭代器分配。
3. 物理射线检测用 `Physics.RaycastNonAlloc`。
4. 字符串拼接（战斗日志、UI 文本）用 `StringBuilder`。
5. 所有运行时 `Instantiate` 走 ObjectPool，禁止裸 `Instantiate`/`Destroy`。
6. DOTween 的 lambda 回调会产生 GC 闭包分配——热路径中避免。DOTween 动画参数优先用预定义枚举（`Ease.OutQuart`），不用自定义曲线。
7. UI 面板优先使用 UI Toolkit（性能优于 UGUI 的 Canvas 重建）。世界空间战斗 UI（节点叠层、核心徽章）使用 SpriteRenderer，不走 Canvas。

---

## 最终架构方案

> 以下为综合三位 agent 讨论后的一致结论，作为代码实现的权威参考。

### 命名体系

| 后缀 | 判断标准 | 示例 |
|------|---------|------|
| **Manager** | GameManager / BattleManager 直接持有，拥有数据+逻辑+生命周期的聚合根 | `CardManager`、`BattlefieldManager`、`TurnManager`、`AIManager`、`MapManager`、`EconomyManager`、`RelicManager`、`RunStateManager` |
| **Service** | 无状态横切工具，不拥有数据 | `SaveService` |
| **Engine** | Manager 内部的效果处理器，按类型查注册表调度 | `CardEffectEngine` |
| **Calculator / Resolver** | Manager 内部的无状态纯计算方法 | `ModifierCalculator`、`CostResolver`、`ScanResolver` |
| **Model / Data** | 纯数据，无行为方法 | `CardModel`、`NodeModel`、`BattlefieldModel` |
| **SO** | ScriptableObject 策划可编辑配置 | `CardDataSO`、`EnemyConfigSO`、`AIProfileSO` |
| **FSM** | 继承 BaseStateMachine，仅限满足 FSM 精简清单三条标准的模块 | `TurnFSM`、`CardViewFSM` |
| **View / UI** | 纯表现层，不含规则判断 | `CardView`、`BattleView`、`MapView`、`EmberRingUI` |
| **Pool** | 对象池封装 | `CardViewPool` |

### 层级架构

```
L1  基础设施
  EventBus  │  ObjectPool  │  BaseStateMachine  │  SaveService

L2  领域层（Manager of Managers）
  GameManager 持有：
    Run 作用域：RunStateManager / MapManager / EconomyManager / RelicManager
    └─ BattleManager（Battle 作用域根，进入战斗创建，结算后销毁）
         Battle 作用域：CardManager / BattlefieldManager / TurnManager / AIManager

L3  表现层
  CardView  │  BattleView  │  MapView
```

### 生命周期树

```
GameManager（应用级，唯一顶层入口，DontDestroyOnLoad）
├── SaveService（横切工具，按需调用）
├── RunStateManager（Run 作用域聚合根）
├── MapManager（Run 作用域）
├── EconomyManager（Run 作用域）
├── RelicManager（Run 作用域）
└── BattleManager（Battle 作用域根：进入战斗创建，结算后销毁）
    ├── TurnManager（含 ActionQueue + TurnFSM）
    ├── CardManager（含 DeckManager / HandManager / CardPlayer / EmberManager / CardEffectEngine / ModifierCalculator）
    ├── BattlefieldManager（含 BattlefieldModel + ScanResolver）
    └── AIManager（含 ProbabilityMatrix + AIBrain）
```

### Manager 间通信规则

| 通信方式 | 适用场景 |
|---------|---------|
| **EventBus 广播** | 两个不同领域 Manager 之间；需要通知 3+ 个订阅者 |
| **直接方法调用** | 同一 Manager 内部；调用者需要同步返回值 |
| **TurnManager.Enqueue() / InsertFront()** | 唯一例外——CardManager / AIManager / RelicManager 往结算队列推 Action |
