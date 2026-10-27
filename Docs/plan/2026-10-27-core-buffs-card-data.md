---
title: 核心绑定 Buff 与工作簿卡牌实施记录
status: draft
last_updated: 2026-10-27
last_published: null
related: [../architecture/battle/buff-system-architecture.md, ../design-tables/game-design-tables.xlsx]
---

## 授权与范围

按本次用户详细需求直接实施核心绑定 Buff、完整工作簿卡牌、FIFO 结算与 Unity 验证。保留任务开始前的场景、GDD 及其他工作区修改。

## 分工与接口

| 工作 | 所有权 | 交接 |
|---|---|---|
| 核心绑定与生命周期 | Buff、核心事件、放置核心效果、BattleManager 回合玩家 | 向卡牌资产提供 Payload；向队列提供有序动作批 |
| 卡牌与关联资产 | 工作簿读取、全部卡牌、其他缺失效果、目录接入、核对表 | 复用核心 Payload；保持 GUID |
| FIFO 队列 | ActionQueue 与独立队列回归测试 | 沿用 InsertFrontBatch API，所有反应按产生顺序追加到待执行普通动作之前 |
| Unity 验证 | 独立 Editor 验证入口 | 实际编译、运行，独立核对复杂效果 |

## 判断

- 工作簿为本次卡牌数据依据；GDD 用于解释，冲突在逐卡核对记录列出。
- 单一 LinkedList 承接普通动作和反应，以末尾反应节点保持 FIFO；不增加平行结算队列。
- 战斗结束在已产生的反应全部结算后检查；不能因后续 FIFO 反应的深度下降而提前结束。
- 当前用户要求在当前项目直接实施，保留工作区，不另切换已被其他工作使用的场景与文档。

## 进度

- 已读取项目约定及已有实现；确认实际后端已包含 Buff、费用修正、ActionQueue、随机源。
- 核心 Buff、卡牌资产、Unity 验证分别实施中。

## 工作簿 → 资产核对记录

工作簿 `game-design-tables.xlsx` 卡牌 sheet 共 8 行数据（怪物/遗物 sheet 仅表头，无内容可构建）。全部 8 张卡牌 + 3 个关联 Buff + 初始牌组配置已构建，资产位于 `Assets/Data/Cards/`、`Assets/Data/Buff/`、`Assets/Data/Configs/DefaultCardManagerConfig.asset`（保持既有 GUID，TestDamageCard/TestScanCard 已迁为 c1/c3）。

| 工作簿行 | 卡牌 | 描述 | 类型 | 花色 | 费用 | 余烬 | 数量 | 资产效果实现 | 核对 |
|---|---|---|---|---|---|---|---|---|---|
| c1 | 盲击 | 随机攻击 1 个节点 | 攻击 | 红 | 弃 0 | 0.5 | 2 | RandomNodePayload(攻击, 1)；弃牌触发同效果 | ✓ |
| c2 | 探风 | 随机侦察 2 个节点（Ephemeral） | 攻击 | 蓝 | 弃 0 | 0.5 | 2 | RandomNodePayload(侦察, 2)；弃牌触发同效果 | ✓ |
| c3 | 扫视 | 探查田字网格（2×2，4 节点），返回核心总数 | 技能 | 蓝 | 弃 1 | 2 | 2 | ScanPayload(Grid2x2, 定向 1) | ✓ |
| c4 | 瞄准 | 探查 1 个节点后，攻击 1 个节点 | 攻击 | 红蓝 | 弃 2 | 2 | 3 | ScanThenAttackPayload(定向 1) | ✓ |
| c5 | 烟雾 | 移动 1 个己方核心至相邻节点 | 技能 | 绿 | 弃 1 | 2 | 2 | MoveCorePayload(SelfCore 定向 1, Cross 相邻) | ✓ |
| c6 | 地雷 | 放置 1 个红色假核心。被摧毁时：随机轰炸 1 个相邻节点（十字） | 技能 | 红绿 | 弃 1 红 | 2 | 1 | PlaceCorePayload(假, 红, [MineDeath]) | ✓ |
| c7 | 照明弹 | 放置 1 个蓝色假核心。被摧毁时：探查相邻节点（十字 ≤4） | 技能 | 蓝绿 | 弃 1 蓝 | 2 | 1 | PlaceCorePayload(假, 蓝, [FlareDeath]) | ✓ |
| c8 | 急袭 | 攻击 2 个节点 | 攻击 | 红 | 弃 1 红 + 1 其他 | 2 | 2 | DamagePayload(定向 2) | ✓ |

