---
title: 卡牌临时属性修改与 Buff 来源生命周期设计
status: reviewing
last_updated: 2026-10-26
last_published: null
related:
  - cost-system-architecture.md
  - card-play-action-step-design.md
  - card-manager-architecture.md
  - ../battle/buff-system-architecture.md
  - ../battle/card-effect-binding-architecture.md
  - ../battle/effect-system-architecture.md
  - ../player/player-controller-architecture.md
  - ../../gdd/core/02-core-rules.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/07-economy-growth-system.md
  - ../../plan/2026-10-26-card-modifier-implementation-prompt.md
---

# 卡牌临时属性修改与 Buff 来源生命周期设计

## 1. 文档状态与实现边界

本文已按 2026-10-26 与用户的后续讨论整体修订，替换本文件初稿中的替代架构。它记录当前实现约束和命名；2026-10-26 已完成本轮代码接入与独立验证，Unity 场景验收尚未完成。关联架构文档已同步，验证详情见实施记录。玩法条款用于明确接口行为，未修改或发布 GDD。

本轮目标：通过 Modifier 临时修改卡牌费用，保证卡面、高亮、可支付判断、候选、校验和最终支付一致。核心用例为“下一张牌 DiscardCount -1”及“下一张攻击牌弃牌费用归零”。

保留并调整现有 CardModel、CardPlayer、CostSystem、ActionContext、PaymentSession、ActionStep、TargetSelector、BuffManager、双 BuffResponder、IEffect 和 ActionQueue。优先纯 C# 服务，由现有持有者显式注入，不增加全局单例。

### 1.1 已确认的方向

- 使用 IModifier/StatModifier；未来效果参数可增加另一种 IModifier，但本轮不实现。
- 使用 OnAdd → AddModifierPayload → AddModifierAction → CardModifierManager 登记，不增加 Passives 配置。
- 规则与 BuffRuntime 唯一实例 ID 关联；合并先于 OnAdd，所有清理经过同一个出口。
- 两个 BuffResponder 共同约束生命周期；配置 Count<=0 为无限，任一有限响应器耗尽移除整个 Buff。
- CardPlayer 发起并协调出牌，CostSystem 负责支付判断与消耗，不增加 PlayCoordinator。
- ResolvedCost 只归 ActionContext 所有，在开始出牌时构建一次；手牌预览不得创建它。
- 删除独立 CardCostSnapshot；采用来源直接记录在现有 ActionContext。
- EffectBuildContext 缩为 EffectSourceContext，只有来源信息，目标继续独立传入 Build。
- “免弃牌费用”只使最终 DiscardCount=0；HP 仍按 HpCost 支付，不添加独立 FreePlayDefinition。
- CardType 只使用现有 Attack、Skill、Power，不增加其他卡牌种类。

### 1.2 不扩展的范围

不实现 IEffect 参数修改、CostSuitModifier、CardModel 子类、ModifierOperation.Set、完整 CardRuntime/ResolvedCardModel、独立 Uses/Lifetime 模型、通用条件表达式、独立玩家资源注册框架或视觉重设计。

初稿提出的四位小数/BigInteger、强制支付后保留 1 HP、随机效果全面延迟重构均不作为本轮新增要求。数值继续使用原方案的 float 配置，实施时集中处理数值边界，不另起数值框架。

## 2. 数据流与职责

```text
卡牌 AddBuffPayload
  → AddBuffAction
  → BuffManager 先合并或挂载最终 BuffRuntime
  → 新实例的 OnAdd
  → AddModifierPayload.Build(selectedIds, EffectSourceContext)
  → AddModifierAction（来源有效性检查）
  → CardModifierManager.RegisterBatch

手牌预览：适用规则 → CardResolver 查询数值 → CostSystem 判断 → 更新 UI
出牌流程：创建 ActionContext → 计算并创建其 ResolvedCost → 选择 → 校验 → 提交
Buff 移除：标记来源失效 → 清理来源全部规则 → 移除响应登记与容器 → 通知刷新
```

