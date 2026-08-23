---
title: TargetSelector 系统修改计划
status: approved
last_updated: 2026-08-23
last_published: null
related:
  - Docs/architecture/card/card-play-targeting-design.md
  - Docs/gdd/systems/04-card-system.md
  - Docs/gdd/systems/03-battlefield-node-system.md
---

# TargetSelector 系统修改计划

**项目：** Cognitive Shot
**日期：** 2026-08-21
**状态：** Approved（用户已确认，实施中）

---

## 1. 背景与目标

TargetSelector 当前实现为单步选择（Valid/Focused 高亮、多选列表、点满自动确认），存在以下问题：

1. **遮蔽方案缺失**：原计划用 Mask 阻挡非合法目标交互，UGUI 化后与卡牌 SortingOrder 管理冲突，需要新方案
2. **能力缺口**：GDD 初始牌组需要区域选择（扫视 2×2）、多步选择（瞄准/烟雾）、手牌选牌（代价支付）、随机目标（盲击/探风）
3. **接口臃肿**：ITarget 承载了免疫/隐身/类别/核心归属等能力方法，只有 Node 类目标用得上，其他实现者被迫空实现
4. **职责混乱**：TargetSelector 既管会话又算合法性又直接驱动视图高亮；且持有 BattleFieldView/HandView 序列化引用——TargetSelector 不应只服务战斗场景，战斗外场景（奖励选卡、商店）同样需要选择会话
5. **架构偏差**：ChoosingState 直接调用 TargetSelector.ShowArrow，违反 card-play-targeting-design.md v2 约定

本计划定义 TargetSelector 的修改规格。核心思想（用户确认的架构方向）：

> **TargetSelector 只负责指挥** —— 管理选择会话、广播最精简的事件；由响应系统（BattleFieldTargetingResponder / HandTargetingResponder）自行用 TargetResolver + BoardGeometry + 坐标反算工具计算合法集；**合法性判定不"问实体"**，由领域解析层完成；**接口只保留身份与描述**，能力全部下沉到领域模型。

**显示模式与视觉职责（v3.0 补充，用户确认）**：

> 选择会话分两种**显示模式**——**Arrow 模式**（单次选择：无暗化、无 Valid 高亮，箭头从发动物指向鼠标 + 悬停反馈，点击即确认）与 **Dim 模式**（卡牌选择/多选：全体暗化 + 合法目标高亮，点满确认）。TargetSelector 判定模式并维护**会话上下文**（Mode / ValidIds / SelectedIds / FocusedId 的唯一数据源）；**响应系统只算数据、写上下文、受理点击，不含渲染代码**；**视图读上下文自行渲染全部视觉效果**——"显示什么"由上下文回答，"怎么显示"由 View 自己实现。

---

## 2. 需求盘点（GDD 初始牌组 8 张卡）

| 卡牌 | 选择需求 | 模式 | 显示模式（D26） |
|------|---------|------|----------------|
| 盲击 | 随机攻击 1 节点 | Random（程序选，直接结算） | — |
| 探风 | 随机侦察 2 节点 | Random（程序选，直接结算） | — |
| 扫视 | 田字 2×2 区域（4 节点） | Targeted + 区域悬停跟随预览 | **Arrow**（单次点击确认，区域预览随鼠标） |
| 瞄准 | 探查 1 节点 → 攻击 1 节点（两步，节点可不同） | Targeted 多步 | **Arrow**（每步单点） |
| 烟雾 | 选己方核心 → 选相邻节点（两步，第二步受邻接约束） | Targeted 多步 | **Arrow**（每步单点） |
| 地雷/照明弹 | 选 1 节点放置假核心 | Targeted 单步 | **Arrow** |
| 急袭 | 选 2 节点（多目标） | Targeted 多选 | **Dim**（暗化 + 高亮，点满 2 个确认） |
| 子弹 | 选 1 节点 | Targeted 单步 | **Arrow** |

代价支付（消耗代价"从手牌选要弃的牌"）同样走 TargetSelector（CardInHand）——恒为 **Dim** 模式（暗化 + 高亮可选手牌）。

---

## 3. 架构总览

### 3.1 架构图：六层职责（v3.0 起视图层为独立层）

```
【编排层 L5】 CardPlayer（协程链：代价选牌 → 目标步骤1 → 目标步骤2 → Debug 结算）
                  │  BeginTargeting(source, arrowOrigin, onConfirmed, onCancelled)   ①方法调用（会话唯一入口）
                  ▼
【指挥层 L3】 TargetSelector（场景无关 · 与 SelectionMask + Arrow 打包为复用预制体）
               · 会话状态机：Begin / 点满自动确认 / Cancel / Finish
               · 显示模式判定（D26）：CardInHand 或 RequiredCount>1 → Dim；否则 → Arrow
               · 会话上下文（唯一数据源）：Mode / ValidIds / SelectedIds / FocusedId
               · 响应者注册表（运行时注册）+ 查询转发（放行 / 区域展开）
               · 舞台开关：Mask（仅 Dim 激活）/ 箭头（仅 Arrow 显示）/ 右键取消轮询
      ┌───────────┼──────────────────┐
      │ ②EventBus 2 事件              │ ③方法调用（注册 / 查询 / 点击上报）
      │  SessionStarted{Context}     │
      │  SessionEnded                │
      ▼                              ▼
【响应层 L6】 BattleFieldTargetingResponder / HandTargetingResponder（薄协调层）
             （其他场景：注册新响应者，TargetSelector 零修改）
             · 自注册 RegisterResponder(type, this)
             · SessionStarted：TargetResolver 算合法集（一次）→ 写 Context.ValidIds → 视图层 EnterTargetMode(context)
             · Dim 模式悬停：轮询 / 读 IsPointerOver → 写 Context.FocusedId（Arrow 模式由视图指针事件自写）
             · 实现 ISelectionResponder（放行查询 / 区域展开）—— 不含任何渲染代码（D27）
      ┌──────────┼──────────────────┐
      │ ④EnterTargetMode(context)     │ ⑤点击上报（视图 → TargetSelector.OnTargetClicked）
      ▼                              ▼
【视图层】 NodeView / CoreView / CardView / BattleFieldView（视觉自管，D27）
          · 读会话上下文自行推导并渲染 Valid / Focused / Selected 视觉（标出与更新全在视图内）
          · Arrow 模式：自身指针事件写 Context.FocusedId（自管悬停，无 Mask 吞事件问题）
          · 扫视区域预览：BattleFieldView 读 FocusedId → BoardGeometry.GetArea → 复用 ShowGroupOutline 机制
          · 仅上报点击；不被外部每帧驱动高亮
      ┌──────────┼──────────────────┐
      │ ⑥调用解析/几何层                │
      ▼                              ▼
【解析层 L2】 TargetResolver（合法性解析，纯 C#）
             BoardGeometry.GetArea（区域展开）
             ScreenPointGridMapper（网格 O(1) 反算，Dim 模式悬停轮询 / Mask 放行查询用）
      │
      ▼
【数据层 L1】 领域模型（可选择对象的权威数据源）
             BattleFieldModel（摧毁态/核心归属） CardManager（手牌） CardModel（花色/实例Id）
```

### 3.2 六层职责表

| 层 | 组件 | 职责 | 不做 |
|----|------|------|------|
| 编排 L5 | CardPlayer | 协程链编排多步选择、驱动卡牌动画、Debug 结算 | 不触碰 TargetSelector 内部状态 |
| 指挥 L3 | TargetSelector | 会话生命周期、显示模式判定（D26）、会话上下文维护、事件广播、输入汇聚、Mask（仅 Dim）/箭头（仅 Arrow）开关、右键取消轮询、查询转发 | 不算合法性、不算几何、不持有实体注册表、不持有视图引用、不含渲染代码 |
| 响应 L6 | BattleFieldTargetingResponder / HandTargetingResponder | 订阅事件、算合法集（一次）写 Context.ValidIds、Dim 模式悬停轮询写 FocusedId、接管 raycastTarget、Enter/ExitTargetMode 通知视图层、实现 ISelectionResponder | 不改领域数据、**不写任何渲染/高亮代码**（标出与视觉更新全由视图执行，D27） |
| 视图层 | NodeView / CoreView / CardView / BattleFieldView | 读会话上下文自行推导并渲染全部视觉效果（标出合法区域、悬停反馈、选中态更新）；Arrow 模式自管悬停（指针事件写 FocusedId）；扫视区域预览（复用 ShowGroupOutline）；仅上报点击 | 不算合法性（不依赖领域模型）、不改上下文数据（FocusedId 除外） |
| 解析 L2 | TargetResolver / BoardGeometry / ScreenPointGridMapper | 合法性解析、区域展开、网格坐标反算（纯 C#，无 Unity 视图依赖） | 不接触视图对象 |
| 数据 L1 | BattleFieldModel / CardManager / CardModel | 领域状态权威源 | — |

