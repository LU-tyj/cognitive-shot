---
title: Buff 系统架构（BuffDataSo / BuffRuntime / BuffManager）
status: implemented
last_updated: 2026-10-27
last_published: null
related:
  - ../card/card-cost-buff-design.md
  - effect-system-architecture.md
  - card-effect-binding-architecture.md
  - ../card/card-manager-architecture.md
  - ../card/card-play-action-step-design.md
  - ../enemy/enemy-ai-system-architecture.md
  - ../infrastructure/event-bus-system.md
  - ../infrastructure/random-manager-system.md
  - ../target/target-system-architecture.md
  - ../turn/turn-system-architecture.md
  - ../player/player-controller-architecture.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/07-economy-growth-system.md
---

# Buff 来源与双响应器生命周期

2026-10-26 实现已同步临时 Modifier 系统；最终领域命名见 [临时属性设计](../card/card-cost-buff-design.md)。本文替代 Count=0 有限、合并前执行 OnAdd 以及容器直接清空的旧语义。

## 所有权

RunManager 持有一个 BuffManager，后者持有 CardModifierManager、CardResolver、玩家容器、有效来源表与事件桶；新服务全部纯 C#。BattleManager 仅注入当前 ActionQueue，并在战斗结束/销毁 ClearScope(Battle)、断开队列；Run 销毁清全部来源并 Dispose 路由。

BuffRuntime 仍由 BuffDataSo.CreateRuntime 深拷贝 Effects 和双 Responder。每个真正挂载实例获得唯一 InstanceId；进程内单调、不复用，延迟 AddModifierAction 还捕获原 BuffManager，旧 Run Action 无法转到新 Run。

PlayerController.Initialize 和 EnemyController.TryBuildRuntime 都从 GetOrCreateContainer 获取同一 Run 容器；重复初始化不覆盖旧内容。RegisterContainer 对不同容器的重复键报错。容器只持有列表和查询，不管理寿命；所有卸载只能经过 Manager。

## 添加与合并

1. 校验定义、载体与 Every。TickResponder 不可为 OnAdd。
2. MaxStack>=0 且有限 Tick 时，按模板、Scope、载体及 AddModifierPayload 运行时绑定查找已有来源；合并只增加 Tick.Remaining（受 MaxStack 约束），保留 InstanceId、规则及 Every 进度，不再 OnAdd。
3. 新来源先加入有效表和容器，登记双响应器事件，再 FireOnAdd。
4. OnAdd 首次挂载只响应一次。持有 AddModifierPayload 的来源不会仅因没有普通事件桶而被误删；纯即时 OnAdd 且无后续响应才执行后卸载。
5. 任何有限响应器耗尽都走统一卸载；OnAdd 的有限最后一次即时效果仍保留，但迟到 Modifier 登记要求来源存活。

同模板合并后的 Remaining=2 表示接下来两次各使用同一组规则，不是一次叠两倍。载体规则与授予方无关时保留旧有跨授予方合并政策；AddBuff/MoveCore 或目标解析依赖授予方时额外区分 OwnerPlayerId，避免合并改变规则含义。

## 双 Responder

`IsUnlimited = Count<=0`；`IsExhausted = Count>0 && Remaining<=0`。配置的 0/负数都是无限标记，运行时有限 Remaining=0 绝不变为无限。

TryRespond 先检查事件和实际匹配条件、是否耗尽，然后推进 Every（>=1）；到门控才扣有限 Remaining。条件不匹配不推进、不扣。Trigger 与 Tick 各自计数，同事件各响应一次，任一耗尽移除整个 Buff。

CardPlayed 条件通过 OnlyCarrierPlayer、RequireUsedModifierSource、FilterCardType/RequiredCardType 明确配置。普通持续 Buff 不必要求采用来源；下一张牌来源必须开启 OnlyCarrierPlayer 和 RequireUsedModifierSource。

## Modifier 登记