| 模块 | 职责 | 不负责 |
|---|---|---|
| CardDataSo / CostData | 序列化模板费用和效果配置 | 运行时临时修改 |
| CardModel | 实例身份、基础属性、原始花色槽、独立效果副本 | 合并临时规则、存放效果的所有参数 |
| IModifier / StatModifier | 可复制的修改描述：属性、操作、数值 | 改写模型、管理寿命 |
| CardModifierManager | 登记、去重、筛选、查询、移除、来源元数据 | 属性计算、倒计时、扣 Buff 次数 |
| CardResolver | 最终属性计算、供预览及出牌共用 | 消耗资源、创建全局快照缓存 |
| BuffManager | 来源实例、合并、响应、移除、次数 | 计算最终费用 |
| CostSystem | 可支付、候选、最终校验、支付准备与执行 | 拥有第二套手牌/HP、决定卡牌效果 |
| CardPlayer | 编排选择、协调支付/出牌/次数的提交 | 实现花色匹配、在动画回调里决定出牌 |
| CardManager / 现有玩家资源持有者 | 实际卡牌区域与 HP 状态 | Modifier 计算 |
| HandView / Controller / View | 获取同一计算规则的结果并显示 | 独立实现费用公式 |

## 3. 卡牌实例、Modifier 与范围

### 3.1 基础属性和效果参数分开

CardModel 从 CostData 初始化基础 DiscardCount、HpCost 与原始 RequiredSuits 的独立副本；通过 GetBaseStat(CardStatType) 只读访问。当前可用两个私有数值字段与 switch 实现，不强制字典，也不新增基础费用包装类。

CardModel.Effects 继续持有每条 IEffect 的独立运行时副本。打击次数、扫描参数等保留在对应效果内，不提升到 CardModel 字段；未来 EffectParameterModifier 需要定位具体效果和参数，由对应解析器计算，不能覆盖其基础配置。本轮不创建该未来类型。

核查旧 BaseCost/Cost/CostGemOrder 所有引用。保留必要的资产序列化兼容，但运行时支付只能使用实例基础属性经解析后的值。不得让模板 Cost、实例基础值各自成为可写事实源。

### 3.2 Modifier 定义

```csharp
interface IModifier
{
    IModifier Clone();
}

enum CardStatType { DiscardCount, HpCost }
enum ModifierOperation { Add, Mul }

// [Serializable] + AddTypeMenu；由项目已有多态 Inspector 配置。
StatModifier : IModifier
    CardStatType StatType
    ModifierOperation Operation
    float Value
```

不增加 Apply(CardModel)。IModifier 是配置统一入口，不要求每类规则直接修改模型。AddModifierPayload 使用 `[SerializeReference, SubclassSelector] List<IModifier>`；Clone 深拷贝列表和可变配置，不能共享可变实例。

范围使用 CardModifierScope：指定玩家全部卡牌、指定玩家某 CardType、指定卡牌实例。以 ForPlayer/ForCardType/ForCard 创建，以 Matches 查询。运行时卡牌 ID 必须来自显式授予上下文；资产不填运行时 ID。需要具体卡牌但未提供时拒绝登记，不猜当前操作卡。暂不建立条件表达式树。

### 3.3 统一数值规则

```text
最终数值 = ceil(max(0, (基础值 + 所有 Add 之和) × 所有 Mul 的乘积))
```

Add 初始值 0，Mul 初始值 1；Mul 0.5 减半，Mul 0 归零；负 Add 允许，负/NaN/无穷 Mul 不允许，非有限 Add 不允许。累加连乘后统一取整，不能每条规则先取整。集中验证最终可表示范围与中间异常，不能溢出变负或把无效输入当成免费；合法零倍率必须得到零。实现选择合适的中间精度并覆盖取整边界，不改变配置为四位定点数。