### 3.3 通信契约

| 通道 | 方向 | 内容 | 通道类型 |
|------|------|------|---------|
| BeginTargeting | CardPlayer → TargetSelector | ITargetSource + arrowOrigin + 确认/取消回调 | 方法调用（会话唯一入口） |
| RegisterResponder / UnregisterResponder | 响应者 → TargetSelector | TargetType 类别 + 自身 | 方法调用（OnEnable/OnDisable 自注册） |
| TargetingSessionStarted | TargetSelector → 响应者 | 会话上下文（Mode + Source） | EventBus |
| TargetingSessionEnded | TargetSelector → 响应者 | 结束信号 | EventBus |
| ~~TargetingSelectionChanged~~ | — | **移除（v3.0）**：SelectedIds 直接维护在会话上下文中，视图自行读取渲染 | — |
| OnTargetClicked | 视图 → TargetSelector | entityId | 方法调用（输入汇聚） |
| EnterTargetMode(context) / ExitTargetMode | 响应者 → 视图层 | 会话上下文引用（null = 退出） | 方法调用 |
| FocusedId 写入 | 视图（Arrow，自身指针事件）/ 响应者（Dim，轮询）→ 上下文 | 悬停焦点 Id | 字段写入 |
| IsScreenPointOverValidTarget | SelectionMask → TargetSelector → 当前响应者 | 屏幕点 | 方法调用转发 |
| ExpandSelection | TargetSelector → 当前响应者 | entityId → 展开目标组 | 方法调用（区域展开） |
| EnterTargetMode / ExitTargetMode（出牌意图） | CardView FSM → CardPlayer | CardId | EventBus |

### 3.4 TargetSelector 的界限与场景无关性（用户评审确认）

**界限（Q1 结论）**——对照"统一管理对象 / 限定可选 GO / 发送信息控制显示"三个职能：

- ✅ **发送信息控制显示**：成立且是核心职责。但发送的是**最小事件**（仅 2 个，v3.0 起），不含"高亮谁"的具体指令——显示细节（哪些 Valid/Focused/Selected）由**视图读会话上下文自行推导渲染**（D27），响应者只提供合法集数据。
- ❌ **统一管理可被选择的对象**：不成立。TargetSelector **不持有实体注册表**（D13）；"可被选择的对象"的权威数据在领域模型（BattleFieldModel 管节点/核心，CardManager 管卡牌）。TargetSelector 管理的是**选择会话**——谁在选、选了几个、何时结束。
- ❌ **根据源头/原因限定可选 GO**：不成立。TargetSelector 只**传递需求**（ITargetSource：类型/数量/约束），"限定"的计算者是 TargetResolver、执行者是响应系统；TargetSelector 不重复校验合法性。

> **一句话边界：TargetSelector = 会话状态机 + 事件广播器 + 输入汇聚点 + 舞台开关（Mask/箭头）+ 查询转发器。它是"选择流程"的指挥，不是"可选择对象"的管理中心。**

**场景无关性（Q2 结论）**：TargetSelector 不持有任何具体视图引用（BattleFieldView/HandView 序列化引用移除）。会话所需的视图能力由**响应者自注册**提供（D17）：

- TargetSelector 维护运行时注册表 `Dictionary<TargetType, ISelectionResponder>`
- 战场响应者注册 `AnyNode / SelfCore / AnyCore`，手牌响应者注册 `CardInHand`
- `BeginTargeting` 按 `Source.TargetType` 查表定位会话响应者；查无 → 警告 + 拒绝会话
- TargetSelector 仅剩的序列化引用为 **SelectionMask + Arrow**——三者打包为跨场景复用预制体（TargetingService）
- 战斗外场景（奖励选卡、商店）：放入 TargetingService 预制体 + 注册自己的响应者，TargetSelector 代码零修改

### 3.5 类形态判定：静态类 vs Singleton（D20）

本次设计中的纯逻辑类（TargetResolver / BoardGeometry / ScreenPointGridMapper）保持**静态类**；有状态的服务类继承项目既有单例基类。对比分析：

| 维度 | 静态类 | Singleton（MonoBehaviour） |
|------|--------|---------------------------|
| 状态 | 无状态纯函数（数据经参数传入） | 持会话/生命周期状态 |
| 场景接线 | 零接线 | 场景需放 GameObject、管理重复实例 |
| 生命周期开销 | 无 | Awake/OnDestroy、销毁逻辑 |
| 调用方式 | 直接调用，依赖显式（参数） | Instance 调用，依赖隐式 |
| Inspector 配置 | 不支持（配置作参数传入） | 支持序列化字段 |
| 多态/可替换 | 不支持（需要时重构为实例+策略） | 可继承重写 |

**判定规则**：

- 无状态纯函数（几何/坐标/解析）→ **静态类**——与现有 BoardGeometry 风格一致；依赖显式传入（source/field/hand），符合本项目的解耦偏好；若未来需要状态或多态（如 TargetResolver 按敌人类型分派），再重构为实例+策略，当前 YAGNI
- 有状态 / 需 MonoBehaviour 生命周期 / 需 Inspector 接线 → **单例或普通组件**

**TargetSelector 的单例形态**：继承 `SceneSingleton<TargetSelector>`（与 CardManager/BattleManager 同族），而非 `Singleton<T>`（DontDestroyOnLoad）——原因：

1. 选择会话不跨场景（会话永远在单个场景内开始并结束），无跨场景持久状态
2. `Singleton<T>` 的 DontDestroyOnLoad 会让旧场景的 Mask Canvas（sortingOrder 为旧场景配置）与序列化引用随对象存活到新场景——跨场景后层级错误、引用可能悬空；SceneSingleton 每场景独立实例，引用与层级配置随场景走

---

## 4. 核心设计决策