- 稀有度：工作簿该列留空 → 资产 `CardRarity.None`（不改写来源数据）。
- 费用表达：c6/c7/c8 的「弃 1 张红/蓝 + 另弃 1 张其他」由 discardCount=2 + requiredSuits=[红/蓝] 经二分匹配实现（CostSystem）。
- 生成卡：工作簿无生成卡行；唯一由系统生成的卡为 Bullet（炮击结算卡，保持既有 GUID 与引用，标 isTransient，不属于 8 张工作簿卡）。
- 关联 Buff：MineDeath（NodeDestroyed → CoreDeathPayload.BombardRandomAdjacent）、FlareDeath（NodeDestroyed → CoreDeathPayload.ScanAdjacent）、CoreTurnDrawValidation（PlayerTurnStarted + DrawCardPayload，验证专用，不入正式卡池）。

### 冲突记录（工作簿 vs GDD vs 代码）

| 位置 | 冲突 | 采用 | 理由 |
|---|---|---|---|
| 工作簿 卡牌 F7/F8「被摧毁时」vs GDD §4.6 假核心说明「被敌方摧毁时」（04-card-system.md:138-139） | 被动触发是否限定敌方攻击 | 限定（OnlyDestroyedByOpponent = true，攻击方身份经 NodeDestroyedEvent.AttackerPlayerId 传递） | 工作簿 说明 sheet 声明 GDD 为权威；GDD 卡牌表（131-132 行）同为缩写，专属说明节更具体 |
| 工作簿 c2「Ephemeral」字段 | 现有数据模型无该字段 | 不落字段，模型层自然瞬弃（见卡牌系统文档的瞬弃/区域规则） | 无对应系统概念；描述保留原文 |
| 怪物/遗物 sheet | 仅表头无数据行 | 不构建资产 | 无可核对内容 |

## 交付总结

### 实现的行为

- Buff 系统核心绑定扩展：`BuffRuntime.BoundCoreId`（运行时实例，配置资产不存 CoreId）；同模板不同核心 Buff 独立（合并键含 BoundCoreId）；绑定随核心移动保留（MoveCore 不发布移除）；取回/普通移除/ResetAll 发布 CoreRemoved 清理绑定不触发死亡；摧毁在节点变更前快照核心列表，`NodeDestroyedEvent` 携带 DestroyedCores + AttackerPlayerId 完整进入 Dispatch 管线。
- 死亡效果生命周期：先按快照匹配并保存即时效果与完整触发上下文（死亡位置 = 触发时快照），再清理绑定 Buff 与 Modifier，最后装配提交动作——已触发的即时效果不因来源清理丢失；持续修正随核心离场撤销。
- 三个示范效果：随机轰炸相邻节点（执行时按上右下左固定枚举，排除中心/越界/已毁，无候选不消耗 RNG，RngSystem.BuffTarget 单次采样）；死亡位置四方向探查（PresenceOnly，0/1 存在性信息）；归属玩家回合开始抽 1（验证专用，未入正式卡池）。
- 回合归属：PlayerTurnStarted/Ended 携带 PlayerId，OnlyCarrierPlayer 过滤；不同玩家回合不推进 Every。
- FIFO 结算：InsertFrontBatch 按产生顺序追加（反应尾标记），后发生反应不越过先发生反应；执行中产生的新反应排在既有反应之后；保持提交原子性与连锁深度上限。
- 确定性：同初始状态 + 同随机状态 + 同操作序列 → 同结果（固定候选枚举 + 单次采样 + 计数可重放）。
- 工作簿卡牌：8 张卡牌全部构建（15 副本），目录/初始牌组/弃牌触发/费用全部接入 `DefaultCardManagerConfig`。

