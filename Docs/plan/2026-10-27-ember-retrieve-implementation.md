---
title: Ember 选牌取回实施计划与验证记录
status: approved
last_updated: 2026-10-27
last_published: null
related: [../architecture/card/card-manager-architecture.md, ../gdd/core/02-core-rules.md]
---

# Ember 选牌取回实施计划

**Goal:** 点击按钮，在 Ember 大于等于可配置费用时展示 ShowCardPanel，选择一张消耗牌放回手牌，成功才扣费。

**Architecture:** BattleManager 暴露费用和可取回状态，EmberManager 负责计数与扣费，CardManager 保持区域转移职责。通用展示面板提供可选选牌回调，EmberRetrieveController 负责按钮、面板实例和取消。

**Tech Stack:** Unity 6、uGUI、Input System、现有事件总线与对象池。

**Spec:** 本聊天已确认方案；比较符为 `>=`，默认费用 4，每次取回一张，成功后关闭，右键取消不扣费。

## Global Constraints

- 在当前工作区现有未提交实现上增量修改，保留原有改动，不创建不含这些依赖的新工作树。
- 文档仅放在 Docs；不修改或发布 GDD。
- 普通卡牌浏览仍然只读，选牌功能仅在显式传入回调时启用。
- 非玩家行动阶段、手牌满、出牌/行动结算中、牌已离开弃牌堆均拒绝取回。
- 无需再次请求方案批准；用户已授权本聊天内实现。不创建提交。

## Review Focus

- 恰好够费必须成功；不足、无候选和满手牌均不扣费。
- 运行时费用变化需同时影响按钮和实际扣费。
- 区域变化事件中的重入不得额外取牌或重复扣费。
- 池化卡牌格不保留上次的点击回调或悬停缩放。
- 面板取消、回合结束、控制器禁用和销毁均清理会话与遮罩。

## Task 1: 可配置费用和取回边界

**Files:** EmberManager.cs、BattleManager.cs；Tests/CardModifiers 的现有独立域测试。

**Interfaces:** `EmberManager.RetrieveCost`、`EmberManager.CanRetrieve`；`BattleManager.RetrieveCost`、`BattleManager.CanRetrieveCards`、现有 `TryRetrieveCard(int)`。

- [x] 先增加费用、恰好支付、失败无副作用、重复取回和重入测试，运行并确认新行为尚未实现。
- [x] 默认费用 4，Inspector 与脚本均可修改，费用至少 1；成功扣除本次校验的费用。
- [x] BattleManager 同时检查行动权限、行动队列、出牌忙碌、手牌容量和候选。
- [x] 运行 `python3 Tests/CardModifiers/run.py`，期望全部通过。

## Task 2: 通用面板的可选点击回调

**Files:** CardUIView.cs、CardUIViewPool.cs、CardUIShowPanelView.cs、CardUIShowPanelController.cs。

**Interfaces:** `Open(cards)` 保留；增加 `Open(cards, Action<int>)` 和 `Closed` 通知；`CardUIView.CardId`、`SetSelectionHandler(Action<int>)`、`ResetInteraction()`。

- [x] 通过真实面板类的交互测试覆盖只读浏览、左键选牌、右键忽略、重绑回调、关闭后失效。
- [x] 沿用现有网格和对象池，回收时清理回调与 tween，关闭不留下会话。
- [x] 使用已安装 Unity 引用程序集运行 `python3 Tests/CardModifiers/compile_unity.py`，期望无编译错误。

## Task 3: 按钮入口和可复用弹层

**Files:** 新增 Gameplay/Battle/EmberRetrieveController.cs 及 meta；新增 Editor 菜单接线工具（若现有场景无对应按钮）。

**Interfaces:** `OpenPanel()`、`ClosePanel()`；序列化按钮、ShowCardPanel prefab、Canvas 和可选 Ember 文本。

- [x] 打开前与选牌时都检查当前条件；创建一次面板，后续复用；全屏遮罩拦截下层输入。
- [x] 右键、外部关闭、回合失效和禁用均关闭且不扣费；重复点击只能成功一次。
- [x] 提供可直接使用的场景接线方式，记录设置与运行时修改费用的方法。
- [x] 运行完整域测试和 Unity 引用编译，审查差异并记录实际可验证范围。

## Pre-flight

Task 1 → Task 3：控制器读取 `BattleManager.CanRetrieveCards` 并调用 `TryRetrieveCard(int)`，费用来自同一 BattleManager。

Task 2 → Task 3：面板 `Open(cards, Action<int>)` 负责展示和事件转发，取回控制器负责规则与成功后关闭。

## 验证记录

- 原有独立域测试基线：65 passed / 0 failed。
- 新增费用、原实例移动、恰好支付、不足、满手牌、重复取回、同步事件重入、回合结束、快照与旧回调失效、真实卡牌格左键/右键与回收清理测试；完整结果：76 passed / 0 failed。
- 运行时及编辑器脚本均使用 Unity 6.2.10f1 的已安装引用程序集编译通过；仅原有 CardView 两处未使用字段警告。
- 通过 Unity 菜单实际创建并保存 BattleScene 的 EmberRetrieveButton，关联 ShowCardPanel prefab、TopUICanavas、按钮和 EmberText。位置避开右侧既有牌堆计数。
- 独立审查发现低层 Canvas 排序问题，现已修正：每次打开按当前显示器所有独立排序 Canvas 的 sorting layer/value 与 order 选顶层，再放置模态 Canvas；复审通过。
- 在真实 Unity Play Mode 执行 Tools → Cognitive Shot → Verify Ember Retrieval (Play Mode)：最终 PASS。覆盖实际 prefab 首次创建、按钮启用、中心遮罩及卡牌射线命中、真实 Input System 右键取消、复用、点击原实例入手牌、HandView 刷新、重复点击不扣费、费用运行时变化、禁用与外部关闭、提交期间门控及满手牌。
- 初期集成检查在意图阶段 1.5 秒完成前、或 UI Update/首帧布局前过早断言；已改为等待真实玩家回合与 LastPostLateUpdate 后检查，最终整套通过。
- 测试期间脚本热重载曾清空非序列化管理器状态；已退出后重新进入 Play Mode 验证，未改动既有管理器热重载行为。
- 测试期间出现原有 LiberationSans SDF 缺少中文字形警告；本次不修改字体配置。
- 已退出 Play Mode，临时测试卡牌、余烬与费用修改未保存。


## 使用方式

BattleScene 已接线，可直接 Play。玩家回合中 Ember 达到费用且手牌未满时，点击 Ember 按钮，左键选一张弃牌取回，右键取消。

费用：Inspector 中 BattleManager → Retrieve Cost，默认 4，最低 1；脚本调用 `BattleManager.Instance.RetrieveCost = 3;` 可运行时修改。

其他场景：Tools → Cognitive Shot → Setup Ember Retrieval 创建/定位按钮并完成引用；再次运行会恢复默认右侧位置。已有按钮也可手动挂 EmberRetrieveController，配置 Button、Panel Prefab、Canvas、可选 Ember Text；脚本自动监听按钮，无需额外配置 OnClick。

集成检查只允许 Play Mode，改变临时战斗数据，检查后退出 Play 即恢复场景。
