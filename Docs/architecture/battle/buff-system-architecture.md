---
title: Buff 系统架构（BuffDataSo / BuffRuntime / BuffManager）
status: implemented
last_updated: 2026-10-10
last_published: null
related:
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

# Buff 系统架构（BuffDataSo / BuffRuntime / BuffManager）

**项目：** Cognitive Shot

---

## 1. 概述

### 1.1 定位与边界

Buff 的定义：**需要载体的、持续作用的效果**。玩家卡牌效果、AI 操作、触发式效果三类领域变更统一经 GA 执行（effect-system-architecture.md）；Buff 系统的职责是另一条轴：**把「效果 + 触发条件 + 寿命」装配成可管理、可确定排序、可叠加的持续实体**。

分工一句话：**BuffContainer 管存储与查询，BuffManager 管装配与触发排序，ActionQueue 管执行。**

| 边界 | 内容 |
|------|------|
| 载体 | 玩家侧与敌方侧（`BuffContainer`，键 = playerId：己方 = `LocalPlayerId`，敌方 = `1 - LocalPlayerId`），不设节点/卡牌载体 |
| 来源 | 授予方 `ownerPlayerId`（不细化到卡牌/资产；叠加/合并身份键 = `BuffDataSo` 资产引用，与来源无关） |
| 生命周期 | Run 级单实例（RunManager 持有），战斗间存活；清理按 `Scope` 标签过滤；触发与寿命为两个独立响应器，耗尽 = 寿命响应器归零时移除整个 buff |
| 触发语义 | 只追加效果（响应事件 → 入队 GA），不修改或取消触发行动本身 |
| 叠加 | `MaxStack` 三态（<0 不可叠加 / 0 无限 / >0 上限），叠加值 = 寿命响应器 `Remaining`；仅有限寿命可叠加 |
| 目标解析 | 触发效果的目标经 `RandomTargetResolver`（随机/全量选法，复用 TargetResolver 候选宇宙 + RandomManager）解析，不在 BuffManager 内硬编码 |
| 添加路径 | 战斗内经 `AddBuffAction`（GA）；战斗外（卡牌升级等）直调 `AddBuff` |

### 1.2 组件总览

| 类型 | 名称 | 输入 | 输出 | 作用 |
|------|------|------|------|------|
| 枚举 | `BuffEvent` | — | — | buff 可路由事件枚举；`OnAdd` 不是领域事件，仅触发器可用 |
| 数据 | `BuffResponder` | — | — | 响应器：事件 + Every 门控 + 消耗次数（Count/Remaining），触发与寿命共用 |
| 资产 | `BuffDataSo` | — | `BuffRuntime` | buff 定义：展示元数据 + Effects + 触发/寿命两个响应器 + MaxStack/Priority；`CreateRuntime` 为数据 → 运行时唯一边界 |
| 资产 | `BuffEventDataSo` | — | — | BuffEvent ⇋ IEvent 配对表（单资产字典），一行一对 |
| 编辑器 | `BuffEventTypeDrawer` | — | — | 配对表右列 IEvent 类型下拉（仅结构体实现），存装配限定名 |
| 运行时 | `BuffRuntime` | — | — | 每实例状态：载体、归属玩家、Scope、Effects 副本、两个响应器副本 |
| 订阅 | `BuffEventHandler` | 领域事件 | `Dispatch` | 读取配对表逐行反射订阅，一次 Publish = 一次 Dispatch；`Dispose` 退订 |
| 管理器 | `BuffManager` | `BuffRuntime`, `BuffScope` | `BuffChangedEvent` | 容器注册表 + 事件桶 + 分发/排序/叠加/清理/查询；纯 C#，Run 级单实例 |
| 载体容器 | `BuffContainer` | — | — | 载体实体侧存储：自持 buff 列表 + 查询接口，不做生命周期管理 |
| 卡牌效果 | `AddBuffPayload` | 载体 id（目标解析） | `IGameAction` | 把「添加 buff」作为效果接入出牌管线 |
| GA | `AddBuffAction` | `playerId`, `ownerPlayerId`, `BuffDataSo` | `GameActionResult` | 战斗内添加 buff 的队列条目 |
| 目标解析 | `RandomTargetResolver` | `ITargetSource`, `RngSystem` | `List<int>` | 随机/全量目标解析服务：候选宇宙 + RandomManager 抽样，出牌与 buff 共用 |
| 视图 | `BuffMarkerView` | `BuffChangedEvent` | — | 每侧 buff 标记：文本列出名称/描述/剩余叠加值，图标显示首个 buff |

