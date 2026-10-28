---
title: 战场显示代码实施记录
status: draft
last_updated: 2026-10-27
last_published: null
related:
  - Docs/plan/2026-10-27-battlefield-display-implementation.md
  - Docs/architecture/battlefield/battlefield-display-editor-setup.md
---

# 战场显示代码实施记录

> **当前状态：代码实现已按用户要求撤回。** 以下实施与测试证据为历史记录；新增的显示组件、测试和 API 已从当前工作区移除，不能视为当前可用功能。HTML 和设计方案保留。

## 用户授权与范围

用户已要求实施代码，并明确：情报面板必须可移除；本轮不实现情报面板；所有 Editor 对象设置和引用连线由用户操作。本轮只修改 C# 与文档，不改场景、Prefab、Config asset、包或 ProjectSettings。

使用 executing-plans、test-driven-development、verification-before-completion 执行。保留当前 Unity 工作目录和全部用户未提交文档，创建 `codex/battlefield-display` 分支；未自动提交或创建工作树。

## 对原计划的裁定

- Ruling: 暂缓 ScanIconPanel、记录单元、引线和面板焦点绑定，不创建面板接口或占位实现。Model 已有扫描事件，可由未来面板主动订阅；BattleFieldView 不依赖面板。代价：本轮只有节点扫描符号，没有区域计数列表。
- Ruling: 节点边框使用现有 Image + 用户指定的透明粉笔 Sprite，区域框使用新增 MaskableGraphic。暂不建立连续全场网格 Graphic，避免强制更换全部节点结构；相邻边线的视觉粗细由 Sprite / spacing 调整。
- Ruling: 敌方意图事实由 Controller 接收，EnemyIntentDisplay 仅做可选文字与强调。代价：同一战场当前仍按最新完整意图快照渲染，不扩展为多敌方独立来源合并。
- Ruling: 吹散采用 uGUI Graphic，适配 Overlay Canvas，不要求用户创建 ParticleSystem。独立组件可以不安装，扫描与回合照常工作。
- Ruling: 由于用户要求全部 Editor 接线自行完成，不运行 Unity CLI 改场景，也不自动进入 Play；使用当前 Unity 工程真实引用的 Roslyn 编译和独立 Mono 回归测试。
- Ruling: 首期不把外置数据面板内容复制到战场；`SetInspectedRegion` 只是通用可选区域查看入口，不创建记录组件。未来组件撤销自己焦点时须传 null。

## Phases

### Phase 1: 范围与基线
**Status:** complete

读现有链路。修改前完整脚本基线编译通过，仅 CardView 两条已有未使用字段警告。保留用户 GDD / README 改动。

### Phase 2: 先写回归检查
**Status:** complete

新增可独立运行的 Editor 检查脚本。初次编译因 HadCoreWhenDestroyed、NodeVisualState、区域几何等尚不存在而失败，已观察 RED。鼠标格间隙检查也单独观察 RED。

### Phase 3: 核心渲染与解耦
**Status:** complete

实现节点只读显示快照、各通道渲染、共享网格区域边界、扫描揭示 / 吹散、意图独立投递。移除 BattleFieldView 的 Badge / ScanAreaOverlay 创建与面板回调。修复 Reset 时旧节点引用、首次 Start 隐藏内容、旧意图延迟清理以及格间隙误判。

### Phase 4: 编译与独立检查
**Status:** complete

使用 Unity 已生成 response file 的依赖编译当前运行时代码（输出写临时目录，不覆盖 Library DLL），14 项回归检查通过。测试覆盖摧毁快照幂等、己方真实核心过滤、通道共存/摧毁抑制、Reset、扫描清理与 0 计数、区域几何、行边界、重复/越界 ID、格间隙。独立代码评审已完成；2 个重要生命周期问题和 1 个清理问题已处理。

### Phase 5: Editor 交付
**Status:** complete

已单独编写手动设置和引用清单。未修改任何场景 / Prefab / Config asset，实机视觉与交互在用户接线后验收。

## Next Step
代码已撤回；等待具体方案确定后再决定后续实施。

## 验证证据

- `/private/tmp/cards-display-compile.log`：完整运行时代码编译成功，只有原有 CardView 两条警告。
- `/private/tmp/battlefield-tests-red.log`：新契约未实现时的失败。
- `/private/tmp/battlefield-tests-gap-red.log`：格间隙辅助入口未实现时的失败。
- `/private/tmp/battlefield-tests.exe`：实际 Mono 执行 `PASS: 14 battlefield display regression tests`。
- 项目内持久测试入口：`Assets/Tests/Editor/BattleFieldDisplayRegressionTests.cs`，Editor 菜单 Tools / Cognitive Shot / Run Battlefield Display Regression Tests。

## 最终独立审查与修复

执行了独立只读代码审查，发现 2 项 Important、1 项轻量清理问题：

- Important：整个战场禁用期间会话结束或替换后，恢复时沿用旧上下文。新增 TargetSelector.CurrentContext 只读事实入口，View.OnEnable 读取当前真实会话；结束的会话不再恢复，新的会话可同步。
- Important：Controller 禁用期间错过新意图/空意图。改为 Awake 订阅、OnDestroy 退订，禁用时持续记录事实；可选 UI 不参与核心事实投递。
- 清理：单独禁用 View 时也逐节点 ResetEffects，停止揭示闪光。

生命周期复现使用受控的 MonoBehaviour/Selector 宿主，编译执行真实 Controller/View 源码，避免进入 Unity 或变更用户场景。修复前复现「stale context restored / replacement intent missed」，修复后 3 项均 PASS；该宿主不是实机场景渲染测试。

持久复现入口：`python3 Tests/BattleFieldDisplay/run-managed-tests.py`。脚本读取当前 Unity 生成的真实编译引用，在临时目录输出程序集，不覆盖 Library DLL；运行运行时代码编译、Editor 菜单脚本编译、14 项数据/几何回归、3 项模拟生命周期检查。当前仅报告原有 CardView 两条未使用字段警告。

最终校验：场景、Prefab、配置 asset、ProjectSettings 和 Packages 均无 diff；没有添加情报面板实现。无未处理的重要审查问题。不自动提交、合并或推送，当前代码保留在 codex/battlefield-display 分支供接线与验收。

### Phase 6: 按用户要求撤回本轮代码
**Status:** complete

恢复本轮修改的 9 个已有脚本到改造前版本；移除 4 个新增显示脚本及其 meta、回归测试与命令行测试宿主。只移除由本轮新增且已为空的测试目录。不恢复或修改用户 Node.prefab、场景、GDD、.gitignore、HTML。原代码改动已额外保存到临时 zip 备份，便于恢复。
