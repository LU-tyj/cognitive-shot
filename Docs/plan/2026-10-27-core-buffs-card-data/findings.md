---
title: 核心绑定 Buff + 工作簿卡牌 — 调研发现
status: draft
last_updated: 2026-10-27
last_published: null
related: [../../2026-10-27-core-buffs-card-data.md]
---

## 上次会话遗留结论（session catchup 恢复）

- 数据模型已有：`CoreInfo.IsReal`、`NodeModel._cores` 支持同节点多核心。
- 摧毁链路：`DamageNodeAction` → `BattleFieldModel.DestroyNode` → 发布 `NodeDestroyedEvent{NodeId, HitCore}`；**缺口**：`NodeModel.Destroy()` 在事件发布前清空核心列表，事件不带被摧毁核心。
- `BuffEvent.NodeDestroyed` 已存在；`BuffManager.Matches()` 对非 CardPlayed 事件无条件通过（任何节点摧毁都会引爆所有该事件 buff，无按核心过滤）。
- `BuffManager.Dispatch(BuffEvent evt, CardPlayedEvent? played = null)` — 只有 CardPlayed 有数据路径，其他事件为裸信号。
- EventBus 用 HashSet 存订阅者，遍历顺序非契约。
- `InsertFrontBatch` 是 `AddFirst` 前端插入 — 后插入批次反而先执行，两个监听器各调一次会倒序。
- 计划方向（已确认）：`NodeDestroyedEvent` 加 `DestroyedCores` 快照；`BuffRuntime` 加核心链接字段；事件数据进 Dispatch 管线。
- 用户本会话确认的设计：Buff 挂拥有者实体 + `BoundCoreId` 绑定具体核心；核心离场先匹配保存死亡效果再清理；同模板不同核心不合并。

## 待调研项
- （Phase 0 完成后填写）

## 验证期发现（2026-10-27）

- **Unity 实例冲突**：batchmode 无法与用户已打开的 Editor 并存（项目锁）。改用请求文件协议驱动已打开的 Editor（[InitializeOnLoad] Poll 在 Editor 中同样生效），不必关闭用户编辑器。
- **Buff 资产 TickResponder 序列化异常（已确认根因）**：WorkbookCardImport 置 `TickResponder = null` 后 SaveAssets，落盘 YAML 的 TickResponder 仍是默认构造实例（Event: 0 = OnAdd, Count: -1, OnlyCarrierPlayer: 1）。"fixbuffs" 往返实测（置 null → SaveAssets → Refresh → 重载）结果 "FAIL in-memory materialized Event=OnAdd"——**确认 Unity 对普通 [Serializable] 类字段无法序列化 null，保存时物化为默认实例**。BuffManager.AddBuff 拒绝 `TickResponder.Event == OnAdd` 的运行时（BuffManager.cs:74），故三资产此前无法挂载，c6/c7 死亡效果失效。**修复**：BuffDataSo.TriggerResponder/TickResponder 改 `[SerializeReference]`（null 序列化为 `{rid: 0}`，两字段数据模型本就允许 null）；WorkbookCardImport.Verify() 增加三 Buff 响应器校验。改属性会使既有内联 YAML 数据被丢弃，需重跑 import 重新生成。
- **历史编译错误 CS0104**：WorkbookCardImport.cs 曾因 `SelectionMode` 在 Gameplay.Card 与 UnityEditor 间二义编译失败；现文件第 13 行已带 `using SelectionMode = Gameplay.Card.SelectionMode;` 别名，最终编译成功（Editor.log "Tundra build success"），import 实际执行的是最新代码（TriggerResponder.OnlyDestroyedByOpponent=1 可证）。

## 工作簿发现
- （读取 xlsx 后填写）

## 冲突记录（工作簿 vs GDD vs 代码）
| 位置 | 冲突 | 采用 | 理由 |
|---|---|---|---|
| （待填） | | | |