---

## 2. 数据层

### 2.1 BuffEvent

`Data.Buff.BuffEvent` 枚举，buff 可路由的领域事件全集：

```
OnAdd, CardPlayed, PlayerTurnStarted, PlayerTurnEnded, NodeDestroyed, DrawFailed
```

`OnAdd` 不是领域事件：不进配对表、不入事件桶，仅 `TriggerResponder` 可用，挂载时直接执行一次（§5.2）。其余五个枚举值与 Utils.EventBus 的领域事件一一配对，由 `BuffEventDataSo` 资产声明映射（§2.4）。

### 2.2 BuffResponder

响应器（`Data.Buff.BuffResponder`，[Serializable] 具体类），触发与寿命共用同一结构：

| 字段 | 语义 |
|------|------|
| `Event` | 响应哪个 BuffEvent（TriggerResponder 可为 OnAdd；TickResponder 不可为 OnAdd） |
| `Every` | 门控：每 N 次事件消耗一次 |
| `Count` | <0 = 永久；>=0 = 可消耗次数 |
| `Remaining` | 逐实例状态（HideInInspector），Tick 侧即叠加值；`Reset()` 时 = Count |
| `_seen` | 逐实例门控计数（NonSerialized） |

`Consume()` 语义：`_seen` 递增，未达 `Every` 返回 false（不消耗）；达门控则清零并递减 `Remaining`（Count < 0 不递减），返回 true。

**耗尽判定 = `Count >= 0 && Remaining <= 0`**——耗尽时移除整个 buff。Count = 0 意味着触发一次后即死；Count < 0 为永久。

### 2.3 BuffDataSo

buff 定义资产（`Data.Buff.BuffDataSo`，`[CreateAssetMenu(menuName = "Data/Buff/Buff")]`）：

| 字段 | 语义 |
|------|------|
| `BuffName` / `BuffDescription` / `BuffIcon` | 展示元数据，始终来自资产 |
| `MaxStack` | <0 = 不可叠加（默认 -1）；0 = 无限叠加；>0 = 叠加值（Remaining）上限 |
| `Priority` | 同事件命中时，大者先执行 |
| `Effects` | `[SerializeReference, SubclassSelector] List<IEffect>`，触发时按配置顺序装配 |
| `TriggerResponder` | 何时执行 Effects；Event = OnAdd 时挂载即执行一次；null = 纯寿命/标记 |
| `TickResponder` | 寿命：每次命中消耗 1 点 Remaining（= 叠加值），耗尽移除整个 buff；null = 无限寿命 |

资产引用即 buff 身份：叠加合并键、`HasBuff<T>` 查询键、条件判定型 buff（眩晕等）的判定依据。

**`CreateRuntime(playerId, ownerPlayerId)` 是数据 → 运行时实例的唯一边界**：两个响应器逐实例 `Clone()` + `Reset()`，Effects 深拷贝（`CloneEffects`，每个 IEffect 调用其 Clone 方法），资产保持只读。

`OnValidate` 静态检查：TickResponder 不得为 OnAdd（error）；两个响应器至少配置一个（error）；有 Effects 无 TriggerResponder（warning，效果永不执行）；MaxStack >= 0 但无 TickResponder（warning，不生效）；MaxStack >= 0 但 TickResponder 永久（warning，永久寿命不可叠加）。

### 2.4 BuffEventDataSo（配对表）

`Data.Buff.BuffEventDataSo`（`[CreateAssetMenu(menuName = "Data/Buff/BuffEventData")]`），**单个资产**承载全部配对（「连连看」字典）：`List<BuffEventMapping>`，一行 = 一对——左列 `BuffEvent` 枚举，右列 `TypeName` 字符串（存 IEvent 实现类型的装配限定名，Editor 侧经 `[BuffEventType]` 下拉选择，§2.5）。

