---
title: 卡牌临时属性与 Buff 系统下一轮实现提示词
status: approved
last_updated: 2026-10-26
last_published: null
related:
  - ../architecture/card/card-cost-buff-design.md
  - 2026-10-26-card-cost-buff-design.md
---

# 下一轮代码实现提示词

以下正文可以直接复制到下一轮对话。它授权下一轮实现代码；本次仅保存提示词，不表示实现已经开始或完成。

---

请基于当前 Unity 项目实现卡牌临时属性修改系统，不停留在建议或设计讨论。项目路径：`/Users/touyijun/unity_proj/Cards`。

先读取 AGENTS.md、Docs/README.md 和 `Docs/architecture/card/card-cost-buff-design.md`。该文档是本轮对话收敛后的设计；其他关联架构文档描述旧现状，发生冲突时优先执行本提示词与该设计。先核查实际代码及用户已有修改，再制定简短计划并完成实现。不要重建已经被讨论撤回的架构，不自行扩大设计范围。

## 一、确定的结构与命名

新增领域类型采用设计稿第 11 节的名称：

- IModifier、StatModifier、CardStatType、ModifierOperation。
- CardModifierScope、ModifierRegistration、CardModifierManager、CardResolver。
- ResolvedCost、EffectSourceContext、AddModifierPayload、AddModifierAction、内部 PreparedPayment。

CardStatType 第一版只有 DiscardCount、HpCost；ModifierOperation 只有 Add、Mul。CardType 沿用现有 Attack、Skill、Power，不增加种类。

继续使用现有 CardModel、CardPlayer、CostSystem、ActionContext、PaymentSession、ActionStep、TargetSelector、BuffManager、双 BuffResponder、IEffect 和 ActionQueue。新服务优先纯 C#，通过现有持有者注入，不增加 MonoBehaviour 全局单例。

不新增 Passives、FreePlayDefinition、CardCostSnapshot、PlayQuote、CostResolution、PlayCoordinator、独立 Uses/Lifetime/Legacy 运行时模型，不实现 IEffect 参数修改、Set、花色修改、完整 CardRuntime，也不引入四位定点或 BigInteger 框架。

## 二、基础属性与计算

CardModel 从模板 CostData 初始化实例基础费用和原始花色要求的独立只读副本，通过 GetBaseStat 读取。具体打击次数等效果参数继续留在相应 IEffect 中，不提升到 CardModel。核查旧 BaseCost、Cost、CostGemOrder、AnyCount、GetGemOrder，保留必要序列化兼容，禁止多套运行时费用事实源。

StatModifier 是可序列化 IModifier，字段为 StatType、Operation、float Value，正确 Clone。AddModifierPayload 用现有 SerializeReference/SubclassSelector/AddTypeMenu 配置 List<IModifier>。Modifier 不包含 Apply(CardModel)，不覆盖基础值。

公式严格为 `(基础值 + Add合计) × Mul连乘`，最后统一向上取整且下限 0。Add 初值 0、Mul 初值 1；Mul 0.5 减半、Mul 0 归零；负 Add 允许，负/非有限 Mul 和非有限 Add 拒绝。检查溢出及取整边界，不把无效结果当成免费。

## 三、ResolvedCost 的硬性限制

ResolvedCost 仅由 ActionContext.InitializeCost 在开始出牌时构建一次，只存有效弃牌数量、HP 费用和原始花色槽只读副本。封闭对业务调用方的构造入口，检查所有创建调用点；它不归 CardModel、视图或 Manager 持有，不跨出牌缓存。

手牌预览与高亮只能调用 CardResolver 查询最终数值，不创建 ResolvedCost，也不创建临时 ActionContext。CardView.RenderCost、CardViewController.ApplyCostPresentation 接受数值/花色显示参数。

采用来源直接存到 ActionContext.UsedModifierSourceIds。支付步骤、PaymentSession、验证和消耗读取同一个 ActionContext.ResolvedCost。提交前重新查询并比较费用和已选来源；不重建/替换快照，不静默改支付或换减费来源。发生影响支付的变化就取消并要求重选。

## 四、登记、合并、清理

临时来源路径必须为：卡牌 AddBuffPayload → AddBuffAction → 创建/合并最终 BuffRuntime → 新实例 OnAdd → AddModifierPayload → AddModifierAction → CardModifierManager。

为真正挂载实例分配唯一 InstanceId。先确定合并结果，只有新挂载实例执行 OnAdd；合并仅增加约定 Remaining，不重挂规则、不 Reset 已有 Every 进度。挂载有效实例后才能调度 OnAdd，防队列立即执行时查不到来源。

EffectSourceContext 仅携带 SourceId、OwnerPlayerId、CarrierPlayerId、EffectIndex；目标继续由 Build(selectedIds, sourceContext) 独立传入。所有 Build 调用方同步更新，AddBuffPayload 不猜 LocalPlayerId。SourceId 在本轮专指 Buff 来源，普通卡牌直接效果不伪造有效 Buff ID。