## 4. ResolvedCost 只存在于出牌上下文

### 4.1 所有权和构建时机

ResolvedCost 是一次出牌的费用快照，不是通用查询返回对象。

- 仅在开始有效出牌流程、创建 ActionContext 时构建一次，由 ActionContext.InitializeCost 收口。
- 不提供 public 构造器/工厂；业务代码唯一创建点位于 ActionContext 初始化。若使用程序集内构造，代码审查与检索必须确认只有该调用点，不能声称 internal 自动限制到单个类型。
- CardModel、模板、视图、Buff 和 ModifierManager 不持有 ResolvedCost；不建立全局/手牌缓存。
- PaymentSession、选择步骤、CostSystem 通过同一个 ActionContext 读取，不各自创建或替换快照。
- 提交前只重新查询当前数值与来源进行比较，不重建 ResolvedCost；影响支付的变化导致取消重选。
- 成功/取消后随 ActionContext 结束生命周期，池化视图不保留引用。

ResolvedCost 仅含最终 DiscardCount、HpCost 和原始花色要求的独立只读副本。可派生 RequiredMatchCount=min(N,M)、AnyCount=max(0,N-M)、IsSuitChoice=(0<N<M)。不返回可强转后修改内部数组的集合。

### 4.2 ActionContext 增量

```text
ActionContext
  PlayedCard、Payment、Player、StepResults       现有
  ResolvedCost                                新增，只读初始化
  UsedModifierSourceIds                       新增，本次采用的来源去重集合
```

来源集合在快照初始化时确定，提交前不能静默换成其他来源。它表示本次采用的来源，即使减费前已是零，仍可能采用并消耗“下一张牌”来源。持续来源和一次性来源均可记录，但只有响应条件匹配的 Responder 才扣次数。

### 4.3 预览不创建快照

HandView 在 Buff/手牌/资源等变化时查询适用规则，CardResolver.GetFinalStat 分别返回最终数值；必要时内部合并一次遍历。CostSystem 的预览入口接受这些数值、原始只读花色槽和真实资源，通过共享算法判断。不得为了高亮创建临时 ActionContext，也不得创建临时 ResolvedCost。

CardView.RenderCost 接收显示所需的数值与花色槽；CardViewController.ApplyCostPresentation 转发预览结果。此前表格中的 ApplyResolvedCost 名称据此取消，避免让视图持有出牌快照。

## 5. 来源登记、去重与等价一次性规则

ModifierRegistration 至少含 ModifierId、SourceId、OwnerPlayerId（受影响玩家）、Scope、复制后的 Modifier、RegistrationKey 和 Sequence。去重键为 `(SourceId, OnAddEffectIndex, ModifierIndex)`，不以数值相同作为登记去重条件。

RegisterBatch 在单个同步段内校验来源有效性、复制整批配置、校验全部条目、幂等登记，结束后发布一次变化通知。失败整批拒绝，不能只挂上半份。相同去重键重复执行不增加规则；相同键但不同配置视为错误，不悄悄覆盖。来源检查与实际写入之间不得 await/发布回调。

GetApplicableModifiers 无副作用，保留规则与来源只读元数据。对相同玩家、当前卡牌上规则描述等价的“一次性下一张牌”来源，选稳定获得/登记顺序最早的一份，不同时消耗多个等价资格。等价按该卡适用的完整规则组（属性、操作、数值）比较，不只比较最终费用；持续规则正常叠加，不因数值相同被去重。不同的非等价规则正常合成，本次实际采用的有限来源按 SourceId 各消耗至多一次。

来源的一次性消费属性来自 Buff 响应配置及外部登记元数据，不放入 StatModifier。GetApplicableModifiers 可以实现上述稳定选取，但不能扣次数或推进 Responder 的 Every 计数。