`OnValidate`：OnAdd 行已选类型 → error（OnAdd 不是领域事件；新行默认 OnAdd + 空 TypeName 视为未配置，静默）；同一 Event 重复配对 → error；TypeName 为空 → warning（未选择）；TypeName 无法解析 → warning。

资产放置于 `Assets/Resources/BuffEvents/BuffEventData.asset`（`BuffEventHandler` 按固定路径 Resources.Load 单资产加载，字典设计下多资产会重复订阅）。五条标准配对：CardPlayed → `CardPlayedEvent`、PlayerTurnStarted → `PlayerTurnStartedEvent`、PlayerTurnEnded → `PlayerTurnEndedEvent`、NodeDestroyed → `NodeDestroyedEvent`、DrawFailed → `DrawFailedEvent`（均为 `Utils.EventBus` 命名空间下的结构体 IEvent）。

### 2.5 BuffEventTypeDrawer

`Data.Buff.BuffEventTypeDrawer.cs`（无独立 Editor 程序集，`#if UNITY_EDITOR` 守卫，项目惯例与 EventBusUtil 同型）：

- `BuffEventTypeAttribute`：空标记 PropertyAttribute（不受守卫保护，运行时可见）
- `BuffEventTypeDrawer`：`TypeCache.GetTypesDerivedFrom<IEvent>().Where(IsValueType)` 静态缓存，Popup 显示 `FullName`，写入装配限定名；当前值不在缓存时显示「(未选择)」/「缺失: …」占位

---

## 3. 运行时层

### 3.1 BuffRuntime

`Gameplay.Battle.Buff.BuffRuntime`（纯 C#），buff 运行时单元，由 `BuffDataSo.CreateRuntime` 创建，一次性使用：

| 成员 | 语义 |
|------|------|
| `PlayerId` | 载体（容器键）：己方 = LocalPlayerId，敌方 = 1 − LocalPlayerId |
| `OwnerPlayerId` | 授予方 |
| `Data` | 定义资产引用（internal set），叠加合并键 |
| `Scope` | BuffScope（internal set，AddBuff 时写入） |
| `Effects` | 数据侧 Effects 的深拷贝 |
| `TriggerResponder` | 触发响应器副本（Remaining 逐实例） |
| `TickResponder` | 寿命响应器副本（Remaining = 叠加值） |

### 3.2 BuffScope

```csharp
public enum BuffScope { Battle, Run }
```

- `Battle`：单场战斗内有效，BattleManager.EndBattle 清（§7.4）
- `Run`：整局 Run 内有效，跨战斗存活，RunManager 结束 Run 时清

---

## 4. 事件订阅（BuffEventHandler）

`Gameplay.Battle.Buff.BuffEventHandler`（纯 C#，BuffManager 构造持有）是 buff 与 EventBus 之间唯一的桥：**buff 实例不订阅任何事件，一次 Publish = 一次 Dispatch**——单实例 + Scope 标签保证「一个事件 = 一个批次 = 全局排序」。

- 构造：`Resources.Load<BuffEventDataSo>("BuffEvents/BuffEventData")`；资产缺失时记录 warning「buff 事件不路由」（其余功能不受影响）
- 逐行解析：TypeName 为空跳过；`Type.GetType` + `IsValueType` + `typeof(IEvent).IsAssignableFrom` 三重校验，不可用则 warning 跳过；`_subscriptions[mapping.Event] = BuffEventSubscription.Create(type, mapping.Event, manager)`。同一 Event 重复配对时保留最后一行，被覆盖的订阅先退订（防幽灵订阅：双重 Dispatch + Dispose 漏网）
- `ToEvent(evt)`：返回该配对的样例事件（测试面板模拟发布入口）
- `Publish(evt)`：强类型发布（触发 EventBus → Dispatch）
- `Dispose()`：全量退订 + 清空（RunManager 结束 Run 时调用，防 Run 重开幽灵订阅）

`BuffEventSubscription` 持退订/样例/发布三个闭包，经泛型胶水构造：缓存 `CreateGeneric<T>` 的 MethodInfo，`MakeGenericMethod(eventType)` 每类型仅反射一次；`CreateGeneric<T>`（`where T : struct, IEvent`）创建 `EventBinding<T>(_ => manager.Dispatch(evt))` 并 `EventBus<T>.Subscribe`。反射订阅泛型事件总线的先例为 EventBusUtil 的 IEvent 扫描。

