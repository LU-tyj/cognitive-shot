---
title: 黑板战场显示实现方案
status: draft
last_updated: 2026-10-27
last_published: null
related:
  - Docs/ui-mockups/battlefield-chalk-preview.html
  - Docs/architecture/battlefield/battlefield-display-design.md
  - Docs/architecture/battlefield/battlefield-architecture.md
  - Docs/plan/2026-10-27-battlefield-chalk-preview.md
---

# 黑板战场显示 Implementation Plan

> 后续状态：本轮代码实现已按用户要求撤回，待具体设计确定后再实施；本计划与 HTML 仅作设计参考。

> 后续执行本计划时使用 `superpowers:executing-plans` 逐项实现。当前仅恢复 HTML 并构思实现，不修改 C#、Prefab 或场景。

**Goal:** 将第一版黑白粉笔预览转化为可接入当前共享战场的 uGUI 显示层，消除多源节点染色。

**Architecture:** 保留 BattleFieldModel → BattleFieldController → BattleFieldView 链路。BattleFieldView 协调显示，NodeView 只渲染节点内容；扫描记录独立面板、选区与引线独立渲染，均不写玩法数据。

**Tech Stack:** 现有 Unity 6、uGUI、TextMeshPro、DOTween、UniTask；不安装新包，不迁移 UI 框架。

**Spec:** 第一版 `Docs/ui-mockups/battlefield-chalk-preview.html` 为视觉参照；旧 `Docs/architecture/battlefield/battlefield-display-design.md` 为架构参考。二者与现有代码不一致处以本方案列明的边界为准；本方案尚未成为正式架构规范。

> **实施范围更新（2026-10-27）**：用户现已授权代码实施，但明确后置情报面板，Editor 设置/连线由用户执行。实际完成范围与验证以 `Docs/plan/2026-10-27-battlefield-display-code-implementation.md` 为准；以下原规划中的面板、引线和自动资源迁移不在本轮实施范围。

## 1. 本轮范围与回退结果

恢复第一次 HTML 的空心主棋盘、左上扫描符号、中心命中叉/未中圈、独立己方小棋盘示意和情报簿。取消上一轮新增的左上逐个己方晶体、左上击落总数、全部覆盖摧毁时自动删除永久记录。

**真实游戏仍然只有一个共享战场。** HTML 的“敌方阵地 / 己方阵地”是第一版示意命名，不表示两个 Model 或两个可操作棋盘。实机主棋盘必须继续显示自己可见的核心；若制作辅助小棋盘，它只是同一 Model 的只读投影，坐标与主棋盘一一对应。不得复制核心配置、产生第二份生命周期或注册第二套 Node 点击目标。

本轮不实施游戏代码，不更改扫描计数、核心移动、目标合法性、战斗结算、回合切换或正式 GDD；不发布 GDD。

## 2. 实机视觉基线（建议）

| 通道 | 实机表达 | 代码原则 |
| --- | --- | --- |
| 基础网格 | 黑板底，灰白粉笔空心线，共享网格边线，无常驻填色 | 不跟随 Detect / 目标会话 / 意图变色 |
| 己方核心 | 保留当前格子中央单个核心图标，`OwnerPlayerId == localPlayerId && IsReal` 时可见 | 不恢复上一轮左上多个晶体，不泄露敌方或假核心位置 |
| 扫描标记 | 左上短划表示临时、菱形表示永久；两类可共存，重叠用小双点 | 不以整格 Overlay 叠透明度；不会因选择而丢失扫描状态 |
| 区域结果 | 右侧独立情报簿，永久 / 本回合分组；计数可为 0 | 使用 `ScanAreaData.CoreCount`，不能由 View 推理或合并 |
| 区域焦点 | 四角断框 + 实际覆盖边界；查阅时出现引线 | 目标选择优先于情报查阅；退出立即还原 |
| 敌方意图 | 节点右上独立准星或类型图标 + 敌方文字提示 | 不占据中央核心图标，也不改节点底色 |
| 节点摧毁 | 中心白叉（曾有任意核心）/ 空圈（未命中），线条退暗 | 不增加左上总数；读取摧毁前布尔快照 |
| 非法目标 | 内容压暗，目标合法性仍由 TargetSelector 校验 | 压暗不修改 Border，也不改变 Model |

建议用约 `#191919` 黑板、`#e5e5e5` 强粉笔、`#adadad` 网格、`#727272` 次要文字。先用粉笔纹理 Sprite / 自定义 uGUI Graphic；不一开始编写全套 URP Shader。TextMeshPro 文字保持清晰，不做噪声位移。