| # | 决策点 | 结论 |
|---|--------|------|
| D1 | 瞄准两步语义 | 两次点选，节点可不同（探查节点 ≠ 攻击节点） |
| D2 | 扫视 2×2 选法 | 悬停跟随预览：区域随鼠标移动、边缘自动适配收缩、点击确认 |
| D3 | 目标范围 | 共享棋盘节点无归属，攻击类统一 **AnyNode**（非摧毁节点皆可选）；EnemyNode/FriendlyNode/CardOnField 枚举值移除 |
| D4 | 烟雾语义 | 两步：① 选己方真实核心（SelfCore，核心为独立可选实体）② 选其相邻节点（邻接约束依赖第一步结果） |
| D5 | 遮蔽方案 | **总 Mask 遮罩覆盖全场景 + 自定义射线放行**：合法目标屏幕区域穿透（可 hover/click），其余区域被 Mask 拦截；Mask 点击 = 取消选择。**v3.0 修订（D26/D28）**：Mask 仅在 **Dim 模式**激活；Arrow 模式无 Mask |
| D6 | 非合法目标视觉 | 不做灰显；靠"合法目标高亮 + Mask 半透明暗色"区分。**v3.0 修订：MVP 默认半透明暗色**（效果 2/3 的全体暗化需求）；暗化仅 Dim 模式出现，Arrow 模式无暗化 |
| D7 | 多目标确认 | 点满 N 个自动确认；已选目标再点取消选择；右键取消全部。**v3.0 修订（D28）**：Arrow 模式点击非法目标 = **无操作不取消**；"背景点击取消"仅 Dim 模式经 Mask 生效 |
| D8 | Random 展示 | 直接结算不展示（攻击/侦察的结果视觉即揭示） |
| D9 | 多步建模 | **原子会话 + 回调编排**：TargetSelector 保持"一次会话选一类目标"；多步由效果执行层用回调/协程链编排 |
| D10 | 手牌选牌 | **纳入本次范围**，走 TargetSelector 统一会话机制（CardInHand + 花色/排除约束） |
| D11 | 异步执行载体 | 建立**最小异步效果骨架**（回调驱动 + 协程链），为未来效果引擎打基础 |
| D12 | ~~保持双注册~~ | **被 D13 取代**：注册表随能力判定一同下沉，TargetSelector 不再维护任何实体注册表 |
| D13 | 接口精简 | ITarget 仅保留 `EntityId`（纯身份）；能力方法（免疫/隐身/类别/核心归属）移除——合法性判定由领域解析层 `TargetResolver` 完成，不"问实体" |
| D14 | 职责分离 | TargetSelector 只指挥：广播最精简事件（会话开始/结束），射线放行与区域展开通过轻量查询接口 `ISelectionResponder` 回给 TargetSelector。**v3.0 修订（D27）**："响应系统自行计算高亮"改为"响应系统算合法集数据写上下文，视图读上下文自渲染"；选中变化事件移除（上下文权威） |
| D15 | Core 组件化 | Core 扩写为组件化 UIGO：CoreInfo（数据，保留现有类名）+ 新增 CoreView（MonoBehaviour：图标/指针事件/高亮）。己方核心（真实+假）以 CoreView 呈现，成为独立可选实体 |
| D16 | 悬停由响应系统驱动 | **战场侧**：选择阶段响应系统每帧轮询鼠标位置 → 坐标反算（D19）映射到具体实体 → 自行更新悬停/区域高亮。不依赖 per-node 指针事件——Mask 拦截区域会吞掉节点的 OnPointerExit（悬停状态残留），轮询方案完全不受 Mask 影响。**手牌侧**：直接指针事件——卡牌 Canvas 在 Mask 之上，合法卡开 raycastTarget 后事件天然到达；悬停标志由卡牌自身指针事件写入，响应者读 `IsPointerOver` 标志驱动高亮（与 FSM Hover 动画同源，互不冲突）。两侧 TargetSelector 均不感知悬停。**v3.0 修订（D26/D27）**：悬停机制按模式分支——**Arrow 模式**（无 Mask）视图用自身指针事件自管悬停（写 Context.FocusedId 并自渲染）；**Dim 模式**保留响应者轮询+反算（战场）/读 IsPointerOver（手牌）写 FocusedId。两侧视图均只读上下文渲染 |
| D17 | 响应者自注册 | TargetSelector 移除全部视图序列化引用；响应者 OnEnable 自注册到 TargetType→ISelectionResponder 注册表。战斗外场景复用 TargetSelector 零修改（§3.4） |
| D18 | 响应系统独立组件 | 战场选择逻辑提取为独立组件 **BattleFieldTargetingResponder**（并列挂场景、持 BattleFieldView 单向引用），防止 BattleFieldView 变成"网格+叠层+CoreView 生命周期+选择响应"四合一巨类；手牌侧对称提取 **HandTargetingResponder** |
| D19 | 坐标反算（仅战场） | 战场悬停轮询与 Mask 放行查询不逐实体做 rect 命中测试（O(n)），改用 `ScreenPointGridMapper`（O(1) 逆变换）。**手牌不做反算**（v2.4 修正）：计划原稿的手牌反算理由（IsOperating 锁导致 per-card 指针事件失效）正是 §5.10 要修掉的问题——锁跳过之后事件天然可用，反算反而需要复制布局公式 + 阈值调参 + 动画中位置偏差，属自找麻烦（用户评审确认）；反算删除后 HandLayout 共享公式失去意义，类一并删除（v2.5） |
| D20 | 类形态判定 | 无状态纯函数类（TargetResolver/BoardGeometry/ScreenPointGridMapper）保持**静态**（零接线、依赖显式、与 BoardGeometry 风格一致）；有状态服务 TargetSelector 继承 **SceneSingleton&lt;TargetSelector&gt;**（会话不跨场景，不用 DontDestroyOnLoad 的 Singleton&lt;T&gt;）。判定表见 §3.5 |
| D21 | CardId 类型 int 化 | CardModel.CardId 由 string（Guid）改为 **int**，CardManager 自 100 起分配（节点 0-24 / 核心 30-49 / 卡牌 100+ 分段，CardId 即卡牌实体 Id）。替代原"新增 InstanceId"方案（用户评审：CardId 已是唯一标识，直接换类型，最小改动）。波及：CardZoneChangedEvent/CardDiscardedEvent、DeckManager.Remove、EmberManager.TryRetrieve、HandView.SyncHand、CardViewController.CardId。模板 ID（CardDataSo._cardId）保持 string |
| D22 | 多步卡牌识别 | 瞄准/烟雾多步编排在 CardPlayer 按**模板 CardId 常量分支**（c5=瞄准、c6=烟雾）；初始牌组资产 ID 约定 c2-c9（盲击/探风/扫视/瞄准/烟雾/地雷/照明弹/急袭），创建资产时对齐（Editor 步骤） |
| D23 | Random 触发延后 | 本次不实现 Random 卡牌的出牌触发入口（后续扩展 DragState 拖放结算）；仅实现 `RngSystem.CardTarget` 随机流 + TargetResolver Random 解析支持 + CardPlayer 内 Random 分支（无 UI 触发） |
| D24 | CardView 高亮复用特效 | CardView 实现 ITargetView（v3.0：SetTargetingContext）复用现有材质特效（零预制体改动）：Valid=描边、Focused=描边+稀有度辉光、Selected=描边+灰化（用户评审确认）；v3.0 起渲染由 CardView 读上下文自行驱动（D27） |
| D25 | 战场 Mask 维持穿透方案 | 评审（用户提议"Mask 全拦截 + 中央反算直调"后维持原案）：Mask 放行查询已含"先判类型 + 坐标反算"，穿透后由视图自报点击——保持 UGUI 事件归属、节点多核心时靠 CoreView 自身 rect raycast 天然命中、选择/非选择共用一套点击管道 |
| D26 | 显示模式判定 | **Arrow 模式**：无暗化、无 Valid 高亮，箭头（发动物原位 → 鼠标）+ 悬停反馈，点击合法目标即确认。**Dim 模式**：全体暗化（Mask 半透明）+ 合法目标高亮，点满 RequiredCount 确认。判定规则：`TargetType == CardInHand \|\| RequiredCount > 1 → Dim；否则 → Arrow`。扫视（Grid2x2 单次点击确认）归 Arrow + 区域悬停预览；**箭头仅 Arrow 模式显示，Mask 仅 Dim 模式激活**。战场选择采用方案二（单点 Arrow、多点 Dim，用户确认） |
| D27 | 视图自管视觉 + 薄协调层 | TargetSelector 维护**会话上下文**（Mode/ValidIds/SelectedIds/FocusedId 唯一数据源）并随 SessionStarted 广播；响应者只：算合法集写 ValidIds、Dim 模式悬停轮询写 FocusedId、受理放行/展开查询、Enter/ExitTargetMode 通知视图层——**不含任何渲染代码**；视图持上下文引用后**自行推导并渲染**全部视觉（HighlightState 降为视图内部词汇，优先级链保留在视图内）。**合法集计算与标出分离（用户确认）**：Responder 仅于 SessionStarted 用 TargetResolver 算一次合法集数据写入 Context.ValidIds，随即退出视觉流程；合法区域标出及此后一切视觉响应（悬停/选中/区域预览）均由 View 读上下文自行执行，View 不依赖领域模型。合法集填充不随模式变化（ValidIds 恒为可点击集——Arrow 模式亦用于悬停/点击校验），仅"Valid 是否渲染"随模式（Arrow 不渲染，D26） |
| D28 | Arrow 模式交互 | 无 Mask、无暗化；点击非法区域（摧毁节点/空白）= **无操作**（不取消，避免点歪打断瞄准）；右键**任意处**取消（TargetSelector 会话期间 Input System 轮询 rightButton）；悬停走视图自身指针事件（D16 修订）；发动物保持原位（Choosing 态微浮放大），箭头从其指向鼠标 |

---

## 5. 模块设计规格

### 5.1 目标协议层（D13）

**ITarget —— 纯身份标记，零负担**：

```csharp
public interface ITarget
{
    int EntityId { get; }
}
```

- `IsImmune` / `IsStealth` / `OwnerPlayerId` / `Kind` / `HasRealCoreOf` **全部移除**
- 摧毁/隐身/归属/核心信息是**领域数据**（NodeModel.IsDestroyed、CoreInfo.OwnerPlayerId 等），由 TargetResolver 直接读领域模型判定，不再通过接口"问实体"
- NodeModel / CoreInfo / CardModel 实现该接口仅各一行属性
- 实体 Id 战斗内全局唯一，按类别分段避免冲突：节点 0-24（BoardGeometry）、核心 30-49（CoreId）、卡牌 100+（CardManager 分配）。**CardModel.CardId 类型改为 int，即卡牌实体 Id**（D21）；模板 ID（CardDataSo._cardId）保持 string