---

## 5. 管理器（BuffManager）

`Gameplay.Battle.Buff.BuffManager`（纯 C#）：容器注册表 + 事件桶 + Scope。Run 级单实例（RunManager 持有），BattleManager 取引用并注入队列（§7.4）。

内部状态：

| 成员 | 语义 |
|------|------|
| `_containers` | `Dictionary<int, BuffContainer>`，键 = playerId |
| `_byEvent` | `Dictionary<BuffEvent, List<BuffRegistration>>`，事件桶；Registration = Runtime + 全局单调 Sequence（排序决胜键） |
| `_queue` | 当前战斗 ActionQueue（SetQueue 注入，战斗间保持 null 安全） |
| `_handler` | BuffEventHandler（构造持有，§4） |

### 5.1 容器注册

`RegisterContainer(BuffContainer)`：按 `container.PlayerId` 写入注册表。管理器对实例来源无感知；未注册载体的 AddBuff 直接 warning 丢弃。

### 5.2 AddBuff 与叠加合并

`AddBuff(BuffRuntime runtime, BuffScope scope)` 流程：

1. 容器检查：未注册 → warning 丢弃
2. `runtime.Scope = scope`
3. **OnAdd 触发**：`TriggerResponder.Event == OnAdd` 时按配置顺序构建 Effects → `InsertFrontBatch`（AddBuffAction 执行中 → depth+1 反应批）。OnAdd 每次添加都执行，与是否合并无关
4. **叠加合并**：`MaxStack >= 0` 且 `TickResponder.Count >= 0`（仅有限寿命可叠加）时，经 `container.FindByData(Data, scope)` 查找同资产同 Scope 已有实例；命中则合并：
   - `next = existing.Remaining + incoming.Remaining`
   - `MaxStack > 0` 时封顶 `Math.Max(MaxStack, existing.Remaining)`（**永不缩减**，现有叠加值不因溢出而下降）
   - 写入 `existing.TickResponder.Remaining`，新 runtime 丢弃，`PublishChanged` 返回
5. 未命中合并：`container.Add(runtime)`，两个响应器分别 `Register`；**纯 OnAdd**（TriggerResponder 为 OnAdd 且无 TickResponder）注册数为 0 → 执行后不留存；`PublishChanged`

`Register`：响应器为 null 或 Event == OnAdd 不注册（返回 false）；否则写入事件桶，Sequence = `_nextSequence++`。触发与寿命同事件时**一 runtime 一桶一登记**（Dispatch 两阶段各自从 runtime 读响应器）——同一事件既是触发又是寿命时，每事件各消费一次，不会双重触发/双重扣减。

**不可叠加（MaxStack < 0）**：每次 AddBuff 独立实例，各自持有一份注册，同事件各自触发。

### 5.3 Dispatch 两阶段流程

`Dispatch(BuffEvent evt)`（BuffEventHandler 转发）——桶为空直接返回：

**触发阶段（收集 → 排序 → 构建）：**

1. 遍历桶：`TriggerResponder != null && Event == evt && Consume()` → 命中（Every 门控在 Consume 内）；**耗尽当轮仍触发**——`Count >= 0 && Remaining <= 0` 时标记 exhausted，但效果保留
2. 命中排序：Priority 降序，同优先级按全局 Sequence 升序
3. 按命中顺序、每个效果按配置顺序构建 GA：`effect.Build(ResolveTargets(effect.TargetSpec, PlayerId, OwnerPlayerId))`；装配失败（targeted 目标不可用等）warning 跳过

**寿命阶段（结算 → 入队 → 移除）：**

4. 遍历桶：`TickResponder != null && Event == evt && Consume()` → 耗尽判定同触发侧，标记 exhausted。同一 runtime 触发与寿命同事件时，本轮触发执行效果、寿命结算递减，两者独立
5. `gas.Count > 0` → `_queue?.InsertFrontBatch(gas)`（反应批：先于队列其余条目执行）
6. 逐个 `RemoveBuff(exhausted)`——**先入队后移除**，耗尽当轮效果不丢失

