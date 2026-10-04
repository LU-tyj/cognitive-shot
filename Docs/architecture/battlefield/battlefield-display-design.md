---
title: 战场格子交互显示设计规格
status: draft
last_updated: 2026-09-27
last_published: null
related:
  - Docs/gdd/systems/03-battlefield-node-system.md
  - Docs/architecture/battlefield/battlefield-architecture.md
  - Docs/architecture/enemy/enemy-ai-system-architecture.md
---

# 战场格子交互显示设计规格

## 1. 概述

本文档定义战场格子的交互显示设计：视觉原则、节点标记、区域级效果（断框/引线/高光/粒子）、扫描与回合结束动画时间线，以及 NodeView / BattleFieldView / ScanIconPanel 的统一接口契约。

现有问题与设计目标：

| 问题 | 目标 |
| ---- | ---- |
| 节点颜色状态过多（侦测/悬停/选中/合法/意图/组高亮共用底色，颜色互相竞争） | 单节点单状态 + 局部标记（断框/色点/图标），基础底色恒白 |
| 扫描区域整格填色，多个区域难以区分 | 扫描常驻视觉收敛为左上角色点 + 右上角面板图标 |
| Badge 悬浮于战场重心，遮挡节点影响点击 | Badge 外置到右上角面板，引线只在悬浮时出现 |
| NodeView/BattleFieldView 接口零散，多源 push 存在顺序依赖 | 统一接口：BattleFieldView 派生计算后 push，NodeView 纯渲染 |

### 1.1 核心视觉原则

| #   | 原则                           | 说明                                                         |
| --- | ------------------------------ | ------------------------------------------------------------ |
| 1   | **单节点单状态**               | 同一时刻一个节点只显示一个"主状态标记"，优先级：摧毁 > 选中/悬浮 > 扫描 > 基础 |
| 2   | **信息分区**                   | 战场 = 操作区（即时信息）；右上角 = 归档区（可查阅信息）     |
| 3   | **减少整格变色，增加局部标记** | 扫描/摧毁不用整格填色，用角标和中心图标表达                  |
| 4   | **常驻淡显 + 悬浮增强**        | 关联线索（引线/色点）常驻低透明度显示，悬浮时才增强          |
| 5   | **情报过期 = 粉笔吹散**        | 回合结束扫描消失，用"粉笔粉尘飞散"隐喻传达"信息有保质期"     |

---

## 2. 节点视觉规格

### 2.1 节点基础设计

| 项目 | 规格                                         |
| ---- | -------------------------------------------- |
| 形状 | 空心正方形，粉笔手绘风                       |
| 颜色 | 白色（恒白，不参与任何状态变色）             |
| 线宽 | 2-3px（1080p 基准）                          |
| 抖动 | **整网格共享顶点抖动相位**，不是每节点独立抖 |
| 底色 | 无（填充色只留给"摧毁"与瞬态闪光）           |
| 纹理 | 边缘 1-2px 颗粒感，中心保持干净              |

侦测状态（InfoState.Detected）不再有任何节点级视觉——侦测信息由扫描色点与面板图标承载：黄点回合结束吹散（信息保质期），绿点常驻（长期记忆）。GDD ch3 需同步修订。

### 2.2 节点上的信息标记

| 信息类型             | 位置           | 视觉                                                      | 备注                                                         |
| -------------------- | -------------- | --------------------------------------------------------- | ------------------------------------------------------------ |
| **己方核心数量**     | 节点正中央     | 白色数字，字号 ≥ 节点内边距 50%                           | 0 个核心不显示数字                                           |
| **扫描覆盖标记**     | 节点左上角     | 小色点，两种不同 Sprite 的 Icon，MVP 阶段用不同颜色的色点 | **不显示扫描次数**，只显示类型；多扫描同节点只保留一个点（绿 > 黄） |
| **敌方 Intent 标记** | 节点中心略偏上 | 红色描边瞄准镜图标                                        | 留在战场，不外置（即时威胁信息）                             |
| **未命中摧毁**       | 节点中央       | 红色空心圆 + 节点线条变灰 + 10% 红填充                    | 节点永久退出，不可再交互                                     |
| **命中摧毁**         | 节点中央       | 红色叉叉 + 节点线条变灰 + 10% 红填充                      | 同上                                                         |

---

## 3. 区域级视觉规格

### 3.1 四角断框（选中/悬浮）