### 原型不能直接照搬的两点

1. 原型扫描按隐藏敌方 Set 计数；当前 `BattleFieldModel.CountCoresInNodes()` 统计 **双方、真假所有 CoreInfo 的总数**。实现阶段必须沿用 Model 返回的 `CoreCount`，面板文案使用“区域核心总数”，不能擅自改成“敌方核心数”。
2. 原型回合按钮仅演示过期，并不执行敌人。实机必须继续走 `BattleManager.OnPlayerTurnExited()` 的 `ClearEphemeralAreas()`，视觉动画不能阻塞或代替回合事实。

## 3. 现有代码的风险与迁移点

| 已确认位置 | 当前行为 | 实现时的处理 |
| --- | --- | --- |
| `Node/NodeView.cs` | `_baseImage.color` 被多个优先级分支共同写入 | 移除整格状态配色链，换独立 Border / Core / Scan / Intent / Destroy 通道 |
| `NodeView.Start()` | 初始化后仍会隐藏图标 | 初始化引用放 Awake，显示由统一刷新决定；首次渲染不能被 Start 覆盖 |
| `BattleFieldView.Initialize()` | 为 NodeView 绑定具体 NodeModel 引用 | 改绑定稳定 NodeId，刷新时通过 `Model.GetNode(id)` 读取 |
| `BattleFieldModel.ResetAll()` | 用全新的 NodeModel 替换原数组成员 | 上一项避免视图 Reset 后继续读取旧 Model |
| `BattleFieldController.OnNodesChanged()` | 直接访问 NodeView.RefreshVisuals | 改调用 BattleFieldView.RefreshNodes，所有派生值统一计算 |
| `Badge.cs` | 0 核直接隐藏，背景黄/绿 | 面板记录显示 0，以形状区分类型，删除条件仅来自模型清除事件 |
| `EnemyIntentDisplay.cs` | 逐节点 Tint，异步延迟后统一清 Tint | 改提交完整意图快照；悬停仅增强，不能让旧延迟清除新意图 |
| `BattleFieldView` | 逐格 ScanAreaOverlay + 重心 Badge | 替换为扫描元数据与面板记录，移除棋盘重心徽章 |
| `BattleFieldTestInitiator.RefreshAllNodes()` | 手动调用各 NodeView.RefreshVisuals | 改走 View.RefreshNodes，避免测试工具绕过新入口 |

`NodeModel.Destroy()` 清空核心后再设 IsDestroyed，因此不能从清空后的 Cores 反推“叉 / 圈”。建议增加 `bool HadCoreWhenDestroyed { get; private set; }`，在 `ClearAllCores()` 前写入 `HasAnyCore`；保持现有 AttackResolvedEvent / NodeDestroyedEvent 的时序。重复 Destroy 不应覆写历史快照，Reset 新对象自然恢复 false。

## 4. 模块与接口建议

所有新 C# 文件沿用 `Assets/Scripts/Gameplay/BattleField/`；不把显示组件放进新顶层框架。

