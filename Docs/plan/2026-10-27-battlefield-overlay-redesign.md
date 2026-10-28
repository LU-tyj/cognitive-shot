---
title: 战场 UI 职责与全局覆盖层重设计
status: draft
last_updated: 2026-10-27
last_published: null
related:
  - Docs/plan/2026-10-27-battlefield-display-code-implementation.md
  - Docs/architecture/battlefield/battlefield-display-editor-setup.md
  - Docs/architecture/battlefield/battlefield-display-design.md
---

# 战场 UI 职责与全局覆盖层重设计

> **状态补充：此前战场显示代码已按用户要求撤回，NodeView 及相关脚本恢复改造前版本。** 本文引用 NodeVisualState、全局层等内容是对撤回前实现的设计分析和未来构思，不表示这些组件现已存在。HTML 目标效果预览继续保留。

## 1. 本次结论与范围

用户新要求：Node 仅负责自身显示，敌方 Intent 由 BattleField 全局持续展示，涉及多个 Node 的视觉效果由 BattleField 统一实现。

本文件是待实施的重设计；初稿仅构思，随后按用户要求更新了 HTML 目标效果预览（见第 11 节）。未修改 C#、Prefab、场景或当前接线文档。前次约束继续有效：只有一个共享战场，情报面板暂不实现；所有 Editor 设置与连线由用户执行。

当前问题不是 Intent 数据是否集中：现有 Controller 确实统一接收事件，但 NodeVisualState 仍包含 Intent / Scan 标记，NodeView 仍有四个 Intent Image 和扫描闪光。它们因此跟随节点 Content 的压暗、隐藏与重建。需要同时迁移数据边界和实际渲染位置。

## 2. 三条职责边界

### NodeView：自己的可见状态

仅渲染本格边框、己方可见核心、摧毁叉/空圈、交互压暗。只接收 NodeLocalVisualState，不读取 Model，不读取选择会话，不知道扫描组、敌方意图、相邻节点、区域范围或回合。

建议 NodeLocalVisualState 只包含 `ShowOwnCore`、`DestroyMark`（None / Miss / Hit）、`ContentAlpha`。己方核心仍按 OwnerPlayerId + IsReal 过滤；不重新引入左上多个晶体或击落总数。

为了让“只管显示”在代码上也成立，点击转发移到独立 `NodeHitTarget`：持有稳定 NodeId，实现 IPointerClickHandler，发布现有 NodeClickedEvent。它不决定合法性，原 TargetingAdapter → TargetSelector 链路保留。NodeView 不再承担 ITargetView / SetTargetingContext 的空实现。

### BattleFieldView：全场协调

根据 Model / 目标会话 / 已公开意图计算只读显示快照，协调以下彼此独立的子层。View 不亲自实现所有网格绘制和 Tween，也不把区域拆成一串 NodeView.PlayReveal / SetIntent 调用。

### 各全局层：画自己的跨节点内容

| 全局层（拟名） | 负责 | 不负责 |
| --- | --- | --- |
| BattleFieldIntentLayer | 当前意图的目标图标、各意图组的区域轮廓、重叠类型/次数提示 | 改 Node 状态、显示扫描结果、推理 AI 原因 |
| BattleFieldScanLayer | 临时/永久扫描覆盖小标记、重叠点、扫描区域查阅 | 情报面板、敌方意图、目标选择 |
| BattleFieldSelectionLayer | 当前选中、悬停与范围预览，使用现有区域几何 | 隐藏意图、改扫描寿命、校验目标合法性 |
| BattleFieldEffectLayer | 扫描扫过、白色瞬闪、回合末吹散、区域攻击演出 | 决定结算、延迟真实回合推进 |

即使只有一个目标节点，只要效果的语义是“扫描 / 意图 / 目标区域”，也仍走对应全局层；不能因节点数量变成 1 就改由 Node 承担。

## 3. 渲染结构

```text
BattleFieldView（协调者）
├── GridContainer
│   └── Node ×25
│       ├── NodeHitTarget / HitArea
│       └── NodeView：Border / OwnCore / Destroy
└── OverlayRoot（不跟随 Node ContentAlpha）
    ├── ScanLayer
    ├── EffectLayer
    ├── SelectionLayer
    └── IntentLayer（常驻，图标使用局部留白避免遮挡核心）
```

所有全局层为节点的兄弟覆盖层，不是 Node 的子对象。覆盖 Graphic 的 raycastTarget=false；因此图标即使画在目标节点上，也不会吃掉 Node 点击。OverlayRoot 不能复用节点交互用 CanvasGroup。

该层级是战场内部绘制顺序建议，不表示把 Intent 无条件置于全部 UI 之上：战场提示应在节点与选择暗层上方可读，菜单/暂停遮罩仍可遮住整个战场。必须检查真实 SelectionMask 的 Canvas/sorting 关系；不能只靠子对象 sibling 顺序承诺一定可见。

