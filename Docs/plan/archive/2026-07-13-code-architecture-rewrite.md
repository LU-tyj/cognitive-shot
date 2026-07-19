---
title: "代码架构文档重写计划"
status: done
last_updated: 2026-07-13
related: ["code-module-architecture.html", "marble_roguelite_architecture.html"]
---

## 目标

以 `~/Downloads/marble_roguelite_architecture.html` 的 UI 风格为模板，重写 `Docs/architecture/code-module-architecture.html`，内容基于 GDD v2.8 的 Cognitive Shot 架构（3 层 12 系统，Manager of Managers）。

---

## 一、GDD 需求分析

### 核心系统（从 GDD v2.8 提取）

**战斗层（Battle 作用域）：**
- **CardManager**：牌库/手牌/弃牌堆 CRUD，出牌校验（代价支付/花色匹配），卡牌效果→GameAction 翻译，Modifier 叠加，余烬进度环管理
- **BattlefieldManager**：5×5 棋盘 25 节点 InfoState，核心部署/移动/摧毁（唯一权威数据源），攻击概率判定，扫描区域解析（ScanResolver），三色叠层生命周期
- **TurnManager**：5 阶段 TurnFSM（CombatInit→Intent→Draw→Play→EnemyTurn→End），GameAction 原子操作体系，ActionQueue 统一调度，胜负条件检查
- **AIManager**：贝叶斯概率矩阵（C(25,3)=2300 布局），Utility AI 候选行动打分（读 AIProfileSO），意图数据生成

**Run 层（Run 作用域）：**
- **MapManager**：3 层 DAG 地图生成，6 种节点类型配比，路径选择与节点状态管理
- **EconomyManager**：HP 与金币收支，商店交易计价，战斗奖励结算（双向结算）
- **RelicManager**：已装备遗物运行时容器，订阅 EventBus 触发条件匹配，构造 GameAction 插队
- **RunStateManager**：跨战斗持久化数据聚合根（HP/金币/牌库/遗物/地图进度）

**表现层：**
- **CardView**：单卡 MVC（CardViewFSM 五态交互）+ 手牌 Spline 布局 + 贝塞尔箭头 + 对象池
- **BattleView**：5×5 棋盘渲染 + 三色叠层 + 核心动画 + 余烬环 UI + 意图面板 + 手动标记板
- **MapView**：肉鸽地图 UI + 节点交互 + 关卡预览模态窗口

**基础设施：**
- **EventBus**：全局发布-订阅总线
- **ObjectPool<T>**：通用对象池
- **BaseStateMachine**：通用 FSM 引擎
- **SaveService**：RunState 序列化/反序列化

### 关键架构决策（需在文档中体现）
1. 3 层单向依赖（L1 基础设施 → L2 领域层 → L3 表现层）
2. Manager of Managers 模式（GameManager 为唯一顶级入口）
3. 系统垂直内聚（数据+逻辑+事件放在一起）
4. 一切规则皆数据（ScriptableObject 驱动）
5. 效果即 Action，Action 进队列
6. EventBus 是跨系统通信的唯一通道（Enqueue 除外）
7. FSM 仅限 2 处使用（TurnFSM + CardViewFSM）

---

## 二、参考模板 UI 风格分析

`marble_roguelite_architecture.html` 的核心设计特征：

### 色彩系统
- 深色背景 `#0a0c10`，次级背景 `#111318` / `#181b22`
- 功能色：紫色（核心框架）、珊瑚色（战斗系统）、青绿色（肉鸽系统）、蓝色（UI 系统）、琥珀色
- 每种功能色配套 bg/border 变体（如 `--purple-bg: rgba(139,124,248,0.12)`）

### 排版
- 标题：`Space Mono` 等宽字体（模块名、版本号、标签）
- 正文：`Noto Sans SC` 简体中文字体
- 字号偏小（10-14px），信息密度高

### 背景效果
- CSS 网格背景（40px 网格线）
- 径向渐变光晕（紫色，固定定位）
- 滚动淡入动画（IntersectionObserver + reveal/visible class）