**ITargetSource —— 仅 WHAT 描述，无领域能力**：

```csharp
public interface ITargetSource
{
    int SourcePlayerId { get; }
    TargetType TargetType { get; }
    int RequiredCount { get; }
    AreaShape AreaShape { get; }          // None = 普通点选；Grid2x2 = 区域选择
    TargetConstraint Constraint { get; }  // 纯数据约束，可空
}
```

**TargetConstraint —— 纯数据约束（替代原 ITargetFilter 接口）**：

```csharp
public sealed class TargetConstraint
{
    public int AdjacentToEntityId { get; }  // -1 = 无；烟雾第二步：邻接第一步所选核心的节点
    public CardSuit RequiredSuit { get; }   // 0 = 无；代价颜色要求（弃 1 红等）
    public int ExcludeEntityId { get; }     // -1 = 无；代价选择排除出牌卡自身
    public static TargetConstraint None { get; }
}
```

约束是**数据**而非行为：响应系统/解析器解释它。多步编排时第二步的邻接约束在第一步回调后由编排层闭包构造，无需新接口类型。原 `ITargetFilter` / `TargetingFilter` / `TargetEqualityComparer` 删除，由 TargetResolver 取代。

**TargetType / AreaShape / HighlightState**：

```csharp
public enum TargetType { None, AnyNode, SelfCore, AnyCore, CardInHand }
// 移除：EnemyNode、FriendlyNode（共享棋盘节点无归属，D3）、CardOnField（MVP 无场上卡）
// AnyCore 预留，MVP 未用

public enum AreaShape { None, Grid2x2 }

public enum HighlightState { None, Valid, Focused, Selected }
// v3.0（D27）：降为视图内部渲染词汇——视图据会话上下文自行推导（不再被外部 SetHighlight 驱动）
// Selected 仅 Dim 模式出现；Arrow 模式下 Valid 不渲染（D26）
// NodeView/CoreView 优先级链：Focused > Selected > Valid > GroupOutline > 基础色

public enum TargetingMode { None, Arrow, Dim }
// Arrow：单次选择（无暗化/无 Valid 高亮/箭头/悬停反馈/点击即确认）
// Dim：  卡牌选择或多选（全体暗化/合法目标高亮/点满确认）
```

**TargetingSessionContext —— 会话上下文（纯数据，唯一数据源，D27）**：

```csharp
/// <summary>
/// 会话上下文：选择会话的唯一数据源（纯数据）。TargetSelector 创建并持有；
/// 响应者写 ValidIds；FocusedId 由视图（Arrow 指针事件）或响应者（Dim 轮询）写；
/// TargetSelector 写 SelectedIds；视图读上下文自行推导并渲染视觉。
/// </summary>
public sealed class TargetingSessionContext
{
    public TargetingMode Mode { get; }
    public ITargetSource Source { get; }
    public HashSet<int> ValidIds { get; } = new();   // 可点击集：两模式恒填充（悬停/点击校验共用）；仅 Dim 模式渲染 Valid 视觉
    public List<int> SelectedIds { get; } = new();   // 已选实体 Id（与 TargetSelector 内部 ITarget 列表同步维护）
    public int FocusedId { get; set; } = -1;         // 悬停焦点：Arrow 模式由视图指针事件写；Dim 模式由响应者轮询写

    public TargetingSessionContext(TargetingMode mode, ITargetSource source)
    {
        Mode = mode;
        Source = source;
    }
}
```

### 5.2 解析层（纯 C#，D13/D14）

本节与 §5.3 的类均为**静态类**（无状态纯函数），判定依据见 §3.5。

**TargetResolver —— 合法性解析**。与实体能力解耦：直接读领域模型（BattleFieldModel / CardModel），不依赖 ITarget 的任何能力方法。供响应系统（写 Context.ValidIds）与效果层（Random 解析）共用：

```csharp
public static class TargetResolver
{
    public static List<ITarget> Resolve(ITargetSource source, BattleFieldModel field, IReadOnlyList<CardModel> hand)
    {
        // 按 source.TargetType 分派：
        //  AnyNode      → field 非摧毁节点（Constraint.AdjacentToEntityId 时取 BoardGeometry 邻域交集）
        //  SelfCore     → field 中 SourcePlayerId 己方真实核心（CoreInfo）
        //  AnyCore      → field 中所有核心（预留，MVP 未用）
        //  CardInHand   → hand 中满足花色 + 排除约束的卡牌
        //  AreaShape    → 锚点 = 非摧毁节点（悬停预览由 BattleFieldView 读 FocusedId 经 BoardGeometry 完成；
        //                 点击展开由响应者 ExpandSelection 完成，见 §5.7）
        //  Random 模式  → 同一 Resolve，由效果层从中随机抽取
    }
}
```

**BoardGeometry.GetArea（新增）**：`GetArea(anchorId, AreaShape)` —— Grid2x2 返回以锚点为中心的 2×2 非摧毁节点，靠边时向棋盘内侧收缩（与 GDD 扫视"田字网格"一致）。

### 5.3 坐标工具层（纯 C#，D19）

均为静态类（无状态纯函数），判定依据见 §3.5。

**ScreenPointGridMapper —— 网格 O(1) 反算**（`Gameplay/BattleField/`）：

```csharp
public static class ScreenPointGridMapper
{
    /// <summary>屏幕点 → 网格节点。O(1) 逆变换：先转 Canvas 局部坐标，再按
    /// GridOrigin + CellSize + CellSpacing 反算 row/col（含间隙判定）。</summary>
    public static bool TryMapToCell(Vector2 screenPoint, Camera eventCamera,
        RectTransform canvasRect, Vector2 gridOrigin, float cellSize, float cellSpacing,
        int gridRows, int gridCols, out int nodeId);
}
```

供 BattleFieldTargetingResponder **Dim 模式悬停轮询**与 Mask 放行查询（Node/Core 会话）共用（D26）。

**手牌不设坐标反算**（v2.4 修正，D16/D19）：手牌悬停与点击由卡牌自身指针事件承担——卡牌 Canvas 在 Mask 之上，合法卡开 raycastTarget 后事件天然到达（IsSelecting 期间跳过防穿透锁，见 §5.10）。原稿的 HandLayout 反算方案删除：复制布局公式 + 阈值调参 + 动画中位置偏差，收益为零。**HandLayout 类本身一并删除**（v2.5）：反算删除后布局公式只剩 HandView 单一消费者，共享无意义，正向公式留在 HandView 原位。

### 5.4 指挥中心 TargetSelector（D9/D14/D17/D20）

```csharp
public class TargetSelector : SceneSingleton<TargetSelector>   // Managers.SceneSingleton，using Managers;
{
    // Instance 由基类提供，无需自写 Instance/Awake。
    // 不用 Singleton<T>（DontDestroyOnLoad）：会话不跨场景，跨场景后 Mask 层级/引用会失效，见 §3.5。
    public bool IsSelecting { get; }
    public TargetingSessionContext Context { get; }   // 当前会话上下文（null = 无会话）

    // 场景引用仅剩这两项，与 TargetSelector 打包为跨场景复用预制体（TargetingService）
    [SerializeField] private SelectionMask _selectionMask;
    [SerializeField] private Arrow _arrow;

    // 响应者注册表（运行时，非 Inspector 接线）—— 无任何视图类引用
    private readonly Dictionary<TargetType, ISelectionResponder> _responders = new();
    private ISelectionResponder _activeResponder;
    private readonly List<ITarget> _selectedTargets = new();   // 以 ExpandSelection 展开后的目标组为单位（ITarget，供 TargetResult）
    private Action<TargetResult> _onConfirmed;
    private Action _onCancelled;

    public void RegisterResponder(TargetType type, ISelectionResponder responder);
    public void UnregisterResponder(TargetType type);

    // 原子会话 + 回调（移除全局 OnConfirmed/OnCancelled 事件）
    public void BeginTargeting(ITargetSource source, Transform arrowOrigin,
        Action<TargetResult> onConfirmed, Action onCancelled);

    public void Cancel();                            // 右键轮询（D28）/ Mask 点击 / CardPlayer 调用
    public void OnTargetClicked(int entityId);       // 输入汇聚（悬停不经此通道）

    // 查询转发（SelectionMask.IsRaycastLocationValid 调用）
    public bool IsScreenPointOverValidTarget(Vector2 screenPoint, Camera eventCamera)
        => _activeResponder.IsScreenPointOverValidTarget(screenPoint, eventCamera);
    public IReadOnlyList<ITarget> ExpandSelection(int entityId)
        => _activeResponder.ExpandSelection(entityId);

    // 显示模式判定（D26）—— 纯函数
    public static TargetingMode DetermineMode(ITargetSource source)
        => source.TargetType == TargetType.CardInHand || source.RequiredCount > 1
            ? TargetingMode.Dim : TargetingMode.Arrow;
}
```