同模板合并增加剩余次数时仍只有同一份规则。例如下一张牌 -1 的 Buff 从剩余 1 次合并到 2 次，表示接下来两张各减 1，不是下一张减 2。

## 6. Buff 添加、合并与双 Responder

### 6.1 唯一实例与构建上下文

BuffRuntime.InstanceId 是唯一运行时来源 ID，不能用 BuffDataSo 引用代替；同 Run 内单调分配且不复用。不同 Run 的旧 Action 还必须通过所属管理器/取消令牌失效，不能只拿同样的数字去新管理器查询。

EffectSourceContext 只传来源：SourceId、OwnerPlayerId、CarrierPlayerId、EffectIndex。目标继续通过 `Build(selectedIds, sourceContext)` 独立传入。卡牌来源和 Buff 来源不能仅靠相同数字判断；本轮约定 SourceId 专指有效 Buff 来源，普通卡牌直接效果使用无 Buff 来源值，AddModifierPayload 遇无有效 Buff 来源拒绝。未来真正支持其他来源时再明确扩展，不猜测全局状态。

所有现有 IEffect.Build 调用方同步调整。AddBuffPayload 从上下文获取授予方，不再固定使用 LocalPlayerId。SpecificCardInstance 的绑定值作为 AddModifierPayload/Action 的显式运行时参数传递，缺失则拒绝，不把它误当成新增 SourceId。

### 6.2 AddBuff 的固定顺序

1. 校验定义和载体，按模板、载体、生命周期 Scope 及影响规则的运行时绑定值查找可合并实例；不同授予方是否合并保留现有内容政策，不能顺手改写，若规则依赖授予方则必须区分。
2. 可合并：给约定的有限寿命响应器增加 Remaining，遵守 MaxStack；保留旧 InstanceId、规则、Every 进度，不 Reset、不再 FireOnAdd。
3. 新实例：分配 ID，设置 Scope，加入有效实例集合并登记响应器，再 FireOnAdd。
4. OnAdd Action 无论队列是否立即驱动，都已经能查询到有效来源。它执行前仍须检查来源，因为可能排队期间被移除。
5. Buff 是否存在不再仅由“登记了非 OnAdd 事件”决定。持有持续 Modifier 的来源不能在 OnAdd 之后被误删；推荐显式配置无限 TickResponder。只有纯即时 OnAdd、无持续登记意图也无后续响应的旧定义，才按一次性效果处理。

OnAdd 明确为首次挂载一次。示例的 TriggerResponder.Count=0，避免这一侧成为有限耗尽条件；OnAdd 不通过广播反复执行。有限 OnAdd 若允许配置，则也遵守双 Responder 耗尽规则，不能承诺它挂载的 Modifier 长期存在。

### 6.3 Responder 语义

```text
IsUnlimited = 配置 Count <= 0
IsExhausted = 配置 Count > 0 && Remaining <= 0
```

Every>=1。TryRespond 先匹配事件和实际需要的条件，再推进 Every；不匹配不推进、不扣次数。有限且已经耗尽的响应器不得再次响应。两个响应器独立拥有计数进度，任意有限响应器耗尽后整个实例移除，同一事件同时耗尽只移除一次。

最后一次有效触发仍构建其即时效果，然后移除来源；已构建的抽牌等即时动作不因来源随后消失而取消。但延迟 AddModifierAction 依赖来源存活，来源失效必须拒绝登记，两者不能使用一条无差别存活检查政策。

现有代码以 Count<0 为无限、Count=0 为有限，需更新全部判断、Inspector 提示、叠加条件和数据检查；保留 Count<=0 的配置值作为无限标记，不能把运行时 Remaining=0 解释成无限。不再引入 Explicit/Legacy 两套运行时系统。

### 6.4 成功出牌响应

CardPlayed 的提交上下文必须保留出牌玩家、CardId、现有 CardType 及 UsedModifierSourceIds。BuffEventHandler 不得像当前实现一样只转发事件种类而丢掉载荷；对实际支持事件增加明确适配，不做任意反射条件框架。