### 布局组件
- **Header**：badge（带脉动圆点）+ 标题（em 紫色高亮）+ meta 信息行
- **Section**：编号标签 + 标题 + 分割线
- **Tech choice bar**：左边框强调色 + 技术名 + 描述
- **架构分层图**：`.arch-wrap` > `.layer`（label + body）> `.node`（带颜色类 `.n-purple`/`.n-coral`/`.n-teal`/`.n-blue`/`.n-gray`），层间 `.layer-arrow` ↓
- **Legend**：色点 + 文字
- **Rationale cards**：网格布局，带高亮变体
- **Pattern list**：两列 grid（名称+位置 / 理由）
- **Team cards**：头像区 + 任务列表
- **Timeline**：表格式周计划
- **Risk box**：红色左边框警告

### 架构分层原因（参考文档的设计逻辑）
1. **单向依赖链**：数据→核心→战斗→肉鸽→UI，下层不引用上层
2. **并行开发**：不同层由不同程序员负责，互不踩代码
3. **战斗层最厚**：弹珠物理、技能、AI、装备、行动条互相依赖但变化频繁，拆成独立模块
4. **UI 层只订阅不持有状态**：纯展示层
5. **数据层全走 SO**：内容与逻辑解耦

---

## 三、重写方案

### 保留（Cognitive Shot 自身内容）
- 3 层 12 系统的架构内容（当前 v5.1 已正确）
- 命名规范表
- 生命周期归属树
- 系统详情卡片（职责/边界/扩展方式）
- 通信规范（直接调用 vs EventBus vs 只读查询）
- 扩展点速查表
- 典型流程示例（出牌流程 + 遗物插队流程）

### 替换（采用参考模板的 UI 风格）
- 整体 CSS 变量与色彩系统 → 用参考模板的暗色主题 + 网格背景 + 光晕
- 字体 → Google Fonts: Space Mono + Noto Sans SC
- Header 样式 → badge + 标题 + meta 信息行
- Section 样式 → 编号标签 + 分割线
- 架构分层图 → `.arch-wrap` 层叠式可视化（替换当前的 `.layer-block` 平铺式）
- Legend → 色点图例
- 架构决策理由 → rationale cards 网格（替换当前的 tenets 列表）
- 设计模式 → pattern list 两列布局
- 滚动动画 → IntersectionObserver reveal
- Footer → 参考模板的简洁 footer

### 新增（结合两者优点）
- 技术选型 section（参考模板有，当前文档无）——说明为什么选 Unity + ScriptableObject + EventBus
- 架构决策理由卡片（将当前 v5.1 的 tenets 改为 rationale cards 风格）
- 关键设计模式列表（当前 v5.1 没有，GDD 中有策略模式/ActionQueue 等可提取）

### 删除/精简
- 当前 v5.1 的系统详情卡片过多（每个系统一张），可折叠设计保留但默认折叠
- 当前 v5.1 的 callout 风格改为参考模板的 rationale-card 或 risk-box

---

## 四、文档结构（最终产出）

```
Header（badge + 标题 + meta）
01 — 技术选型（Unity + SO + EventBus + DOTween + Splines）
02 — 代码架构（3 层可视化 + Legend）
03 — 架构决策理由（rationale cards）
04 — 命名规范（table）
05 — 系统详情（折叠卡片，按 L1/L2-Battle/L2-Run/L3 分组）
06 — 生命周期归属（tree + 场景实例化）
07 — 系统间通信规范（table + 流程图 + 权限矩阵）
08 — 关键设计模式（pattern list）
09 — 扩展点速查（table）
Footer
```

---

## 待确认问题

1. 是否需要保留"团队分工"和"时间线"section？（参考模板有，当前架构文档无。Cognitive Shot 是个人项目，可能不需要）
2. 折叠卡片的默认状态：全部折叠 vs 每组的第一个展开？
3. 架构分层图是否要标注每个系统的"已实现/待实现"状态？