| 项目       | 规格                                                         |
| ---------- | ------------------------------------------------------------ |
| 形状       | 包围盒四角断框，每段长度 = 包围盒短边 25%                    |
| 颜色       | 暖金 #E8B84B（避免纯金的塑料感）                             |
| 包围盒     | **BattleFieldView 统一计算网格对齐包围盒**，不是每节点画一个框 |
| 悬浮态     | 60% 亮度                                                     |
| 选中态     | 100% 亮度 + 1-2px 外发光（无呼吸动画）                       |
| 实现       | Shader SDF 圆角矩形边框，按角点距离裁剪输出四角；"从中心向外生长"动画 = shader 进度参数 |
| 十字形区域 | 包围盒略大于实际选中（四角覆盖虚空区），接受此方案            |

### 3.2 区域边框生成算法（连通分量 + 包围盒）

```
输入: 区域节点 ID 集合（任意形状：十字/扇区/多格离散…）
  ↓
① 4-邻接 BFS 把区域拆成连通分量（O(N)）
② 每个分量求 min/max row/col → 网格对齐包围盒（格坐标 → Canvas 坐标）
③ 每个包围盒 = 1 个断框 quad（SelectionFrame，池化）
```

- 拆连通分量是必需的：多格离散选择（如任选两个不相邻节点）若不拆分，包围盒会罩住未选节点。
- 十字形是单个连通分量 → 1 个包围盒断框，四角覆盖虚空区（上表已接受）。
- V2 可选：轮廓角点括号（沿区域边界追踪凸角，各画一小段括号）——精确贴合十字形，需正交多边形轮廓追踪，MVP 不做。

### 3.3 区域高光与粉笔斜线扫过

由 BattleFieldView 的 RegionHighlightLayer 实现，**单个 quad + 自定义 UI shader**（不进 NodeView——高光跨多格，区域几何只有 BattleFieldView 有）：

```
shader 输入: _CellMask (int, 25 位位掩码) + _SweepProgress (0~1) + _SweepDir + 格尺寸/间距
片段: uv → 格坐标 → 不在掩码内 discard
     像素在扫过进度线之前 discard      ← 形成"大矩形被遮罩限制在区域内 + 斜线扫过"
```

一个 shader 同时解决"区域高光遮罩"和"斜线扫过"两个需求（斜线边缘用噪声纹理做粉笔颗粒感）；十字形区域按 §5.2 改垂直扫过 = `_SweepDir` 参数。备用方案（不写 shader）为 Unity Mask + 每节点白色 quad 做遮罩子物体——但断框本来就要写 SDF shader，风格一致、quad 数少，采用 shader 方案。

### 3.4 引线（Leader Line）

| 状态           | 样式                                                         |
| -------------- | ------------------------------------------------------------ |
| 常驻（无悬浮） | 不显示                                                       |
| 悬浮时         | 2px 实线，80% 透明度，与对应 Icon 同色，二次贝塞尔曲线连接到区域几何重心 |
| 穿越节点时     | 引线放到节点渲染层之下（LeaderLineLayer 在 GridContainer 之下）；若不可避免跨过数字，经过节点时降至 10% 透明度做断点效果（polish 期） |

### 3.5 粉笔粉尘粒子

| 项目       | 规格                                                        |
| ---------- | ----------------------------------------------------------- |
| 粒子方向   | **向上偏外 30-60° 扇形**（不是四散炸开）                    |
| 粒子数量   | 每点 4-6 个；**全场上限 60 个**，超出只对重心附近节点做粒子 |
| 实现       | ParticleLayer 下的 ParticleSystem，参数集中于 BattleFieldConfig |

---

## 4. 右上角 Icon 面板（Badge 外置）

### 4.1 面板布局

| 项目 | 规格                                                         |
| ---- | ------------------------------------------------------------ |
| 位置 | 战场右上角，垂直列表向下堆叠                                 |
| 槽位 | 48×48px，新 Icon 飞入时已有 Icon 整体上移让位（0.25s EaseOut） |
| 分组 | 上组 = Persistent（绿）；下组 = Ephemeral（黄）；组间 1px 粉笔虚线分隔 |
| 上限 | 最多显示 5 个，超出折叠为"..."，点击展开侧边抽屉（polish 期） |

### 4.2 Icon 设计