### 5.4 查询与清理

- `HasBuff<T>(playerId) where T : BuffDataSo`：条件判定型 buff（眩晕等）的消费入口；EnemyAI 经敌方容器、CostSystem 经玩家容器调用
- `GetBuffs(playerId)`：载体 buff 列表（BuffMarkerView 刷新数据源）
- `RemoveBuff(runtime)`：容器移除 + 全桶注销 + `PublishChanged`
- `ClearScope(scope)`：BattleManager.EndBattle 调用，清 Battle 域（两侧容器内该 Scope 的 runtime + 全桶对应注销），容器本身保留
- `ClearAll()`：RunManager 结束 Run 调用，容器全清 + 事件桶清空，逐容器 `PublishChanged`
- `PublishChanged(playerId)` → `EventBus<BuffChangedEvent>`（`Utils.EventBus` 结构体事件，携带 playerId）

---

## 6. 载体容器与注册时机

`Gameplay.Battle.Buff.BuffContainer`（纯 C#）：自持 `List<BuffRuntime>` + 查询接口——「载体知道自己有什么」的查询入口，不是第二个管理器（装载/卸载/触发全在 BuffManager，容器方法均 internal）：

- `HasBuff<T>() where T : BuffDataSo`：按资产类型判定
- `FindByData(data, scope)`：叠加合并查找（同资产同 Scope 已有实例）

注册时机（保证授予目标恒已注册）：

- **玩家侧**：`PlayerController.Initialize(localPlayerId)`（BattleManager.Start 触发，LocalPlayerId 就绪后）创建容器并注册进 `RunManager.Instance.BuffManager`——Run 级对齐，玩家容器跨战斗存活
- **敌方侧**：`EnemyController` 在首次意图展示时懒构建（`TryBuildRuntime` 内）——首回合意图展示先于一切出牌，玩家授予敌方 buff 时容器必已注册

---

## 7. 集成

### 7.1 出牌管线（AddBuffPayload / AddBuffAction）

- `AddBuffPayload : EffectPayload`（`Data.Effect`，`[AddTypeMenu("Data/Effect/AddBuff")]`）：引用一个 `BuffDataSo`；`Build(selectedIds)` → `AddBuffAction(selectedIds[0], BattleManager.Instance.LocalPlayerId, _buff)`。载体 playerId 来自 TargetSpec 解析（SelfPlayer / OpponentPlayer），授予方 = 出牌上下文 LocalPlayerId——授予上下文与 buff 定义分离，同一资产可由多张卡引用、各自配置不同 TargetSpec
- `AddBuffAction : GameAction`（`Gameplay.Battle.ActionQueue.Actions`）：`ExecuteAsync` 内 `_buffData.CreateRuntime(_playerId, _ownerPlayerId)` → `BuffManager.AddBuff(runtime, BuffScope.Battle)`

### 7.2 目标解析

`ResolveTargets(TargetSpec, playerId, ownerPlayerId)`：

- `None` → 空列表；`SelfCarrier` → `[playerId]`（确定性目标直接解析）
- `Random` / `All` → `RandomTargetResolver.Resolve(spec, new CardTargetSource(ownerPlayerId, spec, null), RngSystem.BuffTarget)`——buff 触发效果与出牌共用候选宇宙，RNG 走独立 BuffTarget 通道（与卡牌随机目标、AI 选目标互不干扰）
- `Targeted` → null（队列执行中无交互，装配失败跳过）

### 7.3 展示

`BuffMarkerView`（UI，玩家侧 / 敌方侧各一）：订阅 `BuffChangedEvent`，按 `_playerId` 过滤刷新；文本每行「名称：描述」，`TickResponder.Remaining > 0` 时追加「 ×N」（叠加值）；图标显示首个 buff 的 `BuffIcon`；空时为「—」。

### 7.4 生命周期接线

