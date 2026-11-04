# Docs — Cognitive Shot 文档架构

## 目录结构

```
Docs/
├── README.md                  # 本文件 — 架构总览 + 命名规范 + 文件索引
├── gdd/                       # 策划向文档：面向全员阅读，基本不涉及代码实现
│   ├── cognitive-shot-full-gdd.html   # 【展示发布版】由 core/systems 源文件生成，不可手动编辑
│   ├── core/                  # 【可编辑源】整体性内容
│   ├── systems/               # 【可编辑源】具体系统
│   ├── timeline/              # 内容实现的时间计划（里程碑级别）
│   └── _html-backup/          # /publish-gdd 发布前的旧版 html 备份
├── architecture/              # 代码架构说明：技术选型、模块划分、设计模式说明
│   ├── code-module-architecture.html   # 【架构总览】3 层 12 系统，Manager of Managers
│   ├── csharp-naming-conventions.md    # 【命名规范】跨模块通用
│   ├── <module-name>/                  # 按模块分子目录（kebab-case）
│   │   └── <module>-<type>.md          # 模块架构/设计文档
├── design-tables/              # 内容设计工作台：卡牌/怪物/遗物等 Excel 设计表
├── ui-mockups/                # HTML UI 演示/原型文件
├── plan/                      # Claude Code 执行时产生的任务计划与临时文件
│   └── archive/               # 已完成/过期计划的归档
└── _unsorted/                 # 无法归类的文件，待人工确认
```

## 命名规范

- **文件夹名**：全小写英文，多单词用连字符，如 `ui-mockups`、`_html-backup`
- **GDD 核心/系统文档**：`gdd/<core|systems>/<两位章节序号>-<英文主题slug>.md`，序号即为展示顺序，`/publish-gdd` 按文件名排序拼装，无需额外维护顺序
- **GDD 展示发布版**：固定为 `gdd/cognitive-shot-full-gdd.html`，唯一一份，不建立多个副本
- **代码架构文档**：`architecture/<module>/<module>-<type>.md`，其中 type 为：
  - `architecture` — 模块的完整架构文档（类结构、设计模式、数据流）
  - `design` — 模块的详细设计规格（接口定义、交互流程、边界条件）
  - `system` — 模块的系统级说明（API、配置、验收标准）
  - 示例：`architecture/card/card-view-architecture.md`、`architecture/infrastructure/event-bus-system.md`
- **架构总览**：`architecture/code-module-architecture.html` — 唯一一份，位于 architecture 根目录，不可手动维护模块列表（由 `/update-docs` 自动扫描）
- **跨模块规范**：如 `csharp-naming-conventions.md`，位于 architecture 根目录
- **计划/过程文件**：`plan/YYYY-MM-DD-<任务简述>.md`，如 `plan/2026-07-11-refactor-inventory.md`
- **UI 演示文件**：`ui-mockups/<界面名>.html`
- **设计表格**：`design-tables/*.xlsx` — 卡牌/怪物/遗物等内容设计工作台，GDD 源文件为权威，表格定稿内容回写 GDD
- **所有 Markdown 文档头部统一加 frontmatter**：
  ```yaml
  ---
  title: 文档标题
  chapter_id: ch3               # 对应原 html 中 <h2 id="ch3"> 的锚点
  status: draft | reviewing | approved
  last_updated: YYYY-MM-DD
  last_published: YYYY-MM-DD 或 null
  related: [关联文档的相对路径]
  ---
  ```

## 文档权威关系

- `gdd/core/`、`gdd/systems/` 下的 Markdown 文件是 **【可编辑源文件】** ，日常所有内容修改、策划讨论、迭代都在这些 Markdown 文件上进行。
- `gdd/cognitive-shot-full-gdd.html` 是 **【展示发布版】** ，由 Markdown 源文件通过 `/publish-gdd` 命令生成，**不应被直接手动编辑**。
- 只有在修改"敲定"后（人工确认），才通过 `/publish-gdd` 将 Markdown 源文件的最新内容更新进 html 对应章节。
- Markdown 源文件与 html 展示版之间允许存在短暂的不一致（即 Markdown 已改但 html 还未更新），这是正常状态。`/update-docs` 会检测并提示这种不一致。