| 元素 | 说明                |
| ---- | ------------------- |
| 外形 | 手绘小纸片/小徽章   |
| 外围 | 颜色小方块（黄/绿） |
| 中心 | 数字（核心总数）    |

### 4.3 悬浮联动四件套（0.2s EaseOut）

| #   | 目标          | 效果                                                         |
| --- | ------------- | ------------------------------------------------------------ |
| 1   | 被悬浮的 Icon | 放大 1.1x + 100% 不透明 + 金色描边                           |
| 2   | 面板其他 Icon | 降至 40% 不透明                                              |
| 3   | 战场对应区域  | 四角金色断框出现 + 区域内节点色点呼吸（1.0→1.15→1.0，**只循环 1 次**） |
| 4   | 引线          | 显示，连到区域重心                                           |

---

## 5. 动画时间线

### 5.1 扫描动画主时间线（总 1.1s）

| 时间 | 事件                                                         | 时长  | 缓动        |
| ---- | ------------------------------------------------------------ | ----- | ----------- |
| 0.0s | 卡牌落地，扫描区域节点依次亮起（左→右，上→下）               | 0.4s  | Linear      |
| 0.2s | 包围盒四角断框从中心向外生长                                 | 0.3s  | EaseOut     |
| 0.4s | 斜线填充从左上角扫过（区域高光 + 位掩码 shader）             | 0.35s | Linear      |
| 0.6s | Badge 在区域重心弹出（0→1.1→1.0 弹性缩放）                   | 0.3s  | EaseOutBack |
| 0.8s | Badge 沿贝塞尔曲线飞向右上角槽位（缩放 1.0→0.8）             | 0.4s  | EaseInOut   |
| 0.9s | 包围盒淡出 + 斜线消失（**与 Badge 飞行并行**）               | 0.25s | EaseIn      |
| 1.0s | 节点左上角小色点"点一下"出现（0→1 缩放）                     | 0.15s | EaseOut     |
| 1.1s | Badge 落位，其他 Icon 上移让位                               | 0.25s | EaseOut     |

### 5.2 边界情况

| 场景                         | 处理                                                         |
| ---------------------------- | ------------------------------------------------------------ |
| 一回合多张侦察牌             | 排队执行（间隔 0.3s）；或第二张起简化为"Badge 快速飞入"（0.3s，跳过完整动画） |
| 十字形区域                   | 斜线填充改为垂直扫描线                                       |
| Badge 飞行中玩家点"结束回合" | 飞行动画加速完成（0.1s），**不中断**                         |
| 扫描节点被摧毁               | 节点色点淡出，Icon 数字自动重算；重算为 0 时 Icon 淡出消失   |
| 动画中玩家点击               | 忽略输入；"结束回合"按钮点击后立即置灰                       |

### 5.3 回合结束的扫描消失（粉笔吹散，总 0.6s）

**回合结束 ≠ 消失，= 情报被风吹散。** 视觉锚定 GDD 支柱二"信息有保质期"。

| 时间         | 事件                                                      | 时长  | 缓动      |
| ------------ | --------------------------------------------------------- | ----- | --------- |
| 0.0s         | 所有黄色小点先短暂闪一下（100%→130%→100%）                | 0.15s | EaseInOut |
| 0.1s         | 黄色小点碎裂为 4-6 个粉尘粒子，向**上方 30-60° 扇形**飞散 | 0.5s  | EaseOut   |
| 0.1s（并行） | 面板中黄色 Icon 向下滑落 -8px 同时淡出                    | 0.45s | EaseIn    |
| 0.3s         | **Intent 阶段开始淡入**（与粉尘动画重叠，并行不串行）     | —     | —         |
| 0.6s         | 结束                                                      | —     | —         |

关键细节：绿色 Icon **不动**——形成"绿色留下来"的对比；无 Ephemeral 扫描时跳过粉尘动画直接进入 Intent。

### 5.4 己方核心交换动画

| 项目     | 规格                                                         |
| -------- | ------------------------------------------------------------ |
| 语义     | 选择两个节点，**交换核心配置**（不是"移动核心"）             |
| 动画     | N1 数字缩小淡出 → N2 数字放大淡入                            |
| 重叠     | 两段动画**重叠 0.1-0.15s**，避免卡顿感                       |
| 玩法影响 | 支持堆核（A=2,B=0 → A=0,B=2）；**不支持部分移动**（需策划确认） |