**会话流程（BeginTargeting）**：
1. 守卫：已有会话 → 警告忽略；`_responders` 查无 source.TargetType → 警告 + 拒绝会话
2. 模式判定 `DetermineMode(source)`（D26）→ 创建 `TargetingSessionContext(mode, source)`（会话状态即上下文，唯一数据源）
3. 广播 `TargetingSessionStarted{Context}`（EventBus）——响应者算合法集写 `Context.ValidIds` 并调用视图层 EnterTargetMode(context)，视图自行渲染
4. **仅 Dim 模式**激活 SelectionMask（放行查询走 `_activeResponder`）；Arrow 模式不激活 Mask（D26/D28）
5. **仅 Arrow 模式** ShowArrow(origin)（Dim 模式无箭头——发起卡以 Choosing 态标识，D26）

**点击处理**：`Context.ValidIds.Contains(entityId)` 不通过 → **忽略（无操作）**（D28；Dim 模式非法点击已被 Mask 拦截，同样忽略）。通过 → 经 responder.ExpandSelection 展开（区域→节点组 / 普通→单元素）→ 以组为单位管理多选（组内任一成员再点 = 取消该组；RequiredCount=1 时新点替换旧选）→ 同步写 `Context.SelectedIds`（视图自行读取渲染，**无 SelectionChanged 事件**）→ 组数达 RequiredCount → Finish(result)。

**右键取消轮询（D28）**：会话期间 Update 检测 `Mouse.current.rightButton.wasPressedThisFrame` → Cancel()。与卡牌 FSM 右键路径（Choosing→Idle → CardPlayer 取消）收敛于同一回调，Cancel 幂等。

**Finish 内部顺序（关键约定，保证多步无残留）**：
1. 广播 `TargetingSessionEnded`（响应者调视图层 ExitTargetMode、清 Context 数据、停轮询）
2. 清内部状态、隐藏 Mask（若激活）、HideArrow、Context 置 null
3. 触发 `_onConfirmed(result)`——后一步会话的 `SessionStarted` 因此**严格晚于**前一步 `SessionEnded`

**Cancel**：同上顺序，第 3 步改触发 `_onCancelled()`。

### 5.5 事件协议（EventBus）

```csharp
// Events.cs 新增 —— TargetSelector 唯一对外"指挥"通道（悬停不广播，D16）
public struct TargetingSessionStarted : IEvent { public TargetingSessionContext Context; }
public struct TargetingSessionEnded : IEvent { }
// TargetingSelectionChanged 移除（v3.0）：SelectedIds 直接维护在会话上下文中，视图自行读取渲染（D27）
// 另有 EnterTargetMode / ExitTargetMode（CardView FSM → CardPlayer，出牌意图）
```

响应系统在 OnEnable/OnDisable 订阅，按 `Context.Source.TargetType` 过滤自己负责的会话；SessionEnded 无类别，两个响应者幂等清理自身状态。

### 5.6 SelectionMask：自定义射线放行（D5/D26）

全屏 Image 的自定义子类（不继承 Mask——避免 stencil 视觉裁剪）。**仅在 Dim 模式激活**（BeginTargeting 时由 TargetSelector 依模式决定，D26；Finish/Cancel 停用）；Arrow 模式完全无 Mask（D28）：

```csharp
public class SelectionMask : Image, IPointerClickHandler
{
    public override bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        => !TargetSelector.Instance.IsScreenPointOverValidTarget(screenPoint, eventCamera);

    public void OnPointerClick(PointerEventData eventData)
        => TargetSelector.Instance?.Cancel();
}
```

- 屏幕点落在合法目标区域 → 返回 `false`（穿透，下层目标可 hover/click）；其余 → `true`（拦截 → 点击 = 取消）
- **Canvas 层级**：Mask Canvas 位于 BattleField Canvas 之上、Hand Canvas 之下——不参与卡牌显示排序；卡牌由既有 IsOperating 锁/会话接管控制 raycastTarget（§5.10），穿透后自然落到 Mask
- **手牌会话中 Mask 的角色**：Mask **不参与决定合法卡能否被点**——合法卡在 Hand Canvas（Mask 之上），射线先命中卡牌，Mask 根本收不到这些点。Mask 仍负责**拦截手牌区域内的非法点击**：非法卡 raycastTarget 关闭 → 射线穿过手牌层落到 Mask → 手牌响应者放行查询**恒 false** → Mask 恒拦截 → 点击触发取消（穿透点必然不在任何合法卡上，无需反算验证）
- 视觉：全屏 Image，**半透明暗色（MVP 默认半透明暗色，alpha 可配置**——效果 2/3 的全体暗化需求，D6 修订）

### 5.7 响应系统（薄协调层）与视图自渲染（D14/D16/D18/D26/D27）

```csharp
/// <summary>选择会话的查询接口——由响应系统实现，TargetSelector 与 SelectionMask 查询用</summary>
public interface ISelectionResponder
{
    bool IsScreenPointOverValidTarget(Vector2 screenPoint, Camera eventCamera);
    IReadOnlyList<ITarget> ExpandSelection(int entityId);  // 区域模式展开锚点→节点组；普通模式返回单元素
}

/// <summary>视图层接收会话上下文的入口（v3.0 替代 SetHighlight）。视图自行据上下文渲染全部视觉效果。</summary>
public interface ITargetView
{
    void SetTargetingContext(TargetingSessionContext context);  // null = 退出会话，恢复基础视觉
}
```

#### 视图自渲染总则（D27）

- 视图（NodeView/CoreView/CardView）经 EnterTargetMode(context) 拿到上下文引用后，**自行推导并渲染**视觉：每帧（或变更时）读 `Context.FocusedId / SelectedIds / ValidIds` 推导自身状态，按既有优先级链渲染（Focused > Selected > Valid > GroupOutline > 基础色）。**合法区域标出、悬停反馈、选中态更新全部由视图执行**——Responder 不计算视觉状态、不应用到视图
- **ValidIds 恒为可点击集**（两模式均填充，用于悬停/点击校验）；仅 **Dim 模式渲染 Valid 视觉**——Arrow 模式无 Valid 高亮（D26）
- **悬停按模式分支**（D16 修订）：Arrow 模式（无 Mask）视图用自身指针事件写 `Context.FocusedId`（仅当自己在 ValidIds 内）；Dim 模式由响应者轮询写 FocusedId
- 扫视区域预览（Arrow + Grid2x2）：BattleFieldView 读 `Context.FocusedId` 作锚点 → `BoardGeometry.GetArea` → 区域节点 `ShowGroupOutline(true)`（复用现有机制），旧区域清除

#### BattleFieldTargetingResponder（薄协调层，挂战场场景）

`MonoBehaviour`，并列挂于场景（如 BattleFieldView 同 GO），`[SerializeField]` 持 BattleFieldView 单向引用。OnEnable 注册 `AnyNode/SelfCore/AnyCore` + 订阅 2 个 Targeting 事件；OnDisable 反注册。

| 会话职责 | 细节 |
|---------|------|
| SessionStarted | `TargetResolver.Resolve` 得合法集 → 写 `Context.ValidIds` → `BattleFieldView.EnterTargetMode(context)`（视图层把上下文分发给 NodeView/CoreView，**自行渲染**）；Node 会话 → 全部 CoreView raycastTarget 关（防吞节点点击）；Core 会话 → 节点 raycastTarget 关 + 合法 CoreView 开 |
| 悬停轮询（Update，**仅 Dim 模式**） | `ScreenPointGridMapper.TryMapToCell`（O(1) 反算）→ 命中合法实体 → 写 `Context.FocusedId`；无命中 → -1。**跳过已选实体**。Arrow 模式无此职责（视图指针事件自管，D26）。轮询不受 Mask 拦截影响，杜绝悬停残留 |
| SessionEnded | `BattleFieldView.ExitTargetMode()` + 清 Context.ValidIds + 停轮询 + 恢复会话期间改动的 raycastTarget |
| IsScreenPointOverValidTarget | 反算 → 节点/CoreView 在合法集内？ |
| ExpandSelection | AreaShape → `BoardGeometry.GetArea`；普通 → 单元素（Core 会话按 CoreId 取对应 CoreInfo） |

