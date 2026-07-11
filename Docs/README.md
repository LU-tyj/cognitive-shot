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
├── ui-mockups/                # HTML UI 演示/原型文件
├── plan/                      # Claude Code 执行时产生的任务计划与临时文件
│   └── archive/               # 已完成/过期计划的归档
└── _unsorted/                 # 无法归类的文件，待人工确认
```

## 命名规范

- **文件夹名**：全小写英文，多单词用连字符，如 `ui-mockups`、`_html-backup`
- **GDD 核心/系统文档**：`gdd/<core|systems>/<两位章节序号>-<英文主题slug>.md`，序号即为展示顺序，`/publish-gdd` 按文件名排序拼装，无需额外维护顺序
- **GDD 展示发布版**：固定为 `gdd/cognitive-shot-full-gdd.html`，唯一一份，不建立多个副本
- **代码架构文档**：`architecture/<模块>-architecture.md`，如 `architecture/save-system-architecture.md`
- **计划/过程文件**：`plan/YYYY-MM-DD-<任务简述>.md`，如 `plan/2026-07-11-refactor-inventory.md`
- **UI 演示文件**：`ui-mockups/<界面名>.html`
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
- `cognitive-shot-full-gdd.html` — GDD v2.8 展示发布版
- `timeline/README.md` — 时间计划目录说明

### architecture/
- `battlefield-node-system.md`
- `card-effect-system.md`
- `card-play-targeting-design.md`
- `card-play-targeting-implementation-order.md`
- `card-view-architecture.md`
- `event-bus-system.md`
- `object-pool-system.md`
- `systems-index.md`
- `vertical-slice-design.md`

### ui-mockups/
- `battlefield-333-mockup.html`
- `battlefield-grid-graph-mockup.html`
- `probability-matrix-model.html`

### plan/archive/
- `2026-06-10-card-play-targeting.md`
- `2026-06-11-card-play-targeting-v2-design.md`
- `2026-06-17-info-decay-pve-removal.md`
- `2026-07-08-ember-economy-model.md`
- `2026-07-09-gdd-ch1-ch2-revision-plan.md`
- `2026-07-10-economy-values.md`
- `2026-07-10-gdd-ch5-revision-plan.md`

### _unsorted/（待人工确认）
- `prototypes-turn-flow/`（CODE_FRAMEWORK.md, IMPLEMENTATION_ORDER.md, PROTOTYPE_PLAN.md）