## Architecture 目录内容归属

`architecture/` 只放**代码架构文档**——描述类结构、接口契约、模块边界、设计模式、数据流。不放游戏设计内容（规则、公式、数值、玩家体验），后者属于 GDD。

| 内容类型 | 归属 | 示例 |
|---------|------|------|
| 模块的类结构 / 接口定义 / 设计模式 | `architecture/` | `card-view-architecture.md` |
| 跨系统通信协议 / EventBus API | `architecture/` | `event-bus-system.md` |
| 详细接口级设计规格（含交互流程） | `architecture/` | `card-play-targeting-design.md` |
| 游戏规则 / 公式 / 数值参数 | `gdd/` | `04-card-system.md` |
| 节点拓扑 / 扫描模型 / AI 行为模式 | `gdd/` | `03-battlefield-node-system.md` |
| 临时任务计划 / 讨论记录 | `plan/` | `2026-07-13-code-architecture-rewrite.md` |

**判断标准**：如果文档的核心价值是"代码怎么写"，放 architecture；如果核心价值是"游戏怎么玩"，放 GDD。

## 版本徽章处理

原 html 中每个小节标题旁带有版本徽章（如"v2.1 修订"、"v2.7 新增"、"已确认"），拆分时保留：

1. 在对应小节标题下用行内标记保留：`### 3.2 信息模型 [v2.5 修订]`
2. 每个小节在标题前用 HTML 注释保留锚点 id：`<!-- id: s3.2 -->`
3. `/publish-gdd` 生成 html 时将 `[vX.X 修订]` 还原为原有徽章样式

## 章节文件对照表

| 序号 | 文件 | 章节 |
|------|------|------|
| 01 | `gdd/core/01-game-overview.md` | 第一章 · 游戏概述 |
| 02 | `gdd/core/02-core-rules.md` | 第二章 · 核心规则 |
| 03 | `gdd/systems/03-battlefield-node-system.md` | 第三章 · 战场与节点系统 |
| 04 | `gdd/systems/04-card-system.md` | 第四章 · 卡牌系统 |
| 05 | `gdd/systems/05-combat-system.md` | 第五章 · 战斗系统 |
| 06 | `gdd/systems/06-roguelike-map-system.md` | 第六章 · 肉鸽地图系统 |
| 07 | `gdd/systems/07-economy-growth-system.md` | 第七章 · 经济与成长系统 |
| 08 | `gdd/core/08-decision-model.md` | 第八章 · 玩家决策模型 |

## 自定义命令

- `/publish-gdd` — 将 Markdown 源文件的最新内容发布进展示版 html
- `/update-docs` — 检测文档变更、核对命名规范、更新本 README 索引、整理 plan 目录

## 当前文件索引

### gdd/core/
- `01-game-overview.md` — 第一章 · 游戏概述
- `02-core-rules.md` — 第二章 · 核心规则
- `08-decision-model.md` — 第八章 · 玩家决策模型

### gdd/systems/
- `03-battlefield-node-system.md` — 第三章 · 战场与节点系统
- `04-card-system.md` — 第四章 · 卡牌系统
- `05-combat-system.md` — 第五章 · 战斗系统
- `06-roguelike-map-system.md` — 第六章 · 肉鸽地图系统
- `07-economy-growth-system.md` — 第七章 · 经济与成长系统

### gdd/
- `cognitive-shot-full-gdd.html` — GDD 展示发布版（2026-10-26 发布，含当前八章内容）
- `timeline/README.md` — 时间计划目录说明

GDD 八章源文件与展示版已同步，包含有效弃牌数量与代价花色关系，正文不保留版本和修改过程记录。