实现：交换触发 `NodesChanged[a,b]`，同帧两个节点各自执行数字淡出/淡入动画，自然重叠，无需专门的交换动画编排。

---

## 6. 敌人 Intent 显示

| 项目             | 规格                                          |
| ---------------- | --------------------------------------------- |
| 位置             | **留在战场**，节点上红色瞄准镜图标（不外置）  |
| 悬浮节点         | 显示文字气泡"敌方将攻击此处"（polish 期）     |
| EnemyDisplay同步 | 悬浮敌人意图显示组件时，重新显示目标节点意图图标并高亮 |
| 设计原则         | 显示 WHAT（打哪里），隐藏 WHY（为什么打这里） |

`EnemyIntentDisplay` 的调用从 `SetIntentTint(nodeId, Color?)` 改为 `BattleFieldView.SetNodeIntent(nodeIds, IntentType?)`。

---

## 7. 关键决策

### 7.1 四角断框全部由 BattleFieldView 渲染

单节点框 = 1 格包围盒，与多节点区域框共用同一套 SDF 断框 shader + 对象池。管线唯一，NodeView 无框子物体——与"BattleFieldView 统一计算网格对齐包围盒"原则一致。

### 7.2 NodeView 为哑组件，BattleFieldView 派生计算后 push

NodeView 只渲染、不读 Model、不做优先级判断。所有 Model 派生值（己方核心数、摧毁状态、有效叠层）由 `BattleFieldView.RefreshNode(nodeId)` 计算后 push 细粒度 setter。单节点单状态优先级规则集中一处，瞬态与派生状态统一走 BattleFieldView 门面，消除多源 push 的顺序依赖。

### 7.3 会话态视觉：选择掩罩语义

目标选择会话中，非法节点整体压暗（实现 = NodeView.Content CanvasGroup alpha 降低，即"落在选择掩罩之下"的视觉语义）；合法节点保持常态亮度。悬浮 = 对应区域断框 60% 亮度，点击选中后断框加深至 100% + 外发光。会话期间无任何染色。

### 7.4 侦测灰移除

InfoState.Detected 不再驱动节点变色，基础节点恒为白色空心。侦测信息改由扫描色点 + 面板图标数字承载。GDD ch3 需同步修订。

### 7.5 引线逻辑在 BattleFieldView 内，面板独立为 ScanIconPanel

引线不单设"接线管理器"——只有悬浮联动一个消费者，区域重心、Icon 位置、scanGroup 映射全在 BattleFieldView 手中。但右上角面板独立成新组件 `ScanIconPanel`：槽位排列/飞入让位/折叠溢出/悬浮事件归它；战场侧联动四件套（断框 + 色点呼吸 + 引线）由 BattleFieldView 订阅其 `OnIconHovered/OnIconExited` 事件完成（沿用 Badge.OnHovered 模式）。

### 7.6 BattleFieldView 职责 = 视觉协调者

BattleFieldView 从"纯被动视觉层"升级为"视觉协调者"：仍然不写 Model、不订阅 EventBus、不做玩法判断（数据变更照旧由 Controller 调用进入），但主动承担纯视觉编排——订阅自己子组件（ScanIconPanel/Badge）的 C# hover 事件、编排扫描动画时间线（DOTween Sequence）、播放粉笔吹散粒子、目标选择悬停轮询（输出改为断框）。

### 7.7 核心交换（模型层）

| 变更 | 说明 |
| ---- | ---- |
| `BattleFieldModel.SwapCores(int a, int b)` 新增 | 交换两个 NodeModel 的核心列表，双方广播 NodeCoreChange → 扫描计数自动重算（复用现有链路） |
| `NodeModel.HadCoreWhenDestroyed` 新增 | `Destroy()` 清核心前快照——`SetDestroyImage(hasCore)` 的数据来源 |
| `MoveCore` 移除 | 被 SwapCores 取代（待策划确认"不支持部分移动"） |
| `InfoState` 不随交换 | 节点保留自己的侦测史：对手仍相信核心在原节点 → 天然 bluff 空间（待策划确认） |

---

## 8. GameObject 层级