“下一张牌”寿命响应必须同时满足：成功提交、玩家为载体、当前来源在 UsedModifierSourceIds 中；攻击限定再使用现有 CardType.Attack。一个来源的多条 Modifier 只调用一次该来源的计数响应。

BuffManager.ConsumeUsedSources 在统一提交内执行匹配响应并收集待移除实例；对外 CardPlayed 通知不再重复处理这份来源消费。持续时间、其他 TriggerResponder 等正常事件响应仍保留；提交路径若对同一响应器已处理，该次事件的后续分发必须跳过它，不能重新推进 Every。一次出牌的响应处理范围在提交前确定，避免提交中移除来源后又重复路由。

若实际采用的同一来源在此次 CardPlayed 也有合法 TriggerResponder，ConsumeUsedSources 必须在卸载前保存这次应执行的效果及来源快照，并协调两个响应器对同次事件各处理一次，再判断统一耗尽。不能先扣 Tick 并移除来源，导致最后一次 Trigger 效果丢失。保存的即时效果在提交后入队，后续通知不再次路由已处理的响应器；配置校验/准备失败不抽取随机目标或推进随机数。

## 7. 统一清理与排队安全

所有移除使用 RemoveBuffCore：标记来源无效 → RemoveBySource → 删除事件响应登记 → 从容器移除 → 完成后通知。顺序同步，中间不发可重入事件，不等待。重复调用幂等。

主动移除、任一次数耗尽、ClearScope、ClearAll、战斗/Run 结束均走该出口；批量清理先取实例列表，最后每个受影响玩家合并通知。来源先失效，使清理后到达的 Action 无法重新登记。

两种顺序都安全：Action 先登记则 RemoveBySource 清除；Buff 先移除则 Action 校验拒绝。不要通过仅清空容器绕过来源清理。

Run 级 BuffManager 与 CardModifierManager 生命周期对齐，Run Buff 跨场保留；Battle Scope 的来源按场清理。PlayerController 重复初始化必须复用同一 Run 容器，不能覆盖旧容器丢失规则来源。战斗退出取消出牌与队列，旧异步回调不访问新战斗。

## 8. CostSystem 支付规则与提交边界

### 8.1 统一花色算法

支付集合恰好 N 张、无重复、都在正确玩家手牌、不包含出牌自身。设原始要求槽数 M，重复颜色计为多个槽；原始槽不删除、不截取。

| 情况 | 一一匹配要求 |
|---|---|
| N=0 | 不弃牌、不执行花色约束；仍校验 HP |
| 0<N<M | 所有 N 张各匹配一个不同原始槽，允许任选槽 |
| N=M | 所有槽分别匹配不同支付牌 |
| N>M | 全部原始槽匹配后，余下 N-M 张任意 |

多色牌只能占一个槽；Silver 匹配沿用现有谓词。支付集合合法条件为最大一一匹配数 >=min(N,M)。小手牌可枚举包含已选牌的大小 N 集合并统一校验，不贪心截槽；候选必须仍可补全。预览、候选和最终校验共用算法核心，不能各写一套。

### 8.2 费用支付准备与执行

CostSystem 从静态纯判断器调整为显式注入 CardManager 和现有玩家资源访问能力的服务，内部匹配/计算仍无副作用。它不拥有第二套资源。

TryPreparePayment(ActionContext, ...) 完整检查当前费用与来源是否仍等同快照、支付牌数量/花色/归属/区域/HP，返回内部 PreparedPayment，不消耗资源。它只在本次提交调用栈使用，不跨 await 保留。

ApplyPayment 执行已准备的弃牌与 HP 消耗，不中途发布事件。零弃牌跳过消耗列表，不能调用旧 ConsumeCards 空列表失败分支。HP-only 不发起弃牌选择，但不能省略 HP 检查和扣除。

