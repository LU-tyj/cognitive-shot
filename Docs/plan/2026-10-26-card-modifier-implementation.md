---
title: 卡牌临时属性系统实施与验证记录
status: reviewing
last_updated: 2026-10-26
last_published: null
related:
  - ../architecture/card/card-cost-buff-design.md
  - 2026-10-26-card-modifier-implementation-prompt.md
---

# 实施计划

1. Modifier 与实例基础值、Buff 来源登记/合并/统一清理和双响应器。
2. 统一数值/花色算法、ActionContext 唯一费用快照、真实 Run HP、CardPlayer 同步提交。
3. 手牌预览/合并刷新/动画回收，行为验证与直接关联架构文档同步。

## 核查与决策

- 保留原有 `.gitignore`、Docs/README.md、设计稿/实施提示词和未跟踪目录及 meta 修改；不提交、不推送、不发布 GDD。
- 原代码支付失败继续执行、HP 固定 0、OnAdd 早于合并/挂载、Count=0 有限、转发 CardPlayed 丢失载荷。
- 在指定当前工作目录实施；不迁移/隐藏已有修改，不创建另一套架构。全部过程文档位于 Docs。
- HP 在 RunManager 最小接入（可配置初始值，GDD 默认约 25）；允许花费至 0，后续 Run 结束流程仍为现有缺口。
- 使用无外部测试包的 .NET 行为执行器测试真实领域代码，Unity/场景边界替身与 Unity 原生编译分开报告。

## 进度与验证

- RED：Count=0 的响应器重复响应后 Remaining 被错误递减；新增行为测试已复现。

## 实现结果

- 阶段1：实例基础值与原始花色独立只读复制；IModifier/StatModifier、CardModifierScope、ModifierRegistration、CardModifierManager、CardResolver 已按第11节命名落地。注册整批复制/校验/写入、幂等键、等价有限来源稳定选取；合法 Mul0 与溢出/下溢区分。
- 阶段2：EffectSourceContext 同步全部 Build 调用；AddBuff→挂载/合并→OnAdd→AddModifierAction 完整路径；双响应器 Count<=0 无限、条件先于 Every、任一有限耗尽统一清理；保留最后一次合法即时效果。
- 阶段3：ActionContext.InitializeCost 唯一创建 ResolvedCost；CostSystem 共享精确集合/二分图花色匹配；PreparedPayment 不跨 await；真实 Run HP、CardPlayer 统一提交、ActionQueue 同步收集、动画只回收。
- 阶段4：HandView 事件 dirty/LateUpdate 刷新、动态/静态费用摘要及 HP/任选重复花色/溢出提示、池化解绑；直接相关架构文档已更新。未创建 MonoBehaviour 单例、独立寿命系统或其他撤回架构。

## 独立审查修复

执行计划与 requesting-code-review 技能要求的一次独立只读审查提出5项：通知异常吞效果、移动/非手选目标漏复核、敌人容器重复创建、异步队列结束无高亮刷新、静态展示漏 HP。全部已修复：

1. 通知异常复现 RED→EventBus 隔离日志→GREEN；本卡效果仍提交。
2. 移动无合法目的地/随机候选不足 RED→支付前无随机数目标检查→GREEN。
3. 敌人消费者统一 GetOrCreateContainer；实际 EnemyController 重建行为检查通过。
4. 队列开始/结束发送交互状态事件；异步完成行为检查通过。
5. CardUIView 和 CardView 共用摘要格式，静态从实例基础值读取；独立编译通过，视觉检查待 Unity。

额外回归：正乘积/最终结果下溢、同键较短重放、跨授予方合并政策、HP 不足时候选不可补全均经过失败复现后修正。没有未处理的重要审查意见或刻意延后的轻微意见。

## 最终验证证据

在项目根目录执行：

```text
python3 Tests/CardModifiers/run.py
65 passed; 0 failed

python3 Tests/CardModifiers/compile_unity.py
exit 0；两个 CardView 既有未使用描边字段警告（CS0414）

git diff --check
exit 0
```

执行器无新增外部测试包，链接真实 CardModel、CostSystem、ActionContext/PaymentSession、BuffManager/Handler/Responder、Modifier 全部服务、CardPlayer/CardPlayAssembler、CardManager、RunManager、PlayerController/EnemyController 和 ActionQueue。替身范围：Unity 引擎、Singleton 生命周期宿主、UniTask/PlayerLoop、选择输入、场景目标宇宙/几何、视图、敌人 AI 细节；实际支付和 HP/区域数据代码没有用替身。

覆盖：公式/零/半倍率/ceil/溢出/下溢、基础值与原始重复槽不污染、批登记幂等及失败无半份、范围、同价来源择一/持续叠加、合并不重挂/不重置 Every、主动/耗尽/Scope/All/Dispose 清理、跨 Run 失效与迟到登记、取消/失败不消费、零费也消费、最后一次双响应即时效果、同次通知不重复、完整卡牌 AddBuff→Modifier 路径、四种 N/M 关系与双色/银色/候选、真实 HP-only/混合/恰好付至0、提交前终态校验/重复提交保护/动画异常、通知异常仍执行卡牌效果、随机准备失败不抽数、容器重建、队列保序和异步结束通知。

源码检索确认：生产代码只有 ActionContext.InitializeCost 的一处 `new ResolvedCost`；只有 CardPlayer 的开始出牌入口 `new ActionContext`，视图和预览不创建二者。所有现有 IEffect.Build 调用均传显式来源。

## Unity 检查未运行与剩余限制

- 尝试本机 Unity 6000.2.10f1 批处理编译，退出1：同一项目已有 Unity 实例运行，不能同时打开。日志：`/private/tmp/cards-modifier-unity-check.log`。没有关闭用户编辑器或进入 Play。
- 独立编译使用当前项目生成的引用与本机 Unity 程序集，只证明这些源文件可编译；不等同于 Unity Editor 导入、资源加载、场景接线或实际构建。
- 尚未运行：Play Mode 的选择/右键与回合取消、动画回收/池复用、中文字体与费用摘要布局/遮挡、Inspector SerializeReference 编辑、真实跨场景卸载/PlayerLoop 异步取消。新 CostSummary 为现有宝石 prefab 的最小文字补充，需实机视觉验收。
- HP 已真实初始化、读取与扣费，允许付至0并阻止后续玩家行动；完整 Run 结束/结算界面、存档与 HP HUD 尚未实现。没有擅自引入保留1 HP 政策。
- 本轮没有配置新的玩法卡牌/Buff 资产；配置示例在 Buff 架构文档。SpecificCardInstance 需要明确运行时 BoundCardId，未提供时拒绝。Run 外没有战斗队列的即时 GA 调度未扩展。
- 现有 Buff 事件资产位于 Assets/Data/Buff，Resources 对应目录为空：新增 RunManager 可注入配对表，同时在缺表时使用明确的5事件标准映射。没有移动用户资产或修改场景。
- 工作期间检测到 GDD 源文件及另一份 cleanup 计划出现并行修改，保留原样；本任务没有修改、发布或回滚这些内容，也没有提交/推送。

## 交付状态

本轮代码与直接相关架构同步已完成，待 Unity 集成验收；65项行为检查、独立引用编译、唯一构造入口检索、修改文档 frontmatter/链接和 diff 空白检查均通过。未提交、未推送、未发布 GDD。
