---
title: 核心绑定 Buff + 工作簿卡牌构建 — 任务计划
status: draft
last_updated: 2026-10-27
last_published: null
related: [../../2026-10-27-core-buffs-card-data.md, ../../../architecture/battle/buff-system-architecture.md, ../../../design-tables/game-design-tables.xlsx]
---

## 目标

1. 扩展现有 Buff 系统：BuffRuntime 增加可选核心绑定（BoundCoreId），实现核心摧毁/存活类效果，不新建并行效果系统。
2. 按 game-design-tables.xlsx 构建全部卡牌数据资产及配套 Buff/效果/交叉引用，接入实际目录与配置。
3. FIFO 结算修正（InsertFrontBatch 后到批次越序问题）、确定性随机、生命周期区分（摧毁/移动/取回/移除）。
4. Unity 实际编译与 Editor 验证，交付核对记录。

## 阶段

### Phase 0 — 调研（完成）
- [x] AGENTS.md、规划恢复、记忆文件
- [x] Docs/README.md 文档规范
- [x] 工作簿 game-design-tables.xlsx 全部 sheet 读取（openpyxl 带坐标导出；怪物/遗物仅表头）
- [x] Buff 系统代码：BuffDataSo/BuffResponder/BuffRuntime/BuffManager/BuffEventHandler/BuffContainer
- [x] 队列与动作：ActionQueue/GameContext/DamageNodeAction/MoveCoreAction/ScanNodeAction
- [x] 战场/事件/回合：BattleFieldModel/OverlayType/Events/TurnFSM/BattleManager/RunManager/PlayerController/EnemyController
- [x] 卡牌：CardManager/CardDataSo/CardModel/CardPlayAssembler/DefaultCardManagerConfig
- [x] 效果/目标：IEffect 实现、TargetSpec/TargetResolver/AreaExpander/DamagePayload/MoveCorePayload/EffectSourceContext
- [x] 随机：RandomManager/RngSystem
- [x] 架构文档：buff-system/effect-system/systems-index/card-manager/random-manager
- [x] GDD 相关措辞（假核心、被敌方摧毁、移动/取回规则）

### Phase 1 — Buff 核心绑定扩展（完成）
- [x] BuffRuntime.BoundCoreId + 合并规则（不同核心同模板不合并）
- [x] NodeDestroyedEvent 携带摧毁快照（核心列表、位置、攻击方）；Dispatch 事件数据管线
- [x] 假核心配置（核心参数 + Buff 模板列表）→ 放置时建核心 + 绑定 Buff
- [x] 核心离场生命周期：死亡触发/移动/取回/移除 区分；先匹配保存死亡效果再清理
- [x] 三个示范效果：随机轰炸相邻节点 / 探查四方向 / 存活期间每回合抽 1
- [x] 归属玩家回合事件匹配玩家身份；持续修正随核心离场撤销
- [x] FIFO：ActionQueue InsertFrontBatch 批次顺序修正；BuffManager 登记顺序匹配
- [x] 确定性：候选枚举固定（四邻居，排除中心/越界/已摧毁）、无候选不消耗随机、玩法随机源隔离

### Phase 2 — 工作簿卡牌数据构建（完成）
- [x] 全部 sheet/行核对：身份/描述/类型/颜色/费用/数量/效果/目标/范围/触发/Buff/生成卡
- [x] 创建/更新全部卡牌 .asset + Buff/效果/关联资产（复用已有，保持 GUID）
- [x] 缺效果逻辑补齐（非占位）
- [x] 接入 CardManager 配置/目录/牌组/卡池
- [x] 冲突记录（工作簿 vs GDD vs 代码）

### Phase 3 — Unity 验证（完成）
- [x] batchmode 编译检查通过（batchmode 因项目锁与用户已开 Editor 冲突，改为请求文件协议驱动已开 Editor 实机执行）
- [x] Editor 验证脚本：同模板两假核心独立、移动后死亡位置、每回合次数、死亡效果先保存后清理、FIFO 连锁、确定性重放
- [x] 卡牌资产逐项核对（含代表性复杂效果）— import 校验 + Verify() 逐字段断言

### Phase 4 — 文档交付（完成）
- [x] 更新受影响架构文档（当前状态式）
- [x] 工作簿→资产核对记录（Docs/plan/2026-10-27-core-buffs-card-data.md）
- [x] Docs/README.md 索引更新（/update-docs）
- [x] 交付总结（实现行为/卡牌数/资产位置/验证结果/限制）

## 关键约束（用户指令）
- 不建独立效果系统/触发管理器/并行结算队列；复用 BuffDataSo→BuffRuntime→BuffManager→IEffect→ActionQueue
- CoreId 不填入 SourceId；同模板不同核心 Buff 不合并；不修改共享配置资产
- 死亡位置用触发时快照；已触发即时效果不得因来源清理丢失
- 结算顺序：事件产生顺序 > 同事件登记顺序 > 配置列表顺序 > 放入顺序/动作目标顺序；不依赖 Dictionary/订阅/InstanceId/Priority 顺序
- 反应 FIFO：A、B 已产生，执行 A 产生 C → 先 B 后 C
- 不建测试程序集；验证用 Editor 脚本 + batchmode
- 所有文档在 Docs/；不改 .unity/.prefab（Editor 接线列给用户）

## 错误记录
| 错误 | 尝试 | 解决 |
|---|---|---|
| batchmode 启动失败（Multiple Unity instances cannot open the same project） | 直接跑 batchmode（用户 Editor 占用项目锁） | 改用请求文件协议驱动用户已打开的 Editor（[InitializeOnLoad] Poll 同样在 Editor 生效），不再需要 batchmode |
| Buff 资产 TickResponder=null 落盘后被物化为默认实例（Event=OnAdd），AddBuff 拒绝挂载，死亡效果失效 | import 脚本置 null 仍无效；fixbuffs 往返实测确认序列化层物化 | BuffDataSo 双响应器字段改 [SerializeReference]（null → {rid: -2}）；import 重跑重新生成资产；Verify() 增加三 Buff 响应器守卫 |
| WorkbookCardImport.cs 编译错误 CS0104（SelectionMode 二义） | 发现时文件已带 using 别名（本会话编辑前由既有修改解决） | 别名 `using SelectionMode = Gameplay.Card.SelectionMode;` 保留 |
| 检测「是否仍在播放模式」误用 playmode marker（一次性写入不删除） | marker 存在即认为仍在播放 | 改查 Editor.log 场景重载/内存卸载痕迹 + 再发 verify 以 isPlaying 头确认 |