#### HandTargetingResponder（薄协调层，挂手牌侧）

`MonoBehaviour`，持 HandView 引用。OnEnable 注册 `CardInHand` + 订阅事件；OnDisable 反注册。CardInHand 会话恒为 Dim 模式（D26）。

| 会话职责 | 细节 |
|---------|------|
| SessionStarted | `TargetResolver.Resolve` 过滤手牌（花色/排除约束）→ 写 `Context.ValidIds` → `HandView.EnterTargetMode(context)`（CardView 自行渲染 Valid 描边）；合法 CardView 开 raycastTarget、非合法卡关（卡牌在 Hand Canvas 位于 Mask 之上，必须显式控制） |
| 悬停标志读取（Update，会话期间） | 每帧遍历合法卡读 `IsPointerOver` 标志（卡牌自身指针事件写入，与 FSM Hover 动画同源，互不冲突）→ 写 `Context.FocusedId`；跳过已选 |
| SessionEnded | `HandView.ExitTargetMode()` + 清 Context.ValidIds + 手牌 raycastTarget 全部恢复 true——此后由 CardViewController 防穿透锁逻辑重新接管（§5.10） |
| IsScreenPointOverValidTarget | 恒 `false`（合法卡在 Hand Canvas 位于 Mask 之上，射线先命中卡牌，落到 Mask 的点必在非法区 → 拦截 → 取消；按统一契约实现） |
| ExpandSelection | 返回该卡单元素列表 |

### 5.8 Core 组件化（D15）

Core 从"节点内 int/数据"扩写为**有组件的 UIGO**：

```
CoreInfo（纯 C# 数据，保留现有类名）          CoreView（MonoBehaviour，UIGO）
  CoreId / OwnerPlayerId / IsReal              [Image] 核心图标（真实/假核心不同表现）
  （存放位置不变：NodeModel.Cores 列表）        [可选] 高亮边框 / 光晕
                                              IPointerClick → TargetSelector 上报（Core 会话为 Arrow 模式：悬停由自身指针事件写 FocusedId，D26）
                                              ITargetView.SetTargetingContext（读上下文自渲染 Valid/Focused/Selected，D27）
```

- **可见规则**：仅己方核心（真实 + 假）创建 CoreView——敌方核心隐藏（battleship 规则），被摧毁时由节点叠层显示骷髅（现有机制）
- **创建/回收时机**（**BattleFieldView 管理**——常态战斗视觉，与选择会话无关）：PlaceCore（开局部署/地雷/照明弹放置假核心）→ 实例化 CoreView 挂到节点下；MoveCore（烟雾结算）→ 重挂到目标节点；核心被摧毁 → 销毁 CoreView
- **EntityId** = CoreInfo.CoreId（分段 30-49）
- **烟雾第一步**：TargetType.SelfCore → TargetResolver 从 BattleFieldModel 取己方**真实**核心（假核心 MVP 不可移动，未来可扩展）→ 对应 CoreView 进入可选状态（Arrow 模式：悬停反馈确认，无 Valid 高亮，D26）
- 核心数量小（3 真 + 少量假），无需对象池，直接实例化/销毁

### 5.9 最小异步骨架 + 编排（D9/D11）

**TargetSelector 不做多步**。多步由出牌编排层（CardPlayer）串联：

```csharp
// 最小异步骨架：一次原子选择会话的协程等待封装
public sealed class TargetingRequest
{
    public ITargetSource Source;
    public Transform ArrowOrigin;
    public TargetResult Result { get; private set; }
    public bool Cancelled { get; private set; }

    public IEnumerator Wait()
    {
        TargetSelector.Instance.BeginTargeting(Source, ArrowOrigin,
            r => Result = r, () => Cancelled = true);
        while (Result == null && !Cancelled) yield return null;
    }
}
```

**CardPlayer 编排（协程）**——出牌流程骨架：

```
PlayCardRoutine(card):
  ① 代价选择步骤（若 CostSpec 需弃牌）：
     TargetingRequest(CardInHand, Constraint: 花色要求 + 排除出牌卡) → 选中要弃的牌
  ② 战场目标步骤（按卡牌效果定义，可多步）：
     瞄准 = [探查节点] → Debug 结算探查 → [攻击节点] → Debug 结算攻击
     烟雾 = [SelfCore 选己方真实核心] → [AnyNode + 邻接约束(闭包捕获①的核心位置)] → Debug 结算移动
     急袭 = [AnyNode × 2 多选] → Debug 结算
     扫视 = [AnyNode + Grid2x2 区域] → Debug 结算
     地雷/照明弹/子弹 = [AnyNode × 1] → Debug 结算
     Random（盲击/探风）= 无选择会话：TargetResolver.Resolve + RandomManager 随机抽取
  ③ 任一步骤取消 → 整牌取消：驱动 CardView.NotifyCancelled()，卡回手牌
  ④ 全部步骤完成 → 驱动 CardView.NotifyUsed()，结算效果（Debug 级）
```

- 效果结算本阶段为 **Debug 级**（日志输出目标/效果描述），真实效果由未来效果引擎接入
- Random 随机选择经 RandomManager 新增流 `CardTarget`（遵循随机系统设计：种子 + 计数、SL 重放，参考 random-manager-system.md）
- `All` 模式留接口不实现（初始牌组无 AOE 卡）

### 5.10 周边修正

- **ChoosingState**：不再调用 `TargetSelector.ShowArrow/HideArrow`。OnEnter：`Owner.SetChoosing()` + 发布 `EnterTargetMode{CardId}`（EventBus）；OnExit：`Owner.ClearChoosing()` + 发布 `ExitTargetMode`。箭头职责归 TargetSelector（**仅 Arrow 模式** BeginTargeting 时 ShowArrow，Finish/Cancel 时 HideArrow，D26）
- **CardViewController**：移除 OnConfirmed/OnCancelled 全局订阅；`OnPointerClick` 加分支——`TargetSelector.Instance.IsSelecting` 时上报 `OnTargetClicked`（选代价牌），不触发出牌 FSM 转换；`Update()` 防穿透逻辑加分支——IsSelecting 时跳过 IsOperating 锁（不再覆盖响应者的 raycastTarget 设置，会话结束后锁逻辑自动恢复接管）；手牌会话期间持上下文引用（经 HandView 分发），Update 内推导并驱动 CardView 渲染 Valid（描边）/Focused（描边+辉光）/Selected（描边+灰化）——复用现有材质特效（D24/D27）
- **NodeView**：`OnPointerClick` 加会话守卫——会话期间仅上报 `OnTargetClicked`，不再发布 `NodeClickedEvent`（防止选择误触标记系统）；`OnPointerEnter/Exit` 的 TargetSelector 上报移除，改为 **Arrow 模式自管悬停**——自己写 `Context.FocusedId` 并自渲染（Dim 模式忽略指针悬停，由响应者轮询统一，D16 修订）；高亮渲染改为**读会话上下文自推导**（Focused > Selected > Valid > GroupOutline > 基础色，HighlightState 仅视图内部使用）；OnEnable/OnDisable 的 RegisterView 移除（无注册表）
- **BackgroundClickHandler**：**删除**——职责由 SelectionMask 承担
- 点已选目标取消选择、右键取消（D28：TargetSelector 轮询）、Dim 模式 Mask 点击取消，同 D7

---

## 6. 完整交互流程（示例：瞄准）