局部标记的位置是视觉位置，不是组件归属：扫描短划仍可以位于格子左上，准星仍可以位于右上，但都是全局层根据同一套网格几何绘制，不需要在每个 Node prefab 接线。

## 4. Intent 的显示方式

- 单点攻击：目标节点内右上画粉笔准星，节点中央己方核心/摧毁图标不被盖住。
- 多节点攻击或侦察：每个“意图条目”独立保留范围、类型与顺序；区域绘制实际成员边界，不把十字的空角涂成目标。
- 同一节点多个类型：使用固定位置的不同符号；同类多个条目可加次数小标记。视觉可压缩，底层不能只 OR 成一个逐节点标记后丢失条目身份。
- 无空间目标的 Move / Special 等条目不伪造 Node 范围。交给未来独立文字提示显示，本轮不增加面板。
- 常驻采用中等对比的白灰线、局部符号，不做持续闪烁或大面积填色；hover 只能增强，离开后恢复常态，不能隐藏。
- 目标选择只改变 SelectionLayer 和 Node 的交互压暗，不能清空 IntentLayer；临时扫描到期也不能清 Intent。

意图快照建议保留 `CycleId + EnemyId + IntentIndex + Type + NodeIds`。同一 Enemy 的新快照替换该来源旧条目；其他来源保留。当前项目是单一敌方来源；现有 EnemyId 实际对应敌方玩家/阵营 ID，不能把它当成未来多个同阵营 AI 的独立对象 ID。本轮保留这个来源字段，不扩展多敌人单位；以后若有多个同阵营 AI，再增加独立 SourceId。

目标被摧毁后，不改写 AI 的已锁定目标。IntentLayer 将该落点标记为“目标失效”的弱化/断线符号，仍属于本轮意图；它不再画成正常有效攻击准星，也不直接从快照中消失。当前 EnemyAIRuntime 的后续 Validate/Skip 行为保持原样，不承诺 UI 已知执行结果。

## 5. “当前回合一直覆盖”的具体寿命（本方案建议）

现有 FSM 是 `Intent → PlayerTurn → EnemyTurn → 下一次 Intent`，一个循环中包含玩家行动与敌方结算。建议把这一整个循环定义为意图展示周期：

| 时刻 | IntentLayer 行为 |
| --- | --- |
| 本轮意图开始 | 开启新 Cycle，清除上一周期的意图条目 |
| EnemyIntentShowEvent | 保存当前公开快照并持续画出 |
| 玩家行动全过程 | 一直保留；选择卡牌、hover、取消选择都不清除 |
| PlayerTurnEndedEvent | 保留；此时只清临时扫描 |
| EnemyTurnPhaseEvent | 保留；敌方结算期间仍可对照预告 |
| 整个敌方队列排空 | 清除本轮覆盖；首期不做逐条已执行状态 |
| 下一轮揭示 | 显示新 Cycle 的新快照 |
| 战斗结束 / Reset | 立即清所有全局层的状态与动画 |

不用 `1.5s` 或 Tween 完成回调决定 Intent 寿命。当前 IntentState 中的 1.5 秒是阶段节奏，不应成为意图可见时长。`EquippedIntent.Done` 在当前代码中表示已入队/放弃，不能拿它当动画结算完成来逐条擦除。

### 接入现有代码的边界

当前没有明确的 EnemyTurnEnded / BattleEnded 展示事实，也没有全局 CycleId，不能假装现成事件已经存在。

建议由 BattleManager 的明确时序点发出：

1. `RevealEnemyIntent()` 先递增 CycleId 并发出 `IntentCycleStarted(CycleId)`，**随后**发布现有 EnemyIntentPhaseEvent。
2. 阶段事件和 IntentDisplay 快照均携带该 CycleId，EnemyController → EnemyAIRuntime 仅透传标识，不改变 AI 决策。Controller 对错周期快照直接拒绝。
3. `ExecuteEnemyTurn()` 等待 ActionQueue 排空后发出 `IntentCycleEnded(CycleId)`。
4. `EndBattle()` 发出战斗结束展示事实；Model.ResetCompleted 和销毁路径继续兜底清理。

必须把“新周期开始”和“让 AI 揭示”拆成有明确先后的通知，不能让 Controller 与 EnemyController 同时监听同一个 EnemyIntentPhaseEvent，然后依赖 EventBus.HashSet 的订阅顺序：嵌套发布快照时可能发生“先写新快照，后清空”的错误。

Controller 中的纯展示状态保留周期、来源与快照。View 禁用只停渲染与动画，不清公开事实；启用后以当前权威周期重建。只有 View Reset 不够，周期结束必须清 Controller 的缓存，防止重启时旧意图重现。

## 6. 对现有代码的迁移