```
NodeView (RectTransform + NodeView 脚本)
├── Border (Image)                ← 粉笔空心框，恒白，不参与状态变色
├── Fill (Image)                  ← 填充：摧毁 10% 红 / 扫描亮起闪光（瞬态）
└── Content (CanvasGroup)         ← 会话压暗作用于整体
    ├── CoreCount (TMP_Text)      ← 中央数字（核心数量）
    ├── ScanDot (Image)           ← 左上角小色点（黄/绿）
    ├── IntentIcon (Image)        ← 中心偏上，红色瞄准镜
    └── DestroyIcon (Image)       ← 中心，红叉/红空心圆
```

（无 NodeSelectionFrame——单节点框由 SelectionFrameLayer 以 1 格包围盒统一渲染。）

```
BattleFieldView (RectTransform)
├── GridContainer                         ← 只放 NodeView
│   └── [25 × NodeView]
├── LeaderLineLayer                       ← 引线渲染层（GridContainer 之下，渲染在节点下方）
├── RegionHighlightLayer                  ← 区域高光/斜线扫过（位掩码 shader quad，池化）
├── SelectionFrameLayer                   ← 四角断框（SDF shader quad，池化）
├── ParticleLayer                         ← 粉笔粉尘粒子系统（ParticleSystem）
└── ScanIconPanel (右上角独立面板)         ← Icon 列表，独立 RectTransform 锚定右上角
    ├── PersistentGroup
    │   └── [Icon Slots]
    └── EphemeralGroup
        └── [Icon Slots]
```

---

## 9. 接口契约

命名规则：**调整用 Set，开关/添加用 Apply**。沿用现有类型名（OverlayType，不新建 ScanType）。

### 9.1 NodeView —— 哑组件

只渲染，不读 Model、不做优先级判断。所有方法为 void。

| 方法 | 参数类型 | 返回 | 作用 |
| ---- | -------- | ---- | ---- |
| `SetSize(float size)` | float | void | 设置格子尺寸（沿用现有） |
| `SetColor(Color color)` | Color | void | 设置线条+填充色（摧毁 = 灰线 + 10% 红填充；常态 = 白线无填充） |
| `SetCoreCount(int count)` | int | void | 中央核心数字；<=0 隐藏；数值变化时旧数字淡出（0.15s）、新数字延迟 0.05~0.1s 淡入（两节点交换时自然重叠 0.1~0.15s） |
| `SetScanIcon(OverlayType? type)` | OverlayType? | void | 左上角扫描色点；null 隐藏；出现时"点一下"缩放（0→1，0.15s EaseOut）。绿 > 黄优先级由调用方用 GetEffectiveOverlay 解析 |
| `SetIntentImage(IntentType? type)` | IntentType? | void | 中心偏上红色瞄准镜；null 隐藏；出现时 pop 动画 |
| `SetDestroyImage(bool hasCore)` | bool | void | 摧毁图标：命中 = 红叉，未命中 = 红空心圆 |
| `SetInteractState(InteractState state)` | InteractState | void | 沿用 ITargetView：Dimmed = Content 整体压暗（CanvasGroup alpha），Highlighted/Normal 保持常态亮度；点击照发事件，合法性由 adapter 校验 |
| `SetTargetingContext(TargetingSessionContext ctx)` | TargetingSessionContext | void | 沿用 ITargetView |
| `PlayScanDotBreath()` | — | void | 色点呼吸 1.0→1.15→1.0 一次（Icon 悬浮联动用） |
| `PlayRevealFlash()` | — | void | 扫描时间线"节点依次亮起"：填充短暂闪白后淡出 |

废弃接口（目标接口不再提供）：`SetFocused` / `ShowGroupOutline`（由区域断框取代）、`SetIntentTint`（由 SetIntentImage 取代）、`SetOverlayImage`（由 SetScanIcon + 区域层取代）、`RefreshVisuals`（由 BattleFieldView.RefreshNode 取代）。

### 9.2 BattleFieldView —— 视觉协调者

Controller / EnemyIntentDisplay 的调用入口。