| 文件（拟） | 职责 / 对外接口 |
| --- | --- |
| `Node/NodeVisualState.cs`（新增） | 只读快照：IsDestroyed、HadCoreWhenDestroyed、ShowOwnCore、ScanMarkers、HasMultipleScans、IntentTypes。`ScanMarkerFlags` 分别标识临时与永久；`IntentMarkerFlags` 按已公开 IntentType 归并，防止同格多个意图相互覆盖 |
| `Node/NodeView.cs`（修改） | `Bind(int nodeId)`；`Render(in NodeVisualState state)`；继续实现 ITargetView 和 NodeClickedEvent。`SetInteractState` 只更新内容 CanvasGroup alpha；`SetTargetingContext` 保留接口但不读 Model、不染色 |
| `BattleFieldView.cs`（修改） | `RefreshNode(int nodeId)`、`RefreshNodes(IReadOnlyList<int> ids)`、`RebuildSnapshot()`、`SetIntentSnapshot(IReadOnlyList<IntentDisplayData> intents)`、`SetIntentEmphasis(bool emphasized)`；保留现有扫描添加/清除/计数刷新公有入口，内部委托新组件 |
| `BattleFieldModel.cs`（微调读取接口） | 新增 `IReadOnlyList<int> GetScanGroupIds(int nodeId)` 与 `IReadOnlyCollection<ScanAreaData> GetScanAreas()`，分别读取反向索引与当前记录；新增 `event Action ResetCompleted`，ResetAll 全部重置及 NodesChanged 后广播。无新扫描算法 |
| `ScanIconPanel.cs`（新增） | `Upsert(int groupId, OverlayType type, int count)`、`Remove(int groupId)`、`Clear()`；`event Action<int?> FocusChanged`。管理记录分组、零计数、hover/键盘焦点/点击固定与折叠展开 |
| `BattleFieldRegionGraphic.cs`（新增） | 继承 UnityEngine.UI.MaskableGraphic；`SetRegion(IReadOnlyList<int> nodeIds)`、`Clear()`。从 GridOrigin / CellSize / CellSpacing 生成边界与断框，处理非矩形和不连通区域 |
| `BattleFieldLeaderGraphic.cs`（新增） | 非交互 uGUI Graphic；`SetEndpoints(Vector2 from, Vector2 to)`、`Clear()`；端点在共同 RectTransform 本地坐标下 |
| `BattleFieldVisualEffects.cs`（新增） | 独占扫描揭示与过期动画、Tween/粒子生命周期；`PlayReveal(int groupId)`、`PlayExpire(IReadOnlyList<int> nodeIds)`、`ResetEffects()`。只通过回调刷新视觉，不更改模型 |
| `BattleFieldConfig.cs`（修改） | 新增粉笔 Sprite、灰阶颜色、描边宽度、0.25s 悬停增强、0.6s 吹散与 60 粒子上限；继续作为显示配置来源，不新造配置管理器 |

`NodeVisualState` 只带公开可见结果。ShowOwnCore 先按 OwnerPlayerId + IsReal 过滤；不得把完整 CoreInfo 数组交给节点组件。IntentTypes 只来自已揭示的 IntentDisplayData。

### 目标选择与情报查阅的仲裁

BattleFieldView 维护 TargetingSessionContext、hover anchor、panel focus 三种输入。已选目标 > 会话内 hover 预览 > 情报记录焦点。会话开始时暂停面板对主选区的争用，结束后恢复仍有效的固定记录。不能在每个 NodeView 各自判断这个优先级。

区域按 4 邻接拆分连通分量，每个分量画四角；实际成员的外边界另画细虚线，所以十字的四个空角不会被误认作选中。生成 Mesh 只在区域或几何尺寸变化时执行，不在每帧 LINQ 分配。

### 场景建议层级

```text
BattleFieldView
├── GridBorderGraphic        # 连续粉笔网格，不接收 Raycast
├── LeaderLineLayer          # 在节点内容下方，不拦截点击
├── GridContainer
│   └── Node ×25             # 一个透明 HitArea + 内容层，保持原点击链路
│       └── Content          # Core / Scan / Intent / Destroy
├── RegionLayer              # 非交互断框与实际覆盖边界
├── ParticleLayer            # 非交互
└── ScanIconPanel             # 独立交互区，必要时折叠展开
```

Border 从节点内容中独立出来，避免共享边重复渲染；Node 的透明 HitArea 保留 raycastTarget=true，其他装饰 Graphic=false。小棋盘如后续落地，仅一份只读 Graphic，首阶段不做第二套 NodeView。

## 5. 动画生命周期与数据一致性

- 扫描先进入 Model，再同步生成面板记录和标记；揭示动画只改变强度，不延迟数据可查阅时间。
- 同帧 `NodesChanged` / `ScanAreaCountsChanged` 到达，必须按各自最新值刷新，不依赖颜色写入顺序。
- 清除临时扫描时先取视觉副本供 0.6s 吹散，立即从有效显示缓存移除扫描组；面板中的退场副本不接收输入。
- 过期只清临时通道。一个节点同时有永久与临时扫描时，永久标记保持，不被整块淡出带走。
- 使用 View 的生命周期 generation + groupId 标识所有延迟回调。ResetAll 会重用 groupId=1，旧回调不可删掉新记录。销毁/禁用时 Kill Tween、取消异步、清事件；池化复用前清理订阅。
- Controller 订阅 `Model.ResetCompleted`，调用 `View.RebuildSnapshot()`：递增 generation、取消旧动画、清空记录/选区缓存、按当前 NodeId 和 `GetScanAreas()` 重建全部显示。OnEnable 在 Initialize 已完成时走同一路径；OnDisable 取消动画并清理 UI 订阅。禁用期间的 Model 事件只保留数据事实，不播放动画，启用后统一重建；意图快照缓存保留并在重建时重新应用。
- `EnemyIntentDisplay` 首期改为按最新完整意图快照常驻符号，hover 只增强；删除旧 1.5s 清 Tint 流程，避免旧任务覆盖新结果。新揭示完整替换，明确空数组清空；不增加“为什么攻击此处”的信息。
- 引线布局变化时重新计算端点。Grid/Panel 使用 `RectTransformUtility` 换坐标，不能把屏幕像素直接塞进 anchoredPosition。