设计核查时真实 HP 尚未落地；本轮已在 RunManager 接入最小读写、初始化配置和变更刷新，不增加独立 HP 系统、不以 0/无限值伪造资源。HP 致死支付政策本轮未重新定义，不擅自新增“至少剩 1 HP”；按现有规则/GDD处理，完整 Run 结束流程仍未接入，不能把最小支付接入视为完整 Run 系统完成。

### 8.3 CardPlayer 协调提交

开始出牌时创建 ActionContext，在其中初始化 ResolvedCost 和 UsedModifierSourceIds；CardPlayAssembler/SelectCostStep/CostFilter/PaymentSession 共享它。费用 N=0 时无支付选牌步骤，其他目标步骤继续沿用。

提交前同时验证：出牌仍在合法手牌、当前允许行动、目标仍合法、所选来源仍有效、费用快照仍一致、支付集合与 HP 合法。来源消失时即使另一来源可提供同价减费也不静默替换。

准备成功后在同一同步段完成：CostSystem.ApplyPayment → CardManager.ApplyPlayedCard → BuffManager.ConsumeUsedSources。低层只能使用已验证引用，不允许正常业务失败，不 await、不发布事件、不执行动画回调；外部命令此时不可重入。失败必须在修改状态前拒绝，任何 TryPrepare 失败立即停止出牌。发布通知前已形成一致状态，避免扣了资源却未出牌或扣了次数却失败。

ActionQueue 增加同步提交收集能力（可用 BeginSubmission/EndSubmission + try/finally），收集期间不启动驱动；通知完成后先执行支付/出牌反应，再执行本卡效果。反应按产生顺序保序，同事件沿用 Buff Priority/Sequence。旧 Pause 不等价于此收集协议。预期的效果构建配置错误尽量在支付前发现；随机数不能在预览或失败准备时消耗。

动画只表现已提交出牌，不再在完成回调里调用 PlayCard/重复发布 CardPlayed。优先用现有视图保留/回收能力解耦，不预先新增动画框架。单一出牌进行中阻止重复提交；结束回合/换场取消未提交选择，结算中避免并发出牌。事件/队列异常需要 finally 释放门控，不自动重放已支付的出牌。

## 9. 示例配置

```text
下一张牌 DiscardCount -1
  TriggerResponder: OnAdd, Every=1, Count=0
  Effects: AddModifierPayload
    Scope: 载体玩家全部卡牌
    Modifiers: StatModifier(DiscardCount, Add, -1)
  TickResponder: 成功出牌, Every=1, Count=1
    条件: 本方出牌且本次采用的来源包含本实例
```

下一张攻击牌免弃牌费用：仅将范围改为 Attack、操作改为 Mul、值改为 0。两者都不自动免 HP。

同键重复获得、Remaining 由 1 加到 2，规则仍一份，接下来两张分别享受一次。取消/失败不减；零费牌按“下一张牌”字面也消费一次。若需要“有实际弃牌费用的下一张牌”，必须另行明确范围，不能隐藏筛选。

## 10. 视觉刷新与池化

CardView.RenderCost 接收数值/花色的显示参数，不读取 Buff、不创建 ResolvedCost。HandView 继续作为可打高亮统一写入者，CardViewController 转发显示。

Buff/Modifier 增删与耗尽、卡牌进入手牌、手牌/HP 资源、回合与交互状态变化触发 dirty；一帧合并一次刷新，不每帧创建规则/费用快照。出牌真正开始时实时查询，不能信赖延迟刷新的高亮。

完全零费显示 0c；DiscardCount=0 且 HP>0 显示 0c + X HP。N<M 明确显示“从这些花色中任选 N 个”，原始重复槽可见；超过现有宝石容量显示数量摘要/详情，不能截断规则。静态展示明确显示实例基础费用，战斗手牌显示有效费用。