| 当前 | 拟调整 |
| --- | --- |
| NodeVisualState.Intents / ScanMarkers / HasMultipleScans | 从节点快照移除；改为全局 Intent / Scan 快照 |
| NodeView 的四种 Intent Image、扫描 Image、PlayReveal | 删除；对应显示与动画移至全局层 |
| NodeView 的点击与空 SetTargetingContext | 点击移至 NodeHitTarget；节点显示不再保留目标会话接口 |
| BattleFieldView.SetIntentSnapshot 后 RefreshAllNodes | 改为更新 IntentLayer；不刷新 NodeView |
| BattleFieldView.OnScansAdded 逐节点 PlayReveal | 更新 ScanLayer，EffectLayer 按区域播放一次完整序列 |
| BattleFieldRegionGraphic | 继续作为通用绘制基础，但 Intent 与 Selection 必须使用独立实例/输入，不能互相 SetRegion 覆写 |
| BattleFieldScanEffects 接收 NodeView[] 定位 | 改接收网格几何和 NodeId 集合，不依赖 NodeView 组件 |
| Controller._latestIntents 只有最后数组 | 改为带周期与来源的展示状态；周期结束/Reset 同时清缓存与 View |
| EnemyIntentDisplay | 继续是可选文字显示；不能控制常驻 Intent 的存在与寿命 |

共享几何只由一处提供：行列、原点、CellSize、Spacing、NodeId → CellRect，以及 Grid 坐标到各 Overlay RectTransform 的换算。各层可以读取几何，不能相互控制可见性。

## 7. 与情报面板的解耦

本轮仍不实现情报面板，不建立面板引用或要求它注册后战场才能运行。未来面板读取扫描模型，只有“查看扫描范围”的需要才请求 ScanLayer 的聚焦，退出或销毁时撤销自身焦点。

面板的聚焦属于 ScanLayer，目标会话属于 SelectionLayer，当前回合预告属于 IntentLayer；三者互相不清状态。若未来画面需要抑制查阅范围，可只降低 ScanLayer 的查阅强调，不隐藏 Intent。没有面板时核心显示与周期清理照常运行。

## 8. 验收与实施顺序

建议顺序：简化 Node / 分离输入 → 建立共享几何与独立层 → 迁移扫描视觉 → 迁移 Intent 并接入周期事实 → 清理旧字段与更新手动接线清单。

后续实现的关键验收：

- Node prefab 不再包含 Intent / Scan / 区域闪光对象，NodeView 不引用敌方/扫描组/目标会话类型。
- 全场扫描揭示只由 EffectLayer 编排；改变区域规模不改变 Node 的职责。
- 同轮攻击与扫描意图重叠，选择卡牌后仍可见，不会因 Node 压暗而消失，不拦截点击。
- 玩家回合结束只清临时扫描，Intent 继续覆盖至敌方队列排空；空快照、战斗中断、Reset 正确清理。
- 一轮含多条意图时，组范围、顺序与敌方阵营来源不丢失；无空间目标不生成假准星。
- 当前周期关闭后，迟到快照、旧 Tween 和 View 重新启用都不能复活旧周期覆盖。
- 禁用整个战场期间会话/意图周期发生变化，恢复后从事实重建，不能读旧本地缓存。
- 节点在玩家回合被摧毁，预告显示失效，AI 的锁定目标不被 UI 改写。
- 保持无情报面板也可运行；Editor 对象设置和新字段连线继续由用户执行。

## 9. 范围说明

本次是代码职责与覆盖寿命构思，不重新决策扫描数值、核心数量、代价或 AI 行为。需要迁移若干已实施脚本；当前运行代码及原接线文档仍保持上一版，不能把本方案中的新对象当成已经实现。

## 10. 可实施性检查

按 brainstorming 的 builder-check 要求进行独立只读评审：没有需要用户再明确的关键缺口。评审核对了真实 FSM、事件嵌套顺序、队列等待、Controller 禁用期间保存事实、单一共享场地及面板独立边界。SelectionMask 排序与禁用恢复仍须在后续实施/用户接线后验收，不属于本轮已完成事项。

## 11. HTML 目标效果预览（本轮新增）

按用户要求修改了原 `Docs/ui-mockups/battlefield-chalk-preview.html`，保持黑白粉笔风格，使用独立 SVG 扫描层、选区层、意图层和特效层。节点按钮只包含己方核心 / 摧毁 / 空状态内容。顶部可以独立切换显示层；旧情报示意默认关闭，可单独打开，不影响操作。

实际浏览器验证：C3 扫描确认后意图保留；结束玩家回合清空临时扫描、保留永久扫描与 2 组预告；点击演示敌方结算后，结算期间仍保留预告，完成后统一清除。该 HTML 用预览规则模拟敌方区域攻击，不代表 Unity 重设计代码已实施或实际 AI 已验证。

补充浏览器检查：关闭“节点本体”后，扫描与敌方预告仍独立可见；重新开启并切换“选区共存”后，节点局部压暗但预告不压暗。最终页面保留该共存场景，所有层开关开启，情报示意关闭。