| 方法 | 参数类型 | 返回 | 作用 |
| ---- | -------- | ---- | ---- |
| `Initialize(BattleFieldModel model, int localPlayerId)` | BattleFieldModel, int | void | 注入 Model、建网格、建各层与 ScanIconPanel（沿用） |
| `RefreshNode(int nodeId)` | int | void | 从 Model 派生单节点全部常态视觉后 push（派生规则见 §9.5） |
| `RefreshBadgeCounts(int[] groupIds)` | int[] | void | 转发 ScanIconPanel.UpdateCount（沿用，目标换面板） |
| `AddScanOverlayVisual(int scanGroupId, OverlayType type, int coreCount, NodeModel[] nodes)` | int, OverlayType, int, NodeModel[] | void | 扫描动画时间线（§5.1，DOTween Sequence 编排）：节点依次亮起 → 断框生长 → 斜线扫过 → Badge 重心弹出 → 贝塞尔飞入面板 → 色点点入。一回合多张牌排队（0.3s 间隔），排队时简化为快速飞入 |
| `ClearOverlayVisuals(OverlayType type, int[] clearedGroupIds, int[] affectedNodeIds)` | OverlayType, int[], int[] | void | Ephemeral：粉笔吹散（色点闪烁 → 粒子向上扇形飞散 + 面板图标滑落淡出，§5.3）；Persistent：淡出；之后 RefreshNode 受影响节点 |
| `ShowRegionFrame(NodeModel[] nodes, FrameState state)` | NodeModel[], FrameState | void | 区域四角断框：连通分量 → 包围盒 → 断框 quad（池）；state = Hover（60% 金）/ Selected（100% 金 + 发光）/ Off。区域含摧毁节点照常画框 |
| `SetNodeIntent(int[] nodeIds, IntentType? type)` | int[], IntentType? | void | 敌人意图图标（替换 SetIntentTint）：转发 NodeView.SetIntentImage |
| `EnterTargetMode(TargetingSessionContext ctx)` | TargetingSessionContext | void | 沿用：非法节点压暗、合法常态 |
| `OnValidSetChanged(TargetingSessionContext ctx)` | TargetingSessionContext | void | 沿用：刷新压暗集 |
| `ExitTargetMode()` | — | void | 沿用：恢复常态、清理断框 |

内部（私有）编排：断框 quad 池、区域高光 quad 池、引线池、粒子系统（全场上限 60）、Icon 悬浮联动四件套（0.2s EaseOut）、`PlayChalkDispersion()`、Update 悬停轮询（输出 = ShowRegionFrame 预览）。

废弃接口：`SetNodeOverlay` / `ClearNodeOverlay` / `RefreshNodeOverlay`（并入 RefreshNode）、`SetIntentTint`（由 SetNodeIntent 取代）、ScanAreaOverlay 组件与对象池、Badge 对象池（移入 ScanIconPanel）。

`FrameState` 枚举（新增）：`Off` / `Hover` / `Selected`。

### 9.3 ScanIconPanel —— 新组件（右上角）

| 方法 | 参数类型 | 返回 | 作用 |
| ---- | -------- | ---- | ---- |
| `AddIcon(int scanGroupId, OverlayType type, int coreCount, Vector2 flyFromCanvasPos)` | int, OverlayType, int, Vector2 | void | 图标沿贝塞尔从战场重心飞入落位（0.4s EaseInOut，缩放 1.0→0.8）；已有图标上移让位 0.25s EaseOut。上限 5 个，超出折叠为"..." |
| `UpdateCount(int scanGroupId, int coreCount)` | int, int | void | 数字更新 + DOPunchScale 弹跳；归零图标淡出移除 |
| `RemoveIcon(int scanGroupId, bool animate)` | int, bool | void | Ephemeral 滑落 -8px 淡出（与粉尘并行）；Persistent 淡出 |
| `OnIconHovered` | event Action\<int\> | — | 悬浮事件（传 scanGroupId）→ BattleFieldView 联动四件套 |
| `OnIconExited` | event Action | — | 离开事件 → 联动复位 |

`Badge` 类保留现有名称，改为面板内图标项（沿用 Initialize / UpdateCount / OnHovered / OnExited 模式），尺寸 48×48。

### 9.4 新增视觉组件（池化，由 BattleFieldView 管理）

| 类 | 职责 |
| ---- | ---- |
| `SelectionFrame` | 断框 quad：Setup(包围盒 rect, 亮度/状态) + 生长动画（shader 进度） |
| `RegionHighlight` | 区域高光 quad：Setup(位掩码, 颜色, 扫过方向) + SetSweepProgress / PlaySweep |
| `LeaderLine` | 引线：Setup(起终点, 颜色, 透明度)，二次贝塞尔曲线 |

### 9.5 RefreshNode 派生规则