视图 Reset 清模型、费用提示、选择与绑定；ActionContext 不存入视图池。订阅优先由 HandView 集中持有，销毁和回收正确解绑。

## 11. 最终命名清单

本轮用户未提出其他具体名称替换，沿用已讨论清单；删除 T10，T11 改为 EffectSourceContext。表中只列本轮需要的领域类型，未来效果修改器不提前创建。

### 11.1 新增类型

| 编号 | 名称 | 形态 | 职责 |
|---|---|---|---|
| T01 | IModifier | 接口 | Clone，多态配置入口 |
| T02 | StatModifier | 可序列化类 | 属性、操作、数值 |
| T03 | CardStatType | 枚举 | DiscardCount、HpCost |
| T04 | ModifierOperation | 枚举 | Add、Mul |
| T05 | CardModifierScope | 只读结构体 | 玩家、卡牌类型、实例范围 |
| T06 | ModifierRegistration | 只读记录类 | 来源、规则身份、范围、顺序和去重信息 |
| T07 | CardModifierManager | 纯 C# 服务 | 规则登记与查询清理 |
| T08 | CardResolver | 纯 C# 服务 | 属性数值计算，不创建 ResolvedCost |
| T09 | ResolvedCost | 只读类 | 仅归 ActionContext 的一次出牌费用 |
| T11 | EffectSourceContext | 只读结构体 | 效果来源上下文，不装载目标或费用 |
| T12 | AddModifierPayload | EffectPayload 子类 | Inspector Modifier 列表与 Action 构建 |
| T13 | AddModifierAction | GameAction 子类 | 有效来源的批量登记 |
| T14 | PreparedPayment | 内部数据类 | 已验证的同步支付计划 |

### 11.2 主要方法

| 所属类型 | 方法名 | 契约 |
|---|---|---|
| IModifier / StatModifier | Clone | 深拷贝可变配置 |
| CardModifierScope | ForPlayer / ForCardType / ForCard / Matches | 范围创建与匹配 |
| CardModifierManager | RegisterBatch | 全批验证、复制、来源检查、幂等登记 |
| CardModifierManager | RemoveModifier / RemoveBySource | 按规则/来源移除 |
| CardModifierManager | GetApplicableModifiers | 无副作用查询与等价一次性来源稳定选取 |
| CardResolver | GetFinalStat | 同一公式供预览、初始化与重校验调用 |
| ActionContext | InitializeCost | 唯一费用快照创建入口，同时记录采用来源 |
| AddModifierPayload | Build / Clone | 使用来源上下文构建、正确深拷贝 |
| AddModifierAction | Validate / ExecuteAsync | 来源检查与登记 |
| CardModel | GetBaseStat | 只读基础属性 |
| IEffect / EffectPayload | Build(selectedIds, sourceContext) | 目标与来源分开传入 |
| BuffManager | AddBuff / FireOnAdd | 合并优先、挂载后 OnAdd 一次 |
| BuffManager | IsSourceActive | 有效实例查询 |
| BuffManager | RemoveBuffCore | 全部移除路径的统一出口 |
| BuffManager | ConsumeUsedSources | 每个实际采用来源最多响应一次，不与事件重复扣 |
| BuffResponder | TryRespond | 条件→Every→有限次数；耗尽不再响应 |
| CostSystem | CanPlay / CanCompletePayment / ValidatePayment | 共用支付匹配；预览入口不要求 ResolvedCost |
| CostSystem | TryPreparePayment / ApplyPayment | 准备无副作用，执行在统一提交段 |
| CardPlayer | TryCommitPlay | 协调支付、出牌、来源响应和通知 |
| CardPlayAssembler | BuildSteps | 只读 ActionContext 中的费用决定支付步骤 |
| CardManager | ApplyConsumedCards / ApplyPlayedCard | internal、已验证、无中途通知的区域变更 |
| HandView | RefreshCardStates | 合并刷新费用与高亮 |
| CardViewController | ApplyCostPresentation | 转发数值/花色显示参数，不持有快照 |
| CardView | RenderCost | 纯渲染 |
| ActionQueue | BeginSubmission / EndSubmission | 同步收集并保序放行，结束必须 finally |