ModifierRegistration 保存规则 ID、来源 ID、玩家、范围、规则副本、Sequence。RegistrationKey 使用来源+OnAdd效果位置+Modifier位置。RegisterBatch 来源检查、全部校验、复制和写入同步完成，同键重复执行幂等，失败不能留下半份规则。

所有移除经 RemoveBuffCore：先让来源失效，再 RemoveBySource，然后清响应登记/容器，最后通知。主动移除、任一响应器耗尽、ClearScope、ClearAll、Battle/Run 清理不能绕过。登记 Action 执行时检查来源仍有效，防迟到登记；普通已触发的最后一次抽牌等即时效果不因来源耗尽被取消。

## 五、双 Responder 与下一张牌

配置 Count<=0 表示无限；有限配置 Count>0 且运行时 Remaining<=0 才是耗尽。任一有限 Responder 耗尽移除整个 Buff。Every>=1，先匹配条件再推进门控，不匹配不能扣次数；耗尽不再次响应。更新所有旧 Count>=0 判断、叠加条件、提示和数据检查，不使用第二套新寿命系统。

核心配置：TriggerResponder=OnAdd/Every1/Count0；AddModifierPayload 登记载体全部卡牌 DiscardCount Add -1；TickResponder=成功出牌/Every1/Count1，且仅匹配本方成功提交并采用本实例来源。

结果：所有合格手牌共享一次机会；取消/非法/失败不消耗；成功提交仅扣一次；原本零费牌也算下一张。合并成两次是接下来两张各减1，不是下一张减2。

下一张攻击牌免弃牌费用只改范围为 Attack、数值规则为 DiscardCount Mul 0，不自动免 HP。

查询保留采用来源。等价一次性来源只选稳定顺序最早一份，持续规则正常叠加，不按“最终数值是否变化”决定是否使用。来源消费在统一提交内按来源去重；CardPlayed 后续通知不能再次扣同一响应器或推进同次 Every。保留事件必要载荷，不能只广播一个没有玩家/卡牌/来源信息的事件枚举。

同一采用来源若也有匹配本次 CardPlayed 的触发效果，必须在卸载前保存最后一次合法效果及来源快照，协调双响应器各处理一次后再判断移除；提交后执行保存的即时效果。不能先清理来源导致最后一次触发丢失，不能在后续通知中重放已处理响应器。

## 六、支付与统一提交

由 CardPlayer 请求，CostSystem 完成 CanPlay、CanCompletePayment、ValidatePayment、TryPreparePayment、ApplyPayment。CardManager 和现有玩家/Run资源持有者仍拥有真实数据，CostSystem 不持有另一套资源。PaymentSession 只保存选择，不自行调用公开 Commit 扣费。

花色规则：N=最终弃牌数，M=原始槽数，重复槽计入M。支付集合恰好N张，无重复、不含出牌卡、归属和区域正确。N=0 无花色约束；0<N<M 从原始槽任选N个一一匹配；N=M 全匹配；N>M 全匹配再加N-M张任意。双色/银色每张最多一槽，银色沿用现有谓词。候选必须可补全。各入口共用同一验证算法，不截取前N槽。

开始出牌按上下文快照决定支付步骤；零弃牌不走选牌但仍处理 HP。使用真实 HP 能力；尚缺读写/初始化时在现有边界做最小接入，不硬编码 HP=0、不忽略费用、不顺手引入新致死政策。缺失的必要接线或运行能力必须明确报告，不能声称完成。

修复支付失败后继续出牌。TryCommitPlay 提交前完成出牌、支付、目标、费用/来源全部校验；随后在同步无回调段依次完成支付、出牌区域变更、所用来源次数响应。准备失败无副作用，不得支付成功后才发现出牌失败。

状态完成后才通知。必要时给 ActionQueue 增加 BeginSubmission/EndSubmission 同步收集，期间不立即启动驱动；支付/出牌反应先于本卡效果并保持产生顺序，不用旧 Pause 冒充该协议。finally 清理门控与队列状态，避免重复提交和异常卡锁。动画不再负责提交领域状态；优先沿用已有视图能力解耦，不做视觉重设计。

## 七、UI、验证与交付

动态显示与高亮使用同一解析/支付算法；Modifier变化、耗尽、手牌进入/资源/HP/回合变化时合并刷新，不每帧创建快照。零弃牌且HP>0须显示HP，不标成全免费。N<M明确显示任选N个，重复花色不丢；池化正确解绑/清状态。

按项目实际条件验证：计算/归零/取整、N与M四种关系、重复/双色/银色、候选可补全、模板与基础值不污染、合并不重挂、全部清理路径、来源失效的迟到Action、取消不耗/成功只耗一次、零费也消费、支付失败停止、真实HP支付、显示与扣费一致，以及ResolvedCost只在ActionContext唯一入口创建。不得引入无关测试框架，无法运行的Unity检查明确列出。

新增文档只放 Docs/，创建前遵守 Docs/README.md。保留用户已有修改。实现完成后更新直接受影响的既有架构文档，说明修改、验证证据、未完成接线及限制；不要擅自发布GDD、提交或推送代码。
