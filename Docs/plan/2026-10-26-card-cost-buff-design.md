---
title: 卡牌费用与 Buff 重设计工作记录
status: reviewing
last_updated: 2026-10-26
last_published: null
related:
  - ../architecture/card/card-cost-buff-design.md
---

# 卡牌费用与 Buff 重设计工作记录

## 目标与边界

将上一轮评审中的替代架构落实为可执行设计；只编写设计文档和索引，不实现代码、不变更已批准 GDD。遵循仓库命名规则，将规划、发现与进度合并记录在此文件。

## 阶段

1. 核查现有接口、资源与队列行为：完成。
2. 编写数据契约、生命周期、支付匹配、提交协议与迁移方案：完成。
3. 独立 builder check 并消除影响实现的歧义：完成。
4. 校验文档结构、链接与改动范围并交付：完成。
5. 按用户讨论结果替换旧提案、收缩类型并固化命名：完成。
6. 编写下一轮实现提示词、复核一致性并交付：完成。

## 发现

### 后续讨论确定的修订（优先于初版评审）

- 使用 IModifier/StatModifier、CardModifierManager 与 OnAdd→AddModifierPayload→AddModifierAction；取消 Passives 与专用免费类型。
- 保留两个 BuffResponder；配置 Count<=0 为无限，任一有限响应器耗尽移除整个 Buff。OnAdd 挂载一次，合并不重复执行。
- CardPlayer 发起并协调提交，CostSystem 处理支付，取消独立 PlayCoordinator。
- 删除 CardCostSnapshot，EffectBuildContext 缩为 EffectSourceContext；ResolvedCost 只在 ActionContext 内、开始出牌时构建一次；手牌预览不得构建它。
- 免弃牌费用只归零 DiscardCount，不自动归零 HP；下一张牌-1 用 Add -1；原本零费也消耗匹配的下一张资格。
- 用户未提出其他名称替换，沿用命名表中未删除的名称；未来效果参数保留在各 IEffect 内，本轮不实现。
- 初稿中独立 Uses/Lifetime、四位小数/BigInteger 与致死支付新政策不作为本轮已批准需求，删除强制实现要求。

- CardPlayer 在支付失败后仍继续；区域流转依赖动画回调。
- ConsumeCards 在逐张改状态时同步发布事件；ActionQueue 的批量插入会立即启动驱动，不能把 Pause 当作阻止启动。
- BuffManager 在合并之前执行 OnAdd；事件适配器丢弃载荷。
- HP 尚无真实运行时存储；HandView 与 CardPlayer 的 CanPlay 传入 0。
- PlayerController 初始化会创建新容器并覆盖 Run 级注册；新设计必须保证同 Run 容器与 HP 的唯一性及重复初始化幂等。
- 保留 TargetSelector、ActionStep、IEffect/GA 与现有卡牌 FSM，替换其数据依赖与提交边界。

## 错误与处理

- 技能目录的提供路径失效：通过文件检索找到实际 planning-with-files/SKILL.md，已读取。
- IGameAction 不在独立文件中：接口实际定义在 GameAction.cs，已读取。

## 进度

- 2026-10-26：完成只读核查；开始设计稿。用户已有 .gitignore、元文件与工具目录改动不处理。
- 已创建 card-cost-buff-design.md 并加入 README 索引；已交独立 reviewer，只读评审，不改代码。
- 独立评审指出 TriggerState 耗尽与 BoundCardId 合并身份两处歧义，已补齐；二次复查未发现重大实施歧义。
- 已检查两份新增文档的 frontmatter、related 目标、代码围栏和空白；README 索引存在，git diff --check 通过。
- 用精确分数对照验证 6 组设计公式示例一致，包含 0.1、0.5、归零与负加数；这不是 Unity 测试。
- 产出只涉及新架构设计、过程记录与 README 索引；无产品代码/GDD 修改，无编译或 Play Mode 验证。
- 后续修订：整体替换旧提案，最终类型/方法/字段表写入设计稿第11节；新增下一轮实现提示词并更新 README 索引。
- 修订后独立 builder check 未发现两份文档重大冲突；补清同次事件 Trigger/Tick 协调，防止末次触发丢失或重复扣次。
- 用户只确认方案与下一步文档交付，本轮不运行或修改产品代码；旧初稿的数值分数示例校验不代表当前浮点方案已通过功能测试。

## 下一步

本轮文档交付完成；下一轮可使用实现提示词开展代码工作。