旧 ResolveCost（返回快照）、CreateCostSnapshot、ValidateCostSnapshot、ApplyResolvedCost 不再沿用。费用重校验通过查询数值、比较 ActionContext 与来源完成，可由 CostSystem 的准备方法封装，不新建另一类快照。

### 11.3 主要字段/属性

| 所属 | 名称 |
|---|---|
| StatModifier | StatType、Operation、Value |
| BuffRuntime | InstanceId |
| ModifierRegistration | ModifierId、SourceId、OwnerPlayerId、Scope、Modifier、RegistrationKey、Sequence |
| ActionContext | ResolvedCost、UsedModifierSourceIds |
| EffectSourceContext | SourceId、OwnerPlayerId、CarrierPlayerId、EffectIndex |
| BuffResponder | Count、Remaining、IsUnlimited、IsExhausted |

ID 与来源元数据保留在登记/上下文，不混进 StatModifier 或纯 ResolvedCost。

## 12. 实施顺序与验收

1. 核查代码与规范、HP 实际能力、现有资产响应计数；确定最小实施计划，保留已有修改。
2. 基础属性与 Modifier、来源上下文、登记去重/统一清理；修正 Buff 合并与双响应语义。
3. 统一费用计算与花色算法、无快照预览、ActionContext 唯一 ResolvedCost 初始化。
4. CostSystem 支付接入、CardPlayer 统一提交与失败停止、来源响应去重、通知/队列和动画解耦。
5. 手中牌动态显示、高亮、资源刷新和池化解绑；更新直接受影响的架构文档。

必要验证：Add/Mul 顺序、负加数/零/半倍率/取整边界；N 与 M 四种关系、重复/双色/银色一一匹配与精确数量；基础值不污染；合并不重挂；主动/耗尽/Scope/All/战斗/Run 清理；延迟 Action 来源失效；取消不扣、成功来源只扣一次、等价来源只用一份；零费也消耗；支付失败停止；真实 HP-only/混合支付；最后一次即时触发仍执行；预览无 ResolvedCost、构造点唯一；费用变化取消重选、显示与扣费一致、池复用无旧绑定。

不引入无关测试框架。检查现有可运行条件，完成有意义的核心逻辑验证；无法运行的 Unity 编译、场景接线、Play Mode、动画/UI 检查明确列出，不声称通过。本轮已实施，行为/编译证据和未运行的 Unity 检查见下节。

## 13. 2026-10-26 实现与验证

已按第11节命名接入：实例基础值与只读花色、Modifier 原子登记/来源筛选、Buff 挂载和合并/双响应/统一清理、ActionContext 单次费用初始化、统一花色匹配、真实 Run HP、CardPlayer 同步提交、收集队列与动画回收、无快照预览和静态基础费用摘要。

提交前会重新核查费用与来源，主动资源变化也会取消失效的未提交选择；TargetSelector 的结束过程增加重入保护。跨授予方合并保留旧政策，仅授予方影响规则时区分。旧 BaseCost/Cost/CostGemOrder 和 CostData.GetGemOrder/AnyCount 不再作为运行时费用入口，旧 `_baseCost` 字段仅保留序列化兼容。

验证与限制详见 [实施记录](../../plan/2026-10-26-card-modifier-implementation.md)：领域执行器链接真实实现，通过数值/登记/来源/支付/HP/队列行为检查；使用本机 Unity 引用程序集独立编译通过。运行中的 Unity 占用项目，批处理启动被拒绝，不能据此宣称 Editor 导入、Play Mode 或场景视觉已通过。完整 Run 结束流程、HP HUD 和内容资产接线仍不属于已完成范围；没有发布 GDD。