### architecture/
- `hybridclr/hybridclr-integration-design.md` — HybridCLR 正式接入：真实业务程序集迁移、Addressables 启动、本地补丁构建发布与失败恢复（替代独立实验方案，status: draft）
- `hybridclr/hybridclr-boundary-design.html` — HybridCLR 包体与热更新职责交互图：固定 AOT、业务 DLL、资源更新与首版随包交付（2026-11-02，建议方案，尚未迁移代码）
- `code-module-architecture.html` — 架构总览 v6.0：3 层 12 系统，Manager of Managers
- `csharp-naming-conventions.md` — C# 命名与代码组织规范（详细版）
- `infrastructure/event-bus-system.md` — EventBus 事件总线架构
- `infrastructure/object-pool-system.md` — ObjectPool 泛型对象池架构
- `infrastructure/random-manager-system.md` — RandomManager 随机数管理架构：种子 + 子系统计数、SL 重放、存档协议
- `card/card-view-architecture.md` — CardView MVC+FSM 架构设计
- `card/card-play-targeting-design.md` — 卡牌打出与目标选择详细设计（v2.0，已被 target-system-architecture.md v5.0 取代）
- `card/card-ugui-view-design.md` — 卡牌视图 UGUI 重构设计规格（v3.0，替代 card-view-architecture.md 的渲染层描述）
- `card/card-manager-architecture.md` — CardManager 卡牌生命周期与区域管理架构设计（status: reviewing）
- `card/cost-system-architecture.md` — CostSystem 代价系统架构设计：代价合法性判定（CanPlay / CanCompletePayment 静态纯函数），HandView 会话外 Playable 绿色描边 + TargetResolver 动态候选（status: reviewing）
- `card/card-cost-buff-design.md` — 临时属性修改与 Buff 来源生命周期设计及实现：OnAdd 登记、双 Responder、ActionContext 单次费用、统一提交（代码已接入，Unity 场景待验收）
- `card/card-play-action-step-design.md` — ActionStep 出牌异步步骤编排设计：IActionStep 接口、SelectCostStep/SelectTargetStep、UniTask 桥接（status: draft）
- `card/card-ui-show-panel-architecture.md` — 卡牌展示面板（CardUIShowPanel）架构：ShowCardPanel.prefab 滚动网格 + CardUI 卡牌格、池化展示、数据源无关 Open(list)（status: implemented）
- `target/target-system-architecture.md` — TargetSystem 目标选择系统架构 v5.0：背景与 Target 分离（Mask 下移）、TargetingReason 显示规则、InteractState 视图交互三态、Core 随机位移（status: reviewing）
- `infrastructure/input-ui-management-design.md` — InputManager/UIManager 交互与层级管理构思（待定，MVP 不落地，status: draft）
- `battlefield/battlefield-architecture.md` — BattleField 架构：NodeModel/NodeView/BattleFieldModel/BattleFieldView 四类两层设计
- `battlefield/battlefield-display-editor-setup.md` — 粉笔战场显示的历史手动接线方案（对应代码已撤回，待定）
- `battlefield/battlefield-display-design.md` — 战场格子交互显示设计规格：NodeView/BattleFieldView 统一接口、区域断框/引线/高光方案、扫描时间线与粉笔吹散动画（status: draft）
- `turn/turn-system-architecture.md` — 回合系统架构：TurnFSM 五状态编排、BattleManager 门面、ActionQueue
- `turn/turn-system-design.md` — 回合系统实现方案：CombatInit 部署流程、玩家回合结束 UI、敌方回合与 IntentState 占位、事件语义化（status: reviewing）
- `battle/effect-system-architecture.md` — 战斗效果执行系统架构：GameAction 异步接口、ActionQueue 双端队列 + 深度结算、反应链与 EventBus 分工（status: draft）
- `battle/card-effect-binding-architecture.md` — 卡牌效果装载架构：IEffect/EffectPayload 效果实例（SerializeReference 内嵌）→ GA 装配、CardModel 运行时副本、ITargetExpander 展开注入（status: implemented）
- `battle/buff-system-architecture.md` — Buff 系统架构：BuffDataSo 双响应器（触发/寿命）、MaxStack 叠加合并、BuffEventDataSo 配对表 + BuffEventHandler 反射订阅（status: implemented）
- `battle/buff-system-demo.html` — Buff 系统交互演示：需求案例步进演示、Dispatch 六步管线动画、触发机制链与现有代码折叠
- `enemy/enemy-ai-system-architecture.md` — 敌方 AI 系统架构：意图嵌套树（IntentChain/TriggerBranch）、IIntentResolver 目标选择、ProbabilityManager 概率矩阵、EnemyAIRuntime 运行时（诚实原则 pending 延迟应用）（status: implemented）
- `player/player-controller-architecture.md` — PlayerController 玩家实体架构：属性 + Buff 持有边界（对标 EnemyController）、三层初始化协议（实体/战斗/Run）、不持有卡牌的 GDD 依据（status: implemented）