## Global Constraints

- 只存在一个 BattleFieldModel / 一个可交互战场；辅助视图不复制数据。
- 不显示节点概率；扫描 `CoreCount` 完全由 Model 决定，包括 0。
- 本次回退不加入逐个核心图标、摧毁总数或自动永久清理规则。
- 保持现有 TargetSelector 合法性、NodeClickedEvent 与回合清理入口。
- 不手改 Unity 场景/Prefab YAML；执行阶段通过 Editor 工具增量迁移，保留现有 GUID、Node 点击和管理器引用。
- 不随意删除 Badge / OverlayMask 原资源。所有引用迁移且场景验收后再清理。

## Review Focus

1. 一格同时有永久/临时扫描、己方核心和多个意图：各通道可共存，过期只移除临时标记（任务 1/2/4）。
2. 0 核扫描、摧毁、ResetAll：零记录不被隐藏，叉/圈能正确还原，Reset 不保留旧 NodeModel（任务 1/2）。
3. 回合结束与 Reset 穿插 Tween：旧 groupId 回调不能回收新记录（任务 4）。
4. 跨形状目标、非法节点和面板 focus 争用：显示不制造额外合法目标（任务 3）。
5. Overlay 拦点击、Canvas 缩放与场景引用迁移：点击链路保持、引线端点对齐、首次渲染正确（任务 5）。

## 6. 实施顺序与验收

### Task 1：先建立节点显示快照，统一刷新入口

**Files:** 修改 NodeModel.cs、NodeView.cs、BattleFieldView.cs、BattleFieldController.cs、BattleFieldTestInitiator.cs；新增 Node/NodeVisualState.cs；所有现有文件位置见前文。

**Interfaces:** 产出 Bind / Render / RefreshNode / RefreshNodes / RebuildSnapshot；仍消费 Model.NodesChanged 和 ITargetView，新增 ResetCompleted 桥接。

- [ ] 先为 NodeModel 摧毁前快照编写测试：有核心为 true、无核心为 false、重复 Destroy 不覆写。
- [ ] 在 Unity Test Runner 运行，确认新行为在实现前失败，再加入最小 `HadCoreWhenDestroyed`。
- [ ] 接入 ResetCompleted 和 OnEnable 的完整快照重建，明确未 Initialize 时不重建；验证禁用期间 Model 变化，启用后立即显示最新数据。
- [ ] 将 Controller 与测试工具的直连 NodeView.RefreshVisuals 改成 View.RefreshNodes；移除 NodeView 对 NodeModel 的长期持有。
- [ ] 把 NodeView 的颜色分支替换为各独立内容通道；绑定发生在首次渲染前，Start 不再二次隐藏。
- [ ] Play 模式手验：放核、移核、摧毁、Reset 后重新放核显示正确；切换操作顺序不产生残留颜色；己方真实核心可见、敌方核心不暴露。

### Task 2：扫描记录移入情报簿

**Files:** 新增 ScanIconPanel.cs；修改 BattleFieldView.cs、BattleFieldModel.cs、Badge.cs（迁移或替换为面板记录单元）、BattleFieldConfig.cs。

**Interfaces:** Upsert / Remove / Clear / FocusChanged；Model.GetScanGroupIds；沿用现有 ScanAreaAdded / ScanAreasCleared / ScanAreaCountsChanged 事件。

- [ ] 先写覆盖查询测试：未覆盖返回空，多组重叠可读全部 groupId；ClearAreas / Reset 后无旧关联。
- [ ] 为面板记录单元增加零计数用例，确认不因 count<=0 隐藏；删除只响应 Remove / Clear。
- [ ] 实现面板固定 3 条临时记录 + 额外记录展开，永久记录单独分组，聚焦只发 groupId。
- [ ] 删除运行时逐节点 ScanAreaOverlay 与重心徽章创建链路；节点标记由完整 group 索引推导，两类符号同时可见。
- [ ] Play 模式验收：扫描无核心区域仍见 0；重叠记录彼此独立；核心变化更新记录数字，颜色不加深。