```
玩家点击"瞄准"
  → CardView FSM: Hover → Choosing（SelectionMode.Targeted）
  → ChoosingState.OnEnter: SetChoosing + EventBus.EnterTargetMode{CardId}
  → CardPlayer: 查 CardView 引用 + CardModel → 启动 PlayCardRoutine 协程
      ① 代价选择步骤: TargetingRequest(CardInHand, 弃2张任意色)
          → TargetSelector.BeginTargeting：注册表查 HandTargetingResponder；模式判定 → **Dim**（CardInHand）
          → 广播 SessionStarted{Context} → HandTargetingResponder 写 Context.ValidIds → HandView.EnterTargetMode
          → Mask 激活（半透明暗化，战场被拦截）；合法手牌读上下文自渲染 Valid 描边
          → 玩家点选 2 张手牌 → TargetSelector 写 Context.SelectedIds → 点满自动确认 → 回调
      ② 探查步骤: TargetingRequest(AnyNode×1, arrowOrigin=卡牌)
          → 模式判定 → **Arrow**：无 Mask、无暗化；ShowArrow(卡牌)
          → 箭头跟随鼠标；悬停合法节点 → NodeView 指针事件写 FocusedId → 自渲染 Focused
          → 点击合法节点 → 立即确认 → 回调 → Debug 结算探查 A
          → 点击非法区域/摧毁节点 → **无操作**（会话继续，D28）
      ③ 攻击步骤: 同② → Debug 结算攻击 B
      ④ 驱动 CardView.NotifyUsed() → 打出动画 → CardManager 移除代价牌+出牌
取消（任一步骤）:
  右键任意处 → TargetSelector 轮询检测（D28）→ Cancel()
      → 广播 SessionEnded（响应者 ExitTargetMode、视图清上下文停渲染）→ onCancelled 回调 → 协程中止 → NotifyCancelled()
  Dim 步骤额外：Mask 空白处点击 → SelectionMask.OnPointerClick → Cancel() → 同上
```

---

## 7. 涉及文件清单

### 新增

| 文件 | 内容 |
|------|------|
| `Assets/Scripts/Gameplay/Target/SelectionMask.cs` | 自定义射线放行全屏 Image |
| `Assets/Scripts/Gameplay/Target/ISelectionResponder.cs` | 响应系统查询接口 |
| `Assets/Scripts/Gameplay/Target/TargetResolver.cs` | 纯 C# 合法性解析（取代 TargetingFilter） |
| `Assets/Scripts/Gameplay/Target/TargetConstraint.cs` | 纯数据约束（邻接/花色/排除，取代 ITargetFilter） |
| `Assets/Scripts/Gameplay/Target/AreaShape.cs` | 区域形状枚举 |
| `Assets/Scripts/Gameplay/BattleField/ScreenPointGridMapper.cs` | 网格坐标反算（O(1)） |
| `Assets/Scripts/Gameplay/BattleField/BattleFieldTargetingResponder.cs` | 战场选择响应组件（D18） |
| `Assets/Scripts/Gameplay/Hand/HandTargetingResponder.cs` | 手牌选择响应组件（D18） |
| `Assets/Scripts/Gameplay/Card/TargetingRequest.cs` | 原子会话协程等待封装（异步骨架） |
| `Assets/Scripts/Gameplay/Target/CardTargetSource.cs` | CardModel.AsTargetSource 实现类（含 AreaShape/Constraint） |
| `Assets/Scripts/Gameplay/BattleField/Core/CoreView.cs` | 核心 UIGO：图标 + 点击上报 + SetTargetingContext 自渲染 |
| `Assets/Scripts/Gameplay/Target/TargetingSessionContext.cs` | 会话上下文（纯数据：Mode/ValidIds/SelectedIds/FocusedId） |

### 修改

| 文件 | 变更 |
|------|------|
| `TargetSelector.cs` | 重写为指挥中心：继承 SceneSingleton&lt;TargetSelector&gt;（using Managers，移除自写 Instance/Awake）、显示模式判定（D26）、会话上下文创建与维护、响应者注册表（无视图引用）、回调 API、事件广播（SessionStarted{Context}/SessionEnded，无 SelectionChanged）、Mask（仅 Dim）/箭头（仅 Arrow）管理、右键取消轮询（D28）、非法点击无操作、Finish 顺序约定；移除注册表/合法性计算/全局事件/悬停上报 |
| `TargetType.cs` | HighlightState 加 Selected 并降为视图内部词汇（D27）；新增 TargetingMode 枚举（D26）；移除 EnemyNode/FriendlyNode/CardOnField |
| `ITarget.cs` | 精简为仅 EntityId |
| `ITargetSource.cs` | 加 AreaShape、Constraint；移除 ExtraFilters |
| `ITargetView.cs` | `SetHighlight` → `SetTargetingContext(TargetingSessionContext)`（视图自渲染，D27；SelectionRect 不再需要，查询走 ISelectionResponder） |
| `TargetingFilter.cs` / `ITargetFilter.cs` / `TargetEqualityComparer.cs` | **删除**（由 TargetResolver / TargetConstraint 取代） |
| `BackgroundClickHandler.cs` | **删除**（职责由 SelectionMask 承担） |
| `NodeModel.cs` | 移除 ITarget 能力实现（仅剩 EntityId）；IsStealth 映射删除 |
| `NodeView.cs` | 高亮渲染改为读会话上下文自推导（Focused > Selected > Valid > GroupOutline > 基础色）；Arrow 模式指针事件自管悬停（写 FocusedId）；OnPointerClick 加会话守卫（会话期间仅上报选择、不发布 NodeClickedEvent）；移除 OnPointerEnter/Exit 上报与 RegisterView |
| `CoreInfo`（所在文件） | 实现 ITarget（EntityId = CoreId），纯身份 |
| `BattleFieldView.cs` | 新增 EnterTargetMode/ExitTargetMode（上下文分发到 NodeView/CoreView）+ 扫视区域预览（读 FocusedId → GetArea → ShowGroupOutline）+ CoreView 创建/移动/销毁生命周期管理（§5.8）+ 暴露 NodeViews/CoreViews 访问；选择会话逻辑不进此类（D18） |
| `HandView.cs` | 新增 EnterTargetMode/ExitTargetMode（上下文分发到 CardView）；暴露手牌 CardView 列表访问给 HandTargetingResponder（raycastTarget 接管用）；布局公式保留原位不迁移（HandLayout 已删除，v2.5） |
| `ChoosingState.cs` | 移除 TargetSelector 直调，改发 EventBus 事件 |
| `CardViewController.cs` | 移除 OnConfirmed/OnCancelled 订阅；会话期间点击上报 TargetSelector；防穿透跳过逻辑；持上下文引用驱动 CardView 自渲染（Valid 描边/Focused 描边+辉光/Selected 描边+灰化，复用现有材质特效，D24/D27） |
| `CardModel.cs` | 加 InstanceId（int）；实现 ITarget（EntityId = InstanceId） |
| `CardDataSo.cs` | 加 AreaShape 字段 |
| `CardPlayer.cs` | 协程编排（代价→目标步骤→结算→动画驱动）、Random 分支、EnterTargetMode/ExitTargetMode 订阅 |
| `Events.cs` | 新增 2 个 Targeting 事件（SessionStarted{Context}/SessionEnded）+ EnterTargetMode/ExitTargetMode（若缺）；不新增 SelectionChanged |
| `CardManager.cs` | 卡牌实例分配 InstanceId（分段 100+） |
| `BoardGeometry.cs` | 新增 `GetArea(anchorId, AreaShape)`（2×2 边缘收缩） |
| `RandomManager`（相关） | 新增 `CardTarget` 随机流 |

---

## 8. 实施步骤