> **关于 `csharp-naming-conventions.md` 与 `Assets/Scripts/README.md` 的关系**：
> - `Docs/architecture/csharp-naming-conventions.md` 是**详细规范**——收录完整的九类命名与代码组织规则、反例/正例对照、团队待定项
> - `Assets/Scripts/README.md` 是其**速查表**——仅保留最高频的大小写对照表、成员排列顺序、常见反例正例
> - 所有新增规则应写入详细规范文档；速查表仅同步摘要，**不要在速查表中直接添加长内容**以避免两处不一致

### design-tables/
- `game-design-tables.xlsx` — 内容设计工作台：`卡牌`（已含 v2.7 初始牌组 8 种卡）/ `怪物` / `遗物` / `说明` 四个 sheet，带下拉校验

### ui-mockups/
- `battlefield-ui-demo.html` — 5×5 棋盘 + 三色叠层 UI 演示
- `battlefield-chalk-preview.html` — 黑白粉笔战场交互提案：外置情报簿、独立扫描符号、区域联动、重叠压力与回合末吹散（视觉原型）
- `card-ui-demo.html` — 卡牌 UI 演示（代价表达 / 花色显示 / 余烬环）

### plan/
- `2026-11-03-hybridclr-implementation-record.md` — HybridCLR 实施与验收记录：程序集/资产迁移、正式构建发布与实测证据；V2 已下载待重启，余下验收交接用户
- `2026-11-03-hybridclr-implementation-prompt.md` — 下一段对话的 HybridCLR 正式接入代码实现提示词
- `2026-10-30-card-addressables.md` — CardDataBase 启动加载、Id 查询、图片 Addressables 与预制体迁移及验证记录
- `2026-10-27-core-buffs-card-data.md` — 核心绑定 Buff 扩展、工作簿 8 卡构建、Unity 实机验证与工作簿→资产核对记录
- `2026-10-27-battlefield-overlay-redesign.md` — Node 本地显示与 BattleField 全局扫描/意图/选区/特效层的重设计（待实施）
- `2026-10-27-battlefield-display-code-implementation.md` — 战场显示代码实施与验证历史（代码已按用户要求撤回）
- `2026-10-27-battlefield-display-implementation.md` — 第一版战场粉笔视觉的 Unity 接入构思、接口与分阶段验收（status: draft）
- `2026-10-27-battlefield-chalk-preview.md` — 战场粉笔视觉原型设计取舍与交互验证记录
- `2026-10-27-ember-retrieve-implementation.md` — Ember 按钮选牌取回实施、场景接线与 Unity 集成验证记录
- `2026-10-26-gdd-cost-rules-cleanup.md` — GDD 代价规则补充、正文清理与校验记录
- `2026-10-26-card-cost-buff-design.md` — 本次设计讨论、用户修订与校验记录
- `2026-10-26-card-modifier-implementation-prompt.md` — 按最新约束整理的下一轮代码实现提示词
- `2026-10-26-card-modifier-implementation.md` — 卡牌 Modifier 实施、验证证据与 Unity 验收限制

### plan/archive/
- `2026-06-10-card-play-targeting.md`
- `2026-06-11-card-play-targeting-v2-design.md`
- `2026-06-17-info-decay-pve-removal.md`
- `2026-07-08-ember-economy-model.md`
- `2026-07-09-gdd-ch1-ch2-revision-plan.md`
- `2026-07-10-economy-values.md`
- `2026-07-10-gdd-ch5-revision-plan.md`
- `2026-07-13-architecture-redesign.md`
- `2026-07-13-code-architecture-rewrite.md`
- `2026-07-27-battlefield-skeleton.md`
- `2026-08-10-turn-system-design.md`
- `2026-08-13-turn-system-implementation.md`
- `2026-08-21-target-selector-revision.md`
- `2026-09-08-effect-system-implementation.md`
- `battlefield修改汇总.md`

### _unsorted/
- （当前为空，无待分类文件）