```text
卡牌 AddBuffPayload.Build(ids, sourceContext)
 → AddBuffAction → 合并/挂载 BuffRuntime
 → OnAdd → AddModifierPayload → AddModifierAction
 → CardModifierManager.RegisterBatch
```

EffectSourceContext 保存 SourceId、OwnerPlayerId、CarrierPlayerId、EffectIndex，并可携带 BoundCoreId 与完整 TriggerEvent；TriggerNodeId 从死亡事件快照读取。普通卡牌效果 SourceId=0；有效 Buff 才有正 ID。目标单独传 Build。AddBuffPayload 使用显式授予方，不猜 LocalPlayerId。

AddModifierPayload 使用 SerializeReference/SubclassSelector 的 List<IModifier>；可配置载体全部卡牌、载体某 CardType，或显式 BoundCardId。缺失具体卡牌绑定时拒绝，不猜当前卡。

RegisterBatch 同步验证来源、范围和整批规则并复制后写入，键=(SourceId, EffectIndex, ModifierIndex)。同键同配置重放幂等；冲突/批数量不同/任一非法规则整批拒绝。登记元数据和返回规则不暴露可变内部配置。

GetApplicableModifiers 对完整适用规则组等价的有限下一张牌来源，按登记顺序仅采用最早一个；持续规则全部正常叠加。来源采用不以最终费用是否变化决定，因此原本零费卡也消费下一张资格。

## 成功出牌与最后一次效果

CardPlayer 同步提交调用 ConsumeUsedSources，按事件桶登记顺序处理提交前已有 CardPlayed 桶。采用来源按 SourceId 去重，Trigger/Tick 各匹配一次，先复制合法最后一次效果及 EffectSourceContext，再卸载耗尽来源；效果 Build/随机解析/入队留到状态完成之后。

CardPlayedEvent 保留 PlayerId/CardId/CardType/UsedModifierSourceIds；内部 ProcessedBy 标记已经在提交内处理的管理器。后续事件适配保留载荷并跳过同一管理器，不能重复扣次数或推进 Every。

普通已触发的即时效果（如最后一次抽牌）不要求来源继续存活；AddModifierAction 的 Validate/Execute 则都检查来源，失效后不得重新挂规则。

## 统一清理

RemoveBuffCore 顺序：从有效来源表失效 → RemoveBySource（暂不通知）→ 事件桶移除 → 容器移除 → 通知。重复移除幂等。主动移除、双响应器耗尽、ClearScope、ClearAll、Battle 与 Run 清理全部调用此出口。批量操作先复制实例列表，完成后每个受影响载体合并通知。

## 事件接线与配置

BuffEventDataSo 配对表仍支持 `[BuffEventType]` 的 IEvent 类型下拉。RunManager 可显式引用 `_buffEvents`，否则按 Resources/BuffEvents/BuffEventData 加载；本项目现有资产在 Assets/Data/Buff，Resources 对应目录为空，不能假定旧加载路径已接通。

两种加载都缺失时，BuffEventHandler 使用明确的五个标准事件映射：CardPlayed、PlayerTurnStarted、PlayerTurnEnded、NodeDestroyed、DrawFailed，并告警；不路由 OnAdd。若提供配对表，以表为准，不自动补全其缺失条目。CardPlayed 只接受真实载荷，枚举发布样例不能伪造有效提交。

下一张牌减 1 配置：Trigger=OnAdd/Every1/Count0，AddModifierPayload Scope=CarrierPlayer，StatModifier(DiscardCount,Add,-1)；Tick=CardPlayed/Every1/Count1、OnlyCarrierPlayer=true、RequireUsedModifierSource=true。攻击免弃牌只改 Scope=CarrierCardType Attack 和规则 Mul0，HP 不自动免除。

## 验证与限制

[实施记录](../../plan/2026-10-26-card-modifier-implementation.md) 包含行为检查和独立编译证据。覆盖挂载先于立即登记、合并不重挂/不重置 Every、全清理路径、迟到 Action、跨 Run ID、同价来源稳定选取、零费采用、最后一次双响应、后续通知不重放和容器复用。