### Task 3：统一区域边界与交互仲裁

**Files:** 新增 BattleFieldRegionGraphic.cs、BattleFieldLeaderGraphic.cs；修改 BattleFieldView.cs。保留 BattleFieldTargetingAdapter 对外接口。

**Interfaces:** Region.SetRegion / Clear；Leader.SetEndpoints / Clear；消费 FocusChanged 与已有 TargetingSessionContext。

- [ ] 先写区域几何用例：单格、矩形、边缘十字、两个离散节点；验证边界段只包实际成员、离散区分开。
- [ ] 实现连通分量角框和成员外边界；采用 GridOrigin / CellSize / CellSpacing，禁止另写一套坐标公式。
- [ ] 实现选择优先级、查阅引线、点击固定与 Esc 取消。源记录清除时自动清固定焦点。
- [ ] Play 模式验收：选中区域不会被面板 hover 改写；结束会话正确恢复；非法节点点击仍由 TargetSelector 拒绝；Canvas 缩放后线端点不偏移。

### Task 4：意图符号与粉笔动画

**Files:** 修改 EnemyIntentDisplay.cs；新增 BattleFieldVisualEffects.cs；修改 BattleFieldView.cs、BattleFieldConfig.cs。

**Interfaces:** SetIntentSnapshot / SetIntentEmphasis；PlayReveal / PlayExpire / ResetEffects。

- [ ] 连续揭示两次意图并经过旧 1.5s 时点，新意图不得消失；同节点多个 IntentType 不互相覆盖；空快照清除。
- [ ] DOTween 序列仅处理视觉，不等待再切换回合。临时标记吹散约 0.6s，总粒子不超过 60。
- [ ] 为 Reset / groupId 复用编写生命周期用例：清旧组后 Reset，重加 groupId=1，推进旧动画，新记录仍在。
- [ ] 验收扫描飞入时结束回合、连续扫描、面板 hover 时清记录、禁用/重启视图；没有悬空引线、旧回调或重复订阅。

### Task 5：资源、场景迁移与整体试玩

**Files:** 增量修改 Assets/Prefabs/BattleField/Node.prefab、Badge.prefab（如复用）、Assets/Data/Configs/BattleFieldConfig.asset、Assets/Scenes/BattleFieldScene.unity；新增需要的 Graphic/Panel 组件对象。

**Interfaces:** 按前述层级与序列化引用接线，不改变 BattleManager 和 TargetSelector 所持有的 BattleFieldView 对象身份。

- [ ] 通过运行中的 Unity Editor 检查真实 Canvas、Scaler、EventSystem 和节点 prefab 引用后再迁移；静态 YAML 读取不是接线完成证明。
- [ ] 增量配置黑板底、网格、透明 HitArea、内容、区域层、非交互粒子层和情报面板；装饰不接收射线。
- [ ] 编译并在 BattleFieldScene 验证目标选择、扫描、意图、摧毁、ResetAll；检查实际游戏入口使用的场景也接入同一套视图。
- [ ] 在 1920×1080 与较窄横屏手验粉笔线、文字、面板溢出、坐标；不得把 HTML 响应式样式当 Unity 适配已验证。
- [ ] 确认不再调用 SetIntentTint / SetOverlayImage / SetFocused / ShowGroupOutline / NodeView.RefreshVisuals 后，清理废弃方法与无引用资源；更新正式显示规格，另行决定 GDD 同步。

## 7. 验证方式与本轮限制

仓库安装了 Unity Test Framework 1.6.0，但当前未发现业务测试 asmdef；不编造 `dotnet test` 或现成 CI 命令。后续实现时先确认工程编译边界，选择可运行的 Unity Editor 测试程序集；不要为了测试两个方法先将全项目大范围拆 asmdef。核心逻辑用可运行测试验证，纯视觉用 Play 模式检查与截图。

本轮证据仅为代码/资源静态核对、HTML 语法检查与浏览器回退验收。尚未编译或运行新的 Unity 显示实现，因为这次请求是构思代码实现。

## 8. 独立可实施性检查

已按 brainstorming 的 builder-check 要求进行独立只读评审，结论为“没有关键缺口”。评审指出 Reset 通知及禁用后恢复属于需落地的工程细节，已补成 ResetCompleted / RebuildSnapshot / GetScanAreas 的明确入口。未因此增加游戏代码实施范围。