1. **协议层**：ITarget/ITargetSource/TargetConstraint/AreaShape/TargetType 改造 + 新增 TargetingMode 枚举与 TargetingSessionContext；ITargetView 改 SetTargetingContext；删除 ITargetFilter/TargetingFilter/TargetEqualityComparer；NodeModel/CoreInfo/CardModel 身份实现
2. **解析层 + 坐标工具层**：TargetResolver + BoardGeometry.GetArea；ScreenPointGridMapper（纯 C# 优先，无 Unity 视图依赖）
3. **TargetSelector 重写**：响应者注册表、显示模式判定（D26）、会话上下文创建与维护、回调 API、事件广播（无 SelectionChanged）、Mask（仅 Dim）/箭头（仅 Arrow）管理、右键取消轮询（D28）、非法点击无操作、Finish 顺序约定、查询转发
4. **SelectionMask + ISelectionResponder**：全屏放行 Image（半透明暗色默认，仅 Dim 激活）
5. **响应组件**：BattleFieldTargetingResponder / HandTargetingResponder（薄协调层：合法集写上下文、Dim 悬停轮询写 FocusedId / 手牌读 IsPointerOver、Enter/ExitTargetMode、raycastTarget 接管、自注册——**无渲染代码**）
6. **视图自渲染**：NodeView/CoreView/CardView 读上下文自推导渲染 + Arrow 模式指针事件自管悬停；BattleFieldView/HandView 的 Enter/ExitTargetMode 上下文分发；扫视区域预览（读 FocusedId → GetArea → ShowGroupOutline）
7. **Core 组件化**：CoreView 创建；BattleFieldView 核心视图生命周期管理
8. **周边修正**：ChoosingState、CardViewController（会话点击语义 + 防穿透跳过 + 上下文自渲染）、NodeView 高亮链与会话守卫、CardDataSo/CardModel、Events.cs、BackgroundClickHandler 删除
9. **异步骨架 + CardPlayer 编排**：TargetingRequest、代价选择、多步编排、Random 分支（RandomManager.CardTarget 流）、Debug 结算
10. **Editor 接线步骤**（用户手动完成，不直接改 .unity/.prefab）：
   - 制作 **TargetingService 预制体**：TargetSelector（根）+ SelectionMask 全屏 Canvas（子物体）+ Arrow 引用。Mask Canvas sortingOrder 置于 BattleField Canvas 与 Hand Canvas 之间（战斗外场景按"目标层之上、其余之下"调整）；Mask 默认 alpha 配置为半透明暗色（D6 修订）
   - 场景挂载 **BattleFieldTargetingResponder**（接线 BattleFieldView 引用）与 **HandTargetingResponder**（接线 HandView 引用）
   - CoreView Prefab 制作（图标 Image + 高亮元素），BattleFieldView 挂载 CoreView Prefab 引用
   - 删除场景中 BackgroundClickHandler 对象
11. **文档同步**：实现完成后更新 `Docs/architecture/card/card-play-targeting-design.md` 至 v3.0（本计划确认的设计写入权威规格）；本计划归档至 `Docs/plan/archive/`

---

## 9. 验收标准

- [ ] 打出单目标牌（子弹/地雷）：**无暗化、无 Valid 高亮**；箭头从卡牌（原位）指向鼠标；悬停合法节点有反馈；点击确认，卡牌播放打出动画
- [ ] 打出急袭（2 目标）：**全体暗化（Mask 半透明）+ 合法节点高亮**；点选 2 节点，已选节点呈 Selected 视觉，点满自动确认；已选可再点取消
- [ ] 打出扫视：箭头跟随鼠标，悬停时 2×2 区域跟随预览（含边缘收缩），点击确认返回 4 节点
- [ ] 打出瞄准：两步点选（探查→攻击），每步 Arrow 模式；任一步右键任意处取消 = 整牌回手牌
- [ ] 打出烟雾：第一步仅己方真实核心（CoreView）可选（Arrow 悬停反馈），第二步仅相邻非摧毁节点可选
- [ ] 打出有代价牌：**Dim 模式**（暗化 + 高亮可选手牌，花色过滤 + 排除自身），再 Arrow 模式选战场目标
- [ ] Dim 模式：非合法区域点击被 Mask 拦截 → 取消；合法目标正常 hover/click
- [ ] **Arrow 模式：点击非法区域（摧毁节点/空白）= 无操作不取消；右键任意处取消**
- [ ] 盲击/探风：TargetResolver + RandomManager 随机选目标直接结算（日志可见）
- [ ] ChoosingState 不直接调用 TargetSelector；CardView 不再全局订阅 TargetSelector 事件
- [ ] TargetSelector 无实体注册表、无合法性计算、无几何计算、无视图类引用（仅 SelectionMask/Arrow）、无渲染代码；ITarget 仅 EntityId
- [ ] **响应者不含渲染代码**：无 SetHighlight 调用；视图视觉全部由视图读会话上下文自行渲染（HighlightState 仅视图内部使用；SelectionChanged 事件不存在）
- [ ] 手牌会话期间：合法手牌可点、其余卡牌 raycastTarget 关闭；节点会话期间卡牌不可点（防穿透）
- [ ] **悬停按模式分支**：Arrow 模式视图指针事件自管（无 Mask，无残留问题）；Dim 模式响应者轮询 + 坐标反算（鼠标快速移出棋盘/Mask 拦截区域后无悬停残留）；扫视区域预览跟随鼠标
- [ ] **连续多步选择（瞄准两步）之间无残留**：第一步 SessionEnded 后视图清上下文、高亮/轮询完全停止，第二步 SessionStarted 重新激活；不出现悬停/高亮残留或双重轮询（Finish 顺序保证，§5.4）
- [ ] **战斗外可用**：TargetSelector 不依赖战场场景——移除场景中两个响应者后 TargetingService 仍可正常挂载运行（BeginTargeting 查无响应者 → 警告拒绝，不报错）

---

## 10. 变更日志

| 日期 | 变更 |
|------|------|
| 2026-08-21 | 初稿：设计决策 D1-D12，修改规格 v1 |
| 2026-08-21 | v2 重构（用户评审意见）：接口精简（ITarget 纯身份、能力下沉 TargetResolver、TargetConstraint 数据约束替代 ITargetFilter）、Core 组件化（CoreView UIGO）、职责分离（TargetSelector 指挥 + 事件广播、响应系统 + ISelectionResponder 查询接口）、D12 双注册被 D13/D14 取代 |
| 2026-08-21 | v2.1（补充意见 D16）：悬停由响应系统自驱动——选择阶段响应系统轮询鼠标位置映射到具体实体，不依赖 per-node 指针事件（Mask 会吞掉 OnPointerExit 造成悬停残留）；TargetSelector 移除 OnTargetHovered/Exited，事件集移除 TargetingHoverChanged |
| 2026-08-21 | v2.2 重组（用户评审意见）：文档重排为"架构总览前置 + 按模块组织"；新增 D17 响应者自注册（TargetSelector 移除视图序列化引用，场景无关化，Q1/Q2 结论写入 §3.4）；新增 D18 BattleFieldTargetingResponder/HandTargetingResponder 独立组件（防 BattleFieldView 四合一）；新增 D19 坐标反算（ScreenPointGridMapper O(1) + HandLayout 共享公式，替代逐实体 rect 命中测试）；修正 §5.6 手牌会话中 Mask 角色描述；§5.4 明确 Finish 顺序约定；验收标准新增多步无残留与战斗外可用 |
| 2026-08-21 | v2.3（用户评审意见）：新增 D20 类形态判定（§3.5 静态类 vs Singleton 对比表）——TargetResolver/BoardGeometry/ScreenPointGridMapper/HandLayout 维持静态（无状态纯函数、零接线、依赖显式）；TargetSelector 改为继承 SceneSingleton&lt;TargetSelector&gt;（与 CardManager 同族；会话不跨场景，Singleton&lt;T&gt; 的 DontDestroyOnLoad 会破坏 Mask 层级与场景引用） |
| 2026-08-23 | v2.5（用户评审意见）：手牌侧彻底移除坐标反算——§5.7 HandTargetingResponder 悬停改读卡牌 `IsPointerOver` 标志（与 FSM Hover 同源）、`IsScreenPointOverValidTarget` 恒 false；**HandLayout 类删除**（反算删除后正向布局公式只剩 HandView 单一消费者，共享无意义，公式留在 HandView 原位）；同步 §7 文件清单与 §8 实施步骤 |
| 2026-08-23 | v3.0（用户改进意见）：新增 **D26 显示模式**（Arrow/Dim 双模式 + 判定规则 `CardInHand 或 RequiredCount>1 → Dim，否则 Arrow`；战场选择采用方案二——单点 Arrow、多点 Dim，扫视归 Arrow+区域预览；箭头仅 Arrow 显示、Mask 仅 Dim 激活）；新增 **D27 视图自管视觉 + 薄协调层**（会话上下文 TargetingSessionContext 为唯一数据源；响应者仅算一次合法集写 ValidIds、Dim 悬停轮询写 FocusedId、受理查询——不含渲染代码；视图读上下文自行推导渲染全部视觉，合法集计算与标出分离；ITargetView 改为 SetTargetingContext；HighlightState 降为视图内部词汇）；新增 **D28 Arrow 模式交互**（无 Mask、非法点击无操作、右键任意处取消由 TargetSelector 轮询）；修订 D5（Mask 仅 Dim）、D6（MVP 默认半透明暗色）、D7（非法点击不取消）、D16（悬停按模式分支：Arrow 视图指针事件自管 / Dim 响应者轮询）；TargetingSelectionChanged 事件移除（上下文权威）；扫视区域预览移入 BattleFieldView（复用 ShowGroupOutline）；同步 §2/§3/§5/§6/§7/§8/§9 |