```
m = Model.GetNode(nodeId)

若 m.IsDestroyed:
    SetColor(摧毁色: 灰线 + 10% 红填充)
    SetDestroyImage(m.HadCoreWhenDestroyed)
    SetCoreCount(0)          // 摧毁已清核心 → 数字隐藏
    SetScanIcon(null)        // 摧毁强制隐藏扫描点
否则:
    SetColor(常态白)
    SetCoreCount(己方真核心数)   // Cores 中 OwnerPlayerId == localPlayerId 且 IsReal 的计数
    SetScanIcon(Model.GetEffectiveOverlay(nodeId)?.type)   // 绿 > 黄由 Model 解析
```

### 9.6 模型层变更

| 方法 / 属性 | 类型 | 说明 |
| ---- | ---- | ---- |
| `SwapCores(int nodeA, int nodeB)` | BattleFieldModel | 交换两节点核心列表，双方广播 NodeCoreChange（扫描计数自动重算） |
| `HadCoreWhenDestroyed` | NodeModel（bool，只读） | `Destroy()` 清核心前快照 |
| `MoveCore` 移除 | — | 被 SwapCores 取代（策划确认后） |

---

## 10. 配置（BattleFieldConfig 扩展）

所有视觉调控参数集中到 BattleFieldConfig（ScriptableObject）：

| 分组 | 字段 |
| ---- | ---- |
| 扫描色点 | `PersistentDotSprite` / `EphemeralDotSprite` / `PersistentDotColor`（绿）/ `EphemeralDotColor`（黄） |
| 断框 | `FrameColor`（#E8B84B）/ `FrameHoverAlpha`（0.6）/ `FrameSelectedAlpha`（1.0）+ 段长比例（短边 25%） |
| 区域高光 | `RegionHighlightColor` / `SweepNoiseTexture`（斜线边缘粉笔颗粒） |
| 粒子 | `MaxParticles`（60）/ 方向扇角（30-60°）/ 速度 |
| 图标 | `IntentCrosshairSprite` / `DestroyMissSprite`（红空心圆）/ `DestroyHitSprite`（红叉） |

废弃字段：`PencilStrokeSprite` / `SolidOverlaySprite` / `EphemeralOverlayColor` / `PersistentOverlayColor`。

---

## 11. 待确认项

| 项 | 说明 |
| ---- | ---- |
| 核心交换：不支持部分移动 | 策划确认（设计稿 §八已标） |
| InfoState 不随核心交换 | bluff 语义，策划确认 |
| GDD ch3 同步 | 侦测灰移除、扫描视觉改色点+面板、核心交换语义——实现落地后回写 GDD 源并 /publish-gdd |
| battlefield-architecture.md / enemy-ai-system-architecture.md 同步 | 实现落地后按新接口更新 |
| polish 期 | EnemyIntentDisplay 悬浮气泡、引线穿节点 10% 断点、面板"..."抽屉、十字形轮廓角点括号（V2） |

---

## 12. File Map

| Action | File | 说明 |
| ------ | ---- | ---- |
| **New** | `BattleField/ScanIconPanel.cs` | 右上角图标面板组件 |
| **New** | `BattleField/SelectionFrame.cs` | 断框 quad 组件 |
| **New** | `BattleField/RegionHighlight.cs` | 区域高光 quad 组件 |
| **New** | `BattleField/LeaderLine.cs` | 引线组件 |
| **New** | Shader：断框 SDF、区域位掩码扫过 | 2 个 UI shader + 材质 |
| **Modify** | `Node/NodeView.cs` | 重写为哑组件（§9.1） |
| **Modify** | `BattleFieldView.cs` | 视觉协调者（§9.2） |
| **Modify** | `Badge.cs` | 面板内图标项 |
| **Modify** | `BattleFieldConfig.cs` | 字段替换（§10） |
| **Modify** | `BattleFieldModel.cs` | SwapCores |
| **Modify** | `Node/NodeModel.cs` | HadCoreWhenDestroyed |
| **Modify** | `BattleFieldController.cs` | NodesChanged 改调 RefreshNode |
| **Modify** | `Enemy/EnemyAI/EnemyIntentDisplay.cs` | SetIntentTint → SetNodeIntent |
| **Remove** | `BattleField/ScanAreaOverlay.cs` | 被色点 + 区域层取代 |
| **Editor 手动接线** | 场景层级/prefab/材质 | 按 §8 层级调整 NodeView/BattleFieldView prefab 结构 |