| 时机 | 调用 | 说明 |
|------|------|------|
| BattleManager.Start | `BuffManager = runManager.BuffManager; BuffManager.SetQueue(ActionQueue)` | 战斗取 Run 级引用并注入队列 |
| 战斗结束（EndBattle） | `BuffManager.ClearScope(BuffScope.Battle)` | Battle 域清空，Run 域与容器保留 |
| 场景卸载兜底（OnDestroy） | `SetQueue(null)` + `ClearScope(BuffScope.Battle)` | 断开队列引用防悬垂；EndBattle 未走通时 Battle 域不残留 |
| Run 结束（RunManager） | `BuffManager.ClearAll()` + `BuffManager.Dispose()` | 容器与事件桶全清；路由退订防 Run 重开幽灵订阅 |

---

## 8. 文件清单

```
Assets/Scripts/Data/Buff/
  BuffEvent.cs                BuffEvent 枚举
  BuffResponder.cs            响应器（触发与寿命共用）
  BuffDataSo.cs               buff 定义资产（Effects + 双响应器 + MaxStack/Priority）
  BuffEventDataSo.cs          BuffEvent ⇋ IEvent 配对表资产
  BuffEventTypeDrawer.cs      IEvent 类型下拉 PropertyDrawer（#if UNITY_EDITOR）
Assets/Scripts/Gameplay/Battle/Buff/
  BuffRuntime.cs              运行时单元 + BuffScope
  BuffEventHandler.cs         配对表反射订阅工厂 + BuffEventSubscription
  BuffManager.cs              管理器（注册表 / 事件桶 / AddBuff 合并 / Dispatch / 查询清理）
  BuffContainer.cs            载体容器（存储 + 查询）
Assets/Scripts/Data/Effect/AddBuffPayload.cs        出牌效果：添加 buff
Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/AddBuffAction.cs   GA：数据 → 运行时实例
Assets/Scripts/UI/Buff/BuffMarkerView.cs            载体 buff 标记视图
Assets/Resources/BuffEvents/BuffEventData.asset     配对表资产（Inspector 创建）
```

---

## 9. 使用与验证

### 9.1 BuffEventData 资产接线（Inspector）

`Assets/Resources/BuffEvents/` 下经 `Create → Data/Buff/BuffEventData` 创建资产，配置五条配对（右列下拉选择对应 `Utils.EventBus` 结构体事件）：

| BuffEvent | TypeName（下拉） |
|-----------|-----------------|
| CardPlayed | CardPlayedEvent |
| PlayerTurnStarted | PlayerTurnStartedEvent |
| PlayerTurnEnded | PlayerTurnEndedEvent |
| NodeDestroyed | NodeDestroyedEvent |
| DrawFailed | DrawFailedEvent |

资产创建前，BuffEventHandler 记录「未找到 BuffEvents/BuffEventData 资产，buff 事件不路由」——buff 的直接添加（OnAdd）不受影响，事件响应不生效。

### 9.2 测试面板（BattleFieldTestInitiator Buff 面板）

- 载体选择（己方/敌方）+ 两个示例按钮：
  - 「+ 回合结束抽1 (触发1次)」：TriggerResponder = PlayerTurnEnded、Count = 1，Effects = DrawCardPayload——触发一次后耗尽移除
  - 「+ 持续2回合 (可叠加)」：MaxStack = 0，TickResponder = PlayerTurnEnded、Count = 2——纯寿命 buff，重复添加叠加（「×N」增长）
- 事件模拟按钮经 `BuffManager.EventHandler.Publish(PlayerTurnEnded / CardPlayed)`
- 移除 / 清空 / 修饰符查询日志（LogBuffs 显示「×Remaining」）

### 9.3 验证点

| 场景 | 预期 |
|------|------|
| 重复添加「持续2回合」 | 合并为一条，标记视图「×N」增长（MaxStack = 0 无上限；>0 封顶） |
| 添加「回合结束抽1」后模拟 PlayerTurnEnded | 抽卡入队（反应批先于其余条目），触发一次后 buff 消失 |
| 「持续2回合」经两次 PlayerTurnEnded | 第二次事件后 buff 耗尽移除 |
| 挂载即执行的 OnAdd buff | 添加时效果立即执行一次，不留存（标记视图无痕） |
| 眩晕类条件判定 buff | `HasBuff<眩晕数据资产类型>` 可查询（EnemyAI / CostSystem 消费） |
| 战斗结束 | Battle 域 buff 全清，Run 域保留至 Run 结束 |