Unity 实际场景、Inspector 多态编辑、Play Mode、战斗切换和 BuffMarker/UI 视觉尚未验证。本次没有新增或绑定玩法卡牌/Buff 内容资产；Run 外没有战斗队列时的即时效果执行仍沿用原有边界，不承诺战斗外 GA 调度。


## 核心绑定与死亡快照（2026-10-27）

`BuffDataSo.CreateRuntime(playerId, ownerPlayerId, boundCoreId)` 的可空绑定属于运行时实例；配置资产不保存 CoreId。`InstanceId` / `EffectSourceContext.SourceId` 仍专指 Buff 来源，`BoundCoreId` 专指核心。合并键额外包含 BoundCoreId，不同核心的同模板 Buff 独立；Effects、Responder 及 Every 计数均逐实例深拷贝。

`PlaceCorePayload` 配置真假、颜色与有序 Buff 模板列表。`PlaceCoreAction` 先由 BattleFieldModel 分配核心 ID 并放置，再按列表顺序为该核心挂载 Buff。GameContext.Buffs 支持组合根注入，与既有 BattleManager 服务保持同一实例。

DestroyNode 在节点变更前复制有序 CoreInfo 列表；节点摧毁完成后发布 `NodeDestroyedEvent(NodeId, HitCore, DestroyedCores, AttackerPlayerId)`。事件路由转发完整 IEvent；绑定死亡响应只匹配快照中的核心 ID。可选 `OnlyDestroyedByOpponent` 必须有攻击方且不同于核心归属才响应；地雷与照明弹资产启用此限制（GDD §4.6 假核心说明：被敌方摧毁时触发；工作簿卡牌表的「被摧毁」为缩写，冲突裁定记录于核对记录）。不同节点沿攻击目标顺序、同节点核心沿放入顺序、同核心 Buff 沿登记顺序捕获效果。

Manager 先复制命中即时效果与完整触发上下文，再移除该核心全部绑定 Buff 及其 Modifier，最后装配并提交动作。动作不因 Buff 已失效而丢失；持续 Modifier 仍必须检查有效来源。移动只搬移同一 CoreInfo，不发布移除/死亡；取回、普通移除与 ResetAll 发布 CoreRemoved 清理绑定，不触发死亡。不存在的核心与非法移动不产生默认核心。

`CoreDeathPayload` 组装保存死亡节点的 CoreDeathAction。执行时按上、右、下、左枚举四邻，排除中心、越界及已毁节点。随机轰炸仅有合法候选时从 RandomManager/BuffTarget 抽一次；无候选不消耗随机数、不重抽。蓝色假核心逐个探查邻节点，PresenceOnly 扫描只显示 0/1，后续核心数量变化重算仍保持存在性信息。

回合事件包含 PlayerId，OnlyCarrierPlayer 同样过滤回合开始/结束，未匹配的回合不推进 Every。存活核心可用普通 PlayerTurnStarted + DrawCardPayload 模板验证扩展性，未加入正式卡池。当前实际抽牌服务仍为玩家 CardManager；敌方 AI 没有独立牌库。

所有反应继续进入同一 ActionQueue；Priority 为兼容保留的资产字段，不控制结算。事件桶和全局清理列表均保存登记顺序。反应批次遵从 FIFO，先发生的待结算反应先于执行其间新增反应；队列详见 effect-system-architecture.md。

行为验证在 Unity Editor 6000.2.10f1 实际执行（编辑模式 8 项、播放模式 10 项全部通过，含真实 CardManager 抽牌链路与真实 TargetSelector 瞄准交互），入口为 `Assets/Editor/CoreBuffCardValidation.cs`（Tools/Cognitive Shot/Verify Core Buff Runtime）。逐项结果与卡牌核对记录见 `Docs/plan/2026-10-27-core-buffs-card-data.md`。