### 资产与记录位置

- 卡牌资产：`Assets/Data/Cards/c1-*.asset` … `c8-*.asset`
- Buff 资产：`Assets/Data/Buff/MineDeath.asset`、`FlareDeath.asset`、`CoreTurnDrawValidation.asset`
- 配置：`Assets/Data/Configs/DefaultCardManagerConfig.asset`（8 定义 / 15 副本）
- 验证入口：`Assets/Editor/CoreBuffCardValidation.cs`（Tools/Cognitive Shot/Verify Core Buff Runtime）
- 导入脚本：`Assets/Editor/WorkbookCardImport.cs`（Tools/Cognitive Shot/Import Workbook Cards）
- 核对记录：本文件；架构文档 `Docs/architecture/battle/buff-system-architecture.md`

### 实际执行的验证及结果

全部在真实 Unity Editor 6000.2.10f1 中执行（用户已打开的编辑器实例，经请求文件协议驱动），非仅引用程序集编译：

1. **数据导入**（Tools/Cognitive Shot/Import Workbook Cards → `WorkbookCardImport.Import()`）：PASS — 8 卡 / 15 副本，三 Buff 响应器校验通过。
2. **编辑模式验证**（`CoreBuffCardValidation.Run()`，isPlaying=False，2026-10-27T11:23:50Z）：8/8 PASS —
   - 持续修正随核心离场撤销
   - 两核心按序死亡保留有序捕获效果
   - 反应 FIFO、嵌套反应与原子提交
   - 核心身份、移动、死亡快照与来源清理先于捕获效果
   - 载体回合匹配、响应器独立、无死亡移除
   - 死亡探查以实际移动后位置枚举四邻
   - 仅敌方摧毁条件
   - 确定性玩法随机与无候选零消耗
3. **播放模式验证**（isPlaying=True，2026-10-27T11:24:46Z）：10/10 PASS，含两条场景依赖检查 —
   - 真实核心绑定 DrawCardPayload 每回合恰好抽 1 且移除后停止（真实 CardManager 事件链路）
   - 工作簿 c4 瞄准：先显示扫描、后攻击所选节点（真实 BattleManager + TargetSelector 交互）
   - 其余 8 条同编辑模式
4. **编译检查**：`Tests/CardModifiers/compile_unity.py --include-editor` 通过（仅 2 个既有 CardView 未用字段警告）。

### 尚未解决的问题或验证限制

- **Buff 序列化修复说明**：验证中发现 Unity 对普通 [Serializable] 类字段无法序列化 null（保存时物化为默认实例，TickResponder 物化为 Event=OnAdd 导致 BuffManager.AddBuff 拒绝挂载）。已修复为 `BuffDataSo` 双响应器字段改 `[SerializeReference]`，null 落盘为 `{rid: -2}`；`WorkbookCardImport.Verify()` 已加三 Buff 响应器守卫，资产已重新生成并通过往返校验。
- 播放模式两场景检查依赖 BattleScene 场景对象（CardManager/BattleManager/TargetSelector 均在场），若场景缺失这两条会以明确信息失败——本次实际在场并全部通过。
- 视觉/交互层（放置假核心的渲染外观、扫描覆盖层视觉、移动动画）未经人工目视验收；数据与结算链路已验证，视觉表现建议用户在 Editor 中运行 Tools/Cognitive Shot 导入后手动抽查。
- 工作簿怪物/遗物 sheet 仅表头无数据行，无资产可构建。
- 敌方 AI 无独立牌库（GDD 描述如此），抽牌类效果仅作用于玩家 CardManager。
