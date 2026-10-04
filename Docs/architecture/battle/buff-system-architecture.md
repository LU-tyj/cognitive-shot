---
title: Buff 系统架构（BuffPayload / BuffRuntime / BuffManager）
status: implemented
last_updated: 2026-10-04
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
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/07-economy-growth-system.md
---

# Buff 系统架构（BuffPayload / BuffRuntime / BuffManager）

**项目：** Cognitive Shot

---

## 1. 概述

### 1.1 定位与边界

Buff 的定义：**需要载体的、持续作用的效果**（触发型与被动型统一）。玩家卡牌效果、AI 操作、触发式效果三类领域变更统一经 GA 执行（effect-system-architecture.md）；Buff 系统的职责是另一条轴：**把"效果 + 触发条件 + 寿命 + 数值修改"装配成可管理、可确定排序的持续实体**。

分工一句话：**BuffContainer 管存储与查询，BuffManager 管装配与触发排序，ActionQueue 管执行。**

| 边界 | 内容 |
|------|------|
| 载体 | 玩家侧与敌方侧（`BuffContainer`，键 = playerId：己方 = `LocalPlayerId`，敌方 = `1 - LocalPlayerId`），不设节点/卡牌载体 |
| 来源 | 授予方 `ownerPlayerId`（不细化到卡牌/资产；叠加/合并身份键 = `BuffDataSo` 资产引用，与来源无关） |
| 生命周期 | Run 级单实例，战斗间存活；清理按 `Scope` 标签过滤；寿命与触发同构同桶：寿命 = Effects 留空的寿命型条目（响应事件 N 次，耗尽移除整个 buff） |
| 触发语义 | 只追加效果（响应事件 → 入队 GA），不修改或取消触发行动本身 |
| 被动 | 被动 = `StatBuffPayload` 携带 `StatModifier` 列表（数值修改被动），查询时经 `BuffManager.GetModifiedValue` 聚合——修改器生命周期 = buff 生命周期，移除即撤销 |
| 目标解析 | 触发效果的目标经 `RandomTargetResolver`（随机/全量选法，复用 TargetResolver 候选宇宙 + RandomManager）解析，不在 BuffManager 内硬编码 |
| 添加路径 | 战斗内经 `AddBuffAction`（GA）；战斗外（卡牌升级等）直调 `AddBuff` |

### 1.2 组件总览

| 类型 | 名称 | 输入 | 输出 | 作用 |
|------|------|------|------|------|
| 数据基类 | `BuffPayload` | `playerId`, `ownerPlayerId` | `BuffRuntime` | 数据 → 运行时实例的唯一边界（`CreateRuntime`） |
| 数据实现 | `TriggerBuffPayload` | — | `BuffRuntime` | 触发型 buff 数据：条目列表（含 Effects 留空的寿命型条目） |
| 数据实现 | `StatBuffPayload` | — | `BuffRuntime` | 被动/属性型 buff 数据：触发型 + `Modifiers` 列表 |
| 数据条目 | `BuffTriggerEntry` | — | — | 一个响应组 = 触发器 + 效果列表 + 优先级；Effects 留空 = 寿命型条目 |
| 数据数值 | `StatModifier` | — | — | 数值修改器：`StatType` + `ModOp` + `Value`，查询时聚合（§3.3） |
| 响应基类 | `BuffResponder` | — | — | 触发器基类：`EventType` + `Count/Remaining`（响应 N 次，耗尽移除） |
| 触发基类 | `BuffTrigger<TEvent>` | `TEvent` | `bool` | 泛型触发器：事件类型自动推导 + 强类型条件判定（`Evaluate`）；`Moment`：OnEvent / OnAdd |
| 触发实现 | `OnAddTrigger` | — | — | 挂载即触发一次（不入事件桶，不参与 Dispatch） |
| 资产 | `BuffDataSo` | — | `BuffRuntime` | 内容实体：名称/描述/图标 + 一个 `BuffPayload`，可跨卡引用 |
| 卡牌效果 | `AddBuffPayload` | 载体 id（目标解析） | `IGameAction` | 把"添加 buff"作为效果接入出牌管线 |
| GA | `AddBuffAction` | `playerId`, `ownerPlayerId`, `BuffDataSo` | `GameActionResult` | 战斗内添加 buff 的队列条目 |
| 载体容器 | `BuffContainer` | — | — | 载体实体侧存储：自持 buff 列表 + 查询接口，不做生命周期管理（§3.1） |
| 运行时 | `BuffRuntime` | — | — | 每实例状态：载体、归属玩家、Scope、条目副本、修改器副本 |
| 管理器 | `BuffManager` | `BuffRuntime`, `BuffScope` | `BuffChangedEvent` | 容器注册表 + 分发 / 排序 / 清理 / 查询 / 数值聚合；构造持有 `BuffEventRouter`，纯 C# |
| 订阅点 | `BuffEventRouter` | 领域事件 | `Dispatch<T>` | 每可路由事件类型一个 EventBinding，转发 `BuffManager.Dispatch`（§4.1）；`Dispose` 退订 |
| 目标解析 | `RandomTargetResolver` | `ITargetSource`, `RngSystem` | `List<int>` | 随机/全量目标解析服务：候选宇宙 + RandomManager 抽样（§5.2），出牌与 buff 共用 |
| 事件 | `BuffChangedEvent` | `playerId` | — | 载体 buff 变更广播（纯视图：标记刷新） |
| 视图 | `BuffMarkerView` | `BuffChangedEvent` | — | 载体标记：图标/名称/描述展示与刷新（玩家侧 / 敌方侧各一） |
| 队列扩展 | `ActionQueue.InsertFrontBatch` | `IReadOnlyList<IGameAction>` | — | 保序批量前端插入（一个事件的反应 = 一个批次） |

### 1.3 数据流链路

```mermaid
flowchart TB
    subgraph DATA["数据层（资产，Run 共享只读）"]
        BDS["BuffDataSo 资产<br/>BuffName / BuffDescription / BuffIcon + Payload"]
        BP["BuffPayload（多态基类）<br/>TriggerBuffPayload（Entries）<br/>StatBuffPayload（+ Modifiers）"]
        TE["BuffTriggerEntry<br/>Trigger + Effects + Priority<br/>（Effects 留空 = 寿命型条目）"]
        SM["StatModifier<br/>StatType + ModOp + Value"]
        BR["BuffResponder（触发器基类）<br/>EventType + Count / Remaining"]
        BT["BuffTrigger&lt;TEvent&gt;<br/>Moment（OnEvent / OnAdd）+ Evaluate"]
        IEF["IEffect 实例（复用效果管线）<br/>DrawCardPayload / AddBuffPayload…"]
        ABP["卡牌效果：AddBuffPayload<br/>（引用 BuffDataSo 资产）"]
        BDS --> BP --> TE
        BP --> SM
        TE --> BT
        TE --> IEF
        BT -.继承.-> BR
        ABP -.引用.-> BDS
    end

    subgraph ASSEMBLE["装配层（出牌流程，提交边界后）"]
        CR["CardPlayAssembler<br/>SelfPlayer → [owner] / OpponentPlayer → [1−owner]"]
        ABA["AddBuffAction<br/>playerId + ownerPlayerId + BuffDataSo"]
        ABP --> CR --> ABA
    end

    subgraph RUNTIME["运行时层（Run 级，战斗间存活）"]
        Q["ActionQueue<br/>Enqueue / InsertFrontBatch / 驱动循环 / 结算点"]
        BM["BuffManager（单实例）<br/>容器注册表 + _byEvent 索引 + Scope + GetModifiedValue"]
        BC["BuffContainer ×2（玩家侧 / 敌方侧）<br/>自持 buff 列表 + 查询接口"]
        RT["BuffRuntime<br/>PlayerId / OwnerPlayerId / Scope / Entries / Modifiers"]
        ABA -->|"Enqueue → ExecuteAsync"| Q
        Q -->|"CreateRuntime：数据 → 实例边界"| RT
        Q -->|"AddBuff(runtime, scope)：注册 + 容器装载"| BM
        BM --> BC
        BC --> RT
    end

    subgraph TRIGGER["触发层（事件驱动，同步分发）"]
        EV["领域事件<br/>CardPlayedEvent / PlayerTurnEndedEvent / …"]
        SUB["BuffEventRouter<br/>（每事件类型一个 EventBinding）"]
        DP["Dispatch<br/>① 收集（Evaluate 命中）② 排序 ③ 构建 + 扣次数 ④ 批量入队 + 耗尽移除"]
        RTR["RandomTargetResolver<br/>候选宇宙（TargetResolver）+ RandomManager 抽样"]
        EV --> SUB --> DP -->|"整批统一 depth"| Q
        DP -.随机/全量目标.-> RTR
        BM -.注册表查询.-> DP
    end

    subgraph VIEW["展示层（纯视图，订阅变更）"]
        MK["BuffMarkerView ×2<br/>订阅 BuffChangedEvent → 刷新本侧图标/名称/描述"]
    end
    BM -->|"Publish BuffChangedEvent { playerId }"| MK
```

---

## 2. 数据模型（Data）

### 2.1 BuffPayload 与 BuffDataSo

```csharp
// Assets/Scripts/Data/Buff/BuffPayload.cs
/// <summary>Buff 数据多态基类：类型即判别符，字段即参数（与 EffectPayload 同地位）。</summary>
[Serializable]
public abstract class BuffPayload
{
    /// <summary>数据 → 运行时实例的唯一边界；运行时状态逐实例复制，资产保持只读。
    /// playerId = 载体（己方 = LocalPlayerId，敌方 = 1 − LocalPlayerId），ownerPlayerId = 授予方。</summary>
    public abstract BuffRuntime CreateRuntime(int playerId, int ownerPlayerId);
}

// Assets/Scripts/Data/Buff/BuffDataSo.cs
[CreateAssetMenu(menuName = "Data/Buff/Buff", fileName = "BuffData")]
public class BuffDataSo : ScriptableObject
{
    public string BuffName;
    public string BuffDescription;
    public Sprite BuffIcon;

    [SerializeReference, SubclassSelector]
    public BuffPayload Payload;   // TriggerBuffPayload（触发）/ StatBuffPayload（触发 + 被动）多态

    public BuffRuntime CreateRuntime(int playerId, int ownerPlayerId)
    {
        var runtime = Payload.CreateRuntime(playerId, ownerPlayerId);
        runtime.Data = this;   // payload 不持有资产引用，数据引用在此回填
        return runtime;
    }
}
```

BuffDataSo 是**内容实体**（与 CardDataSo / EnemyAIDataSo 同类）：名称/描述/图标供载体标记展示。同一资产可被多张卡引用——单一事实来源保证展示一致，资产引用即 buff 身份（叠加/合并的身份键）；授予上下文（TargetSpec，加给谁）由卡侧 `AddBuffPayload` 配置（§5.2），不放在资产上。

### 2.2 TriggerBuffPayload / StatBuffPayload 与 BuffTriggerEntry

```csharp
// Assets/Scripts/Data/Buff/TriggerBuffPayload.cs
/// <summary>触发型 buff：条目列表（每条目 = 一个响应组）。寿命不设独立类：
/// 寿命 = Effects 留空的寿命型条目，Count 耗尽移除整个 buff。</summary>
[Serializable]
[AddTypeMenu("Data/Buff/Trigger")]
public class TriggerBuffPayload : BuffPayload
{
    public List<BuffTriggerEntry> Entries = new();

    public override BuffRuntime CreateRuntime(int playerId, int ownerPlayerId)
    {
        var runtime = new BuffRuntime(playerId, ownerPlayerId, null);
        foreach (var entry in Entries)
            if (entry != null)
                runtime.Entries.Add(entry.Clone());
        return runtime;
    }
}

// Assets/Scripts/Data/Buff/StatBuffPayload.cs
/// <summary>被动/属性型 buff 数据 = 触发型 + 数值修改器列表。
/// 继承（而非平级）使「触发 + 修改器」可组合：「下一张卡消耗为 0」= 寿命型条目
/// + StatModifier(CardCost, Override, 0)——条目耗尽移除整个 buff，修改器随之回收；
/// 纯被动 buff = Modifiers 非空 + 无条目；带时限的被动 = 再加寿命型条目。</summary>
[Serializable]
[AddTypeMenu("Data/Buff/Stat")]
public sealed class StatBuffPayload : TriggerBuffPayload
{
    [Tooltip("数值修改器：查询时经 BuffManager.GetModifiedValue 聚合（§3.3），buff 移除即撤销")]
    public List<StatModifier> Modifiers = new();

    public override BuffRuntime CreateRuntime(int playerId, int ownerPlayerId)
    {
        var runtime = base.CreateRuntime(playerId, ownerPlayerId);   // 先克隆条目
        foreach (var modifier in Modifiers)
            if (modifier != null)
                runtime.Modifiers.Add(modifier.Clone());
        return runtime;
    }
}

// Assets/Scripts/Data/Buff/StatModifier.cs
/// <summary>数值修改器数据：类型即判别符（StatType），Op 即运算。查询时聚合（§3.3）。
/// Source 不在此处：修改器聚合自活跃 buff，来源由聚合层标注（贡献 buff），无需序列化来源字段。</summary>
[Serializable]
public class StatModifier
{
    public StatType Type;
    public ModOp Op;
    [Tooltip("+24 填 24；+30% 填 0.3；Override 填目标值")]
    public float Value;

    public StatModifier Clone() => (StatModifier)MemberwiseClone();
}

public enum StatType
{
    CardCost,   // MVP：卡牌消耗（「下一张卡消耗为 0」）；随需求扩展（抽牌数 / 伤害 / HP…）
}

public enum ModOp
{
    Add,        // 平加：base + ΣValue
    Multiply,   // 乘算：base × Π(1 + Value)
    Override,   // 覆盖：取最后添加的覆盖值
}

// Assets/Scripts/Data/Buff/TriggerBuffPayload.cs（同文件）
/// <summary>一个响应组 = 触发器 + 效果列表 + 优先级；Effects 留空 = 寿命型条目（只计时不产效果）。
/// 数据与运行时同型：Clone 出的条目直接承载触发器 Remaining 计数，无独立 EntryRuntime。</summary>
[Serializable]
public class BuffTriggerEntry
{
    [SerializeReference, SubclassSelector] public BuffTrigger Trigger;          // 多态：条件自带参数 + 可触发次数（Count/Remaining 继承自 BuffResponder）
    [Tooltip("留空 = 寿命型条目：只计时不产效果，Count 耗尽移除整个 buff")]
    [SerializeReference, SubclassSelector] public List<IEffect> Effects = new();
    [Tooltip("同事件命中时，大者先执行")] public int Priority;

    public BuffTriggerEntry Clone() => new BuffTriggerEntry
    {
        Trigger = Trigger?.Clone() as BuffTrigger,
        Effects = Effects.Where(e => e != null).Select(e => e.Clone()).ToList(),
        Priority = Priority,
    };
}
```

### 2.3 触发器（BuffResponder 基类）

触发器共享 `BuffResponder` 基类：本质是"**响应某事件 N 次**"——命中即构建效果、耗尽移除整个 buff。**寿命不设独立类**：寿命 = Effects 留空的寿命型条目，与触发条目同构同桶，"持续 3 回合"即 `PlayerTurnEndedTrigger`（Count 3）+ 空 Effects。`Count < 0` 表示永久。目标选择不在触发器上——触发器只做条件判定，效果目标由 Dispatch 经 `TargetSpec` 解析（§5.2）。

```csharp
// Assets/Scripts/Data/Buff/BuffResponder.cs
/// <summary>触发器基类：事件类型 + 响应次数。Remaining 为逐实例计数（Clone 拷贝初始值，AddBuff 时 Reset）。</summary>
[Serializable]
public abstract class BuffResponder
{
    /// <summary>声明的领域事件：BuffManager 注册表按此分桶（OnAdd 触发器返回 null，不注册）。</summary>
    public abstract Type EventType { get; }

    [Tooltip("<0 = 永久；>0 = 响应次数（触发条目 = 可触发次数；寿命型条目 = 寿命计数），耗尽移除")]
    public int Count = -1;

    /// <summary>剩余响应次数（运行时状态）。</summary>
    public int Remaining;

    public virtual void Reset() => Remaining = Count;
    public virtual BuffResponder Clone() => (BuffResponder)MemberwiseClone();
    public virtual void Validate() { }
}

// Assets/Scripts/Data/Buff/BuffTrigger.cs
/// <summary>触发器基类：触发时机 + 条件判定。判定必须无副作用（只更新自身计数状态），目标选择不在此处。</summary>
[Serializable]
public abstract class BuffTrigger : BuffResponder
{
    /// <summary>触发时机：OnEvent = 事件驱动（默认）；OnAdd = 挂载即触发一次（不入事件桶）。</summary>
    public virtual TriggerMoment Moment => TriggerMoment.OnEvent;

    /// <summary>条件判定：命中返回 true（可更新自身累计状态，如 NodeDestroyedTrigger 的计数）。</summary>
    public abstract bool Evaluate(IEvent e);
}

public enum TriggerMoment { OnEvent, OnAdd }

/// <summary>泛型触发器基类：事件类型自动推导（无需手写 EventType），Evaluate 强类型（无需装箱判定）。</summary>
[Serializable]
public abstract class BuffTrigger<TEvent> : BuffTrigger where TEvent : struct, IEvent
{
    public sealed override Type EventType => typeof(TEvent);
    public sealed override bool Evaluate(IEvent e) => e is TEvent typed && Evaluate(typed);
    protected abstract bool Evaluate(TEvent e);
}

// Assets/Scripts/Data/Buff/Triggers/OnAddTrigger.cs
/// <summary>挂载即触发：AddBuff 时立即构建效果入队一次，随后条目结束（不注册、不参与 Dispatch）。
/// 战斗外添加路径（升级直调 AddBuff）无队列执行上下文，OnAdd 条目仅用于战斗内添加的 buff。</summary>
[Serializable]
[AddTypeMenu("Data/Buff/OnAdd")]
public sealed class OnAddTrigger : BuffTrigger
{
    public override TriggerMoment Moment => TriggerMoment.OnAdd;
    public override Type EventType => null;             // 不订阅
    public override bool Evaluate(IEvent e) => false;   // 永不命中
}
```

MVP 触发器集（全部订阅已有事件，无需扩展事件载荷；条件参数与可触发次数 `Count` 正交——前者是命中判定参数，后者是响应次数上限）：

| 触发器 | 基类（订阅事件） | 条件参数 | 典型效果 |
|--------|-----------------|---------|---------|
| `CardPlayedTrigger` | `BuffTrigger<CardPlayedEvent>` | — | 打出卡牌后抽牌 / 得卡 |
| `PlayerTurnStartedTrigger` | `BuffTrigger<PlayerTurnStartedEvent>` | — | 回合开始类效果 |
| `PlayerTurnEndedTrigger` | `BuffTrigger<PlayerTurnEndedEvent>` | `Every`（每 N 回合，自身累计状态） | 回合结束类效果 |
| `NodeDestroyedTrigger` | `BuffTrigger<NodeDestroyedEvent>` | `Every`（每 N 个，自身累计状态） | 节点被摧毁后抽牌等 |
| `DrawFailedTrigger` | `BuffTrigger<DrawFailedEvent>` | — | 抽牌失败联动（加速终结） |
| `OnAddTrigger` | 不订阅 | — | 获得 buff 时立即触发（挂载即触发一次） |

约束与扩展点：

- **`EventType` 必须是具体事件类型，不是 `IEvent`**：它是 `_byEvent` 事件桶的键，`Dispatch<T>` 以 `typeof(T)` 查桶，事件总线也是每事件类型一条独立 `EventBus<T>`——若返回 `typeof(IEvent)`，所有触发器落入同一 `IEvent` 桶，按具体类型查找永不命中。泛型基类中 `typeof(TEvent)` 恰好就是桶键，因此子类无需手写。
- **寿命型条目**：Effects 留空的条目只计时不产效果，`Count` 耗尽移除整个 buff（「持续 3 回合」= `PlayerTurnEndedTrigger` Count 3）；与触发条目同桶同路径，同一事件既是触发源又是寿命条目时，命中入队先于耗尽移除（§4.2 ④）。寿命型条目的 `Evaluate` 照常生效——条件持续（如「若 X 则计一回合」）为免费能力。
- **触发器不带目标提取**：命中后效果目标由 Dispatch 经 `effect.TargetSpec` 解析（`None` / `SelfCarrier` 确定性解析；`Random` / `All` 经 RandomTargetResolver，§5.2）。反伤类（"受击后对攻击来源造成伤害"）需要事件载荷目标提取（攻击来源字段）——不属于随机目标解析域，列为扩展点（§7）。
- **`NodeDestroyedEvent` / `AttackResolvedEvent` 到达时节点已摧毁**（由 `BattleFieldModel.DestroyNode` 发布）：以被摧毁节点为目标的效果会在 `Validate` 被跳过——MVP 触发器集不含此类目标，`Targeted` 解析留待扩展点。
- 需要"己方"判定的触发器（如己方核心被摧毁）在 `Evaluate` 内经 `BattleManager.Instance.BattlefieldModel` 取上下文（先例：CardPlayAssembler 的 Instance 访问），或未来扩展 `Evaluate` 签名。
- OnAdd 条目在 `AddBuff` 内直接构建入队，不走事件桶、不参与 Dispatch 排序。
- 序列化注意：`BuffTrigger<TEvent>` 泛型基类经 `[SerializeReference, SubclassSelector]` 序列化时 Unity 只记录具体子类类型（MVP 触发器均为 sealed 具体类），泛型参数不参与序列化，无碍。

### 2.4 命名逻辑（Payload / Entry / Runtime / Registration）

四个后缀各司一职，无重复：

| 后缀 | 含义 | Effect 侧对应 | 示例 |
|------|------|--------------|------|
| `Payload` | 数据：资产内嵌、Inspector 配置的多态类 | `EffectPayload` | `TriggerBuffPayload`、`StatBuffPayload`、`AddBuffPayload` |
| `Entry` | 数据组合条目：把触发器与效果列表绑成一组（Buff 特有的响应组结构） | 无对应 | `BuffTriggerEntry` |
| `Runtime` | 运行时实例：数据 Clone 后的逐实例可变状态 | CardModel 构造时 `effect.Clone()` 的副本 | `BuffRuntime` |
| `Registration` | 管理器登记条目：运行态索引（指向 runtime + 排序键），Manager 内部 | 无对应 | `BuffRegistration` |

**数据与运行时同型**：`BuffTriggerEntry.Clone()` 同时承担"数据副本"与"运行时状态容器"（触发器 `Remaining` 计数直接长在 Clone 出的条目上），与 Effect 的 Clone 惯例一致——数据类直接当运行时实例用，因此**不设独立的 `BuffEntryRuntime`**。`BuffRuntime` 保留是因为它聚合了组装态信息（载体、归属玩家、资产引用、条目副本），这些在数据侧分散于方法参数中。

| Effect 侧 | Buff 侧 |
|-----------|---------|
| `CardDataSo._effects`（资产静态数据） | `BuffDataSo.Payload`（资产静态数据） |
| CardModel 构造时 `effect.Clone()` | `AddBuffAction` 执行时 `CreateRuntime()`（内部逐条目 Clone） |
| `CardModel.Effects`（消费方只读运行时副本） | `BuffRuntime`（Manager 只登记运行时实例） |
| Run 升级改 CardModel.Effects 副本 | Run 升级换资产引用（数值变体 = 新资产惯例），或调用方改实例后再 Add |

存盘语义：存档的是**数据**（Run 域 buff 的 `BuffPayload` 数据随升级/遗物系统持久化），运行时注册表与容器内容都是派生物，Run 加载后容器随实体重建、再 `AddBuff` 重挂；`BuffRuntime` 不参与序列化。

---

## 3. 运行时模型（Runtime）

### 3.1 BuffContainer（载体容器）

载体实体侧存储：每个载体（玩家侧 / 敌方侧）持一个容器，**自己知道身上有什么 buff**；容器不做生命周期管理（触发 / 递减 / 清理全归 BuffManager），只做存储与查询。

```csharp
// Assets/Scripts/Gameplay/Battle/Buff/BuffContainer.cs
/// <summary>载体容器（纯 C#）：自持 buff 列表 + 查询接口。装载/卸载由 BuffManager 调（internal），
/// 生命周期与触发全在管理器——容器是"载体知道自己有什么"的查询入口，不是第二个管理器。</summary>
public sealed class BuffContainer
{
    public int PlayerId { get; }               // 载体键：己方 = LocalPlayerId，敌方 = 1 − LocalPlayerId
    private readonly List<BuffRuntime> _buffs = new();

    public IReadOnlyList<BuffRuntime> Buffs => _buffs;

    public BuffContainer(int playerId) { PlayerId = playerId; }

    /// <summary>条件判定型 buff 查询（眩晕等）：EnemyAI 经敌方容器、CostSystem 经玩家容器调用。</summary>
    public bool HasBuff<T>() where T : BuffDataSo
        => _buffs.Any(r => r.Data is T);

    internal void Add(BuffRuntime runtime) => _buffs.Add(runtime);
    internal bool Remove(BuffRuntime runtime) => _buffs.Remove(runtime);
    internal int RemoveWhere(Func<BuffRuntime, bool> predicate) => _buffs.RemoveAll(r => predicate(r));
}
```

容器归属与注册：

| 侧 | 归属 | 注册时机 |
|----|------|---------|
| 玩家侧 | `BattleManager` 构造并持有（与 EmberManager 同模式——玩家无实体对象） | BuffManager 构造后、`Start` 就绪 `LocalPlayerId` 时注册（容器键 = LocalPlayerId，Awake 阶段未知） |
| 敌方侧 | `EnemyController` 构造并持有（与 EnemyAIRuntime 同模式） | 首次意图阶段懒构建（`TryBuildRuntime` 同款守卫：BattleManager 就绪后构建运行时 + 容器一并注册；首回合意图展示先于一切出牌，玩家授予敌方 buff 时容器必已存在） |

### 3.2 BuffRuntime

```csharp
// Assets/Scripts/Gameplay/Battle/Buff/BuffRuntime.cs
public sealed class BuffRuntime
{
    public int PlayerId { get; }               // 载体（容器键）
    public int OwnerPlayerId { get; }          // 授予方（添加时由装配方解析——§5.3）
    public BuffDataSo Data { get; internal set; }   // 只读资产引用（名称/描述/图标——UI 标记数据源；叠加/合并身份键）。
                                                    // payload 不持有资产引用，BuffDataSo.CreateRuntime 回填（internal set）
    public BuffScope Scope { get; internal set; }   // AddBuff 时标注（Battle / Run）
    public List<BuffTriggerEntry> Entries { get; } = new();   // 逐条目深拷贝（触发器计数为每实例状态；寿命型条目 = Effects 留空）
    public List<StatModifier> Modifiers { get; } = new();     // 数值修改器副本（查询时聚合，§3.3）

    public BuffRuntime(int playerId, int ownerPlayerId, BuffDataSo data)
    {
        PlayerId = playerId;
        OwnerPlayerId = ownerPlayerId;
        Data = data;
    }
}

public enum BuffScope { Battle, Run }
```

### 3.3 BuffManager（容器注册表 + 事件桶 + Scope + 数值聚合）

纯 C#，BattleManager 持有（与 EmberManager / ProbabilityManager 同模式）；BattleManager 为场景级单例，随 Run 存活，因此 Run 域 buff 跨战斗保留。`BuffChangedEvent`（`{ int PlayerId }`）与其余领域事件同置于 `Utils/EventBus/Events.cs`——纯视图事件（BuffManager 只发布不订阅，不进入 Dispatch 管线）。

```csharp
// Assets/Scripts/Gameplay/Battle/Buff/BuffManager.cs
public sealed class BuffManager
{
    private readonly Dictionary<int, BuffContainer> _containers = new();   // 载体注册表：查询/清理（容器自持 buff 列表）
    private readonly Dictionary<Type, List<BuffRegistration>> _byEvent = new();   // 事件桶：分发
    private readonly ActionQueue _queue;
    private readonly BuffEventRouter _router;   // 订阅点独立类（§4.1）：管理器不持有逐事件绑定
    private long _nextSequence;

    public BuffManager(ActionQueue queue)
    {
        _queue = queue;
        _router = new BuffEventRouter(this);
    }

    /// <summary>订阅退订：场景卸载时随 ClearAll 一并调用（BattleManager.OnDestroy）。</summary>
    public void Dispose() => _router.Dispose();

    /// <summary>载体注册：玩家侧容器由 BattleManager、敌方侧容器由 EnemyController 注册（§3.1）。</summary>
    public void RegisterContainer(BuffContainer container)
        => _containers[container.PlayerId] = container;

    /// <summary>纯注册：管理器对实例来源无感知（资产克隆 / 升级修改 / 程序构建均可）。OnAdd 条目触发后结束，不入事件桶。</summary>
    public void AddBuff(BuffRuntime runtime, BuffScope scope)
    {
        if (!_containers.TryGetValue(runtime.PlayerId, out var container))
        {
            Debug.LogWarning($"[BuffManager] 载体 {runtime.PlayerId} 未注册，丢弃 buff");
            return;
        }
        runtime.Scope = scope;
        container.Add(runtime);
        bool registered = false;
        foreach (var entry in runtime.Entries)
        {
            if (entry == null || entry.Trigger == null) continue;   // 资产误配防御：空条目/空触发器不注册
            if (entry.Trigger.Moment == TriggerMoment.OnAdd)
            {
                FireOnAdd(runtime, entry);   // 挂载即触发一次，随后条目结束
                continue;
            }
            entry.Trigger.Reset();
            if (!_byEvent.TryGetValue(entry.Trigger.EventType, out var bucket))
            {
                bucket = new List<BuffRegistration>();
                _byEvent[entry.Trigger.EventType] = bucket;
            }
            bucket.Add(new BuffRegistration
            {
                Runtime = runtime,
                Entry = entry,
                Sequence = _nextSequence++,
            });
            registered = true;
        }
        if (!registered && runtime.Modifiers.Count == 0)   // 纯 OnAdd buff：一次性效果，不留注册；
        {                                                  // 仅 Modifiers 的被动 buff（StatBuffPayload）无登记也须保留
            container.Remove(runtime);
            return;
        }
        PublishChanged(runtime.PlayerId);
    }

    /// <summary>OnAdd 触发：按条目配置顺序构建入队（AddBuffAction 执行中 → depth+1 反应批）。</summary>
    private void FireOnAdd(BuffRuntime runtime, BuffTriggerEntry entry)
    {
        var gas = new List<IGameAction>();
        foreach (var effect in entry.Effects)
        {
            if (effect == null) continue;
            var ga = effect.Build(ResolveTargets(effect.TargetSpec, runtime.PlayerId, runtime.OwnerPlayerId));
            if (ga == null) { Debug.LogWarning("[BuffManager] OnAdd 效果装配失败，跳过"); continue; }
            gas.Add(ga);
        }
        if (gas.Count > 0) _queue.InsertFrontBatch(gas);
    }

    public void RemoveBuff(BuffRuntime runtime)
    {
        if (_containers.TryGetValue(runtime.PlayerId, out var container))
            container.Remove(runtime);
        foreach (var regs in _byEvent.Values)
            regs.RemoveAll(r => r.Runtime == runtime);   // 该 runtime 的全部登记（触发条目 / 寿命型条目同构）一并移除
        PublishChanged(runtime.PlayerId);
    }

    /// <summary>战斗结束：BattleManager.EndBattle 调用，清 Battle 域（两侧容器，容器本身保留）。</summary>
    public void ClearScope(BuffScope scope)
    {
        foreach (var container in _containers.Values)
            if (container.RemoveWhere(r => r.Scope == scope) > 0)
                PublishChanged(container.PlayerId);
        foreach (var regs in _byEvent.Values)
            regs.RemoveAll(r => r.Runtime.Scope == scope);
    }

    /// <summary>场景卸载：容器全清 + 事件桶清空，逐容器 PublishChanged（BattleManager.OnDestroy）。</summary>
    public void ClearAll()
    {
        _byEvent.Clear();
        foreach (var container in _containers.Values)
        {
            container.RemoveWhere(_ => true);
            PublishChanged(container.PlayerId);
        }
    }

    private void PublishChanged(int playerId)
        => EventBus<BuffChangedEvent>.Publish(new BuffChangedEvent { PlayerId = playerId });

    /// <summary>状态查询（便捷转发）：眩晕等"条件判定型"buff 的消费入口；EnemyAI 亦可直接经敌方容器调用（§3.1）。</summary>
    public bool HasBuff<T>(int playerId) where T : BuffDataSo
        => _containers.TryGetValue(playerId, out var container) && container.HasBuff<T>();

    /// <summary>载体 buff 列表（标记视图刷新数据源）。</summary>
    public IReadOnlyList<BuffRuntime> GetBuffs(int playerId)
        => _containers.TryGetValue(playerId, out var container)
            ? container.Buffs
            : Array.Empty<BuffRuntime>();

    /// <summary>数值查询：聚合载体全部活跃 buff 的 StatModifier，产出修正后数值。
    /// 修改器生命周期 = buff 生命周期：buff 移除后查询自然不再计入，暂时性加成无需手动回收路径。</summary>
    public float GetModifiedValue(int playerId, StatType type, float baseValue)
    {
        float value = baseValue;
        var overrides = new List<StatModifier>();
        foreach (var modifier in GetModifiers(playerId, type))
        {
            switch (modifier.Op)
            {
                case ModOp.Add:      value += modifier.Value; break;
                case ModOp.Multiply: value *= 1f + modifier.Value; break;
                case ModOp.Override: overrides.Add(modifier); break;
            }
        }
        if (overrides.Count > 0) value = overrides[^1].Value;   // 多个覆盖值取最后添加者
        return value;
    }

    public IReadOnlyList<StatModifier> GetModifiers(int playerId, StatType type)
    {
        var result = new List<StatModifier>();
        if (_containers.TryGetValue(playerId, out var container))
            foreach (var runtime in container.Buffs)
                foreach (var modifier in runtime.Modifiers)
                    if (modifier.Type == type)
                        result.Add(modifier);
        return result;
    }
}

internal sealed class BuffRegistration
{
    public BuffRuntime Runtime;
    public BuffTriggerEntry Entry;   // 总非空：触发条目与寿命型条目同构
    public long Sequence;    // 全局单调递增，排序决胜键
}
```

消费方约定：任何受数值修改影响的判定（代价、抽牌数、伤害等）必须经 `GetModifiedValue` 查询，不能直读原始字段——`CostSystem` 接入是后续工作（§7）。查询按「Add → Multiply → Override」顺序聚合，结果确定且与 buff 添加顺序无关（除多覆盖值取最后者）。

### 3.4 生命周期与清理

| 场景 | 路径 | 结果 |
|------|------|------|
| 战斗内添加（卡牌效果 / AI） | `AddBuffAction`（GA 入队）→ `AddBuff(..., Battle)` | 战斗结束清除 |
| 战斗外添加（卡牌升级 / 遗物） | 升级系统直调 `AddBuff(..., Run)` | 随 Run 存活 |
| 挂载即触发（OnAdd 条目） | `AddBuff` 内 `FireOnAdd` → `InsertFrontBatch` | 纯 OnAdd buff 触发完即完成，不留注册 |
| 战斗结束 | `BattleManager.EndBattle` → `ClearScope(Battle)` | 两侧容器 Battle 域清空；容器与 Run 域 buff 保留（跨战斗成长） |
| 条目耗尽（触发型 / 寿命型） | Dispatch 构建步扣 `Trigger.Remaining` 至 0 → `RemoveBuff`（条目耗尽移除整个 buff） | 耗尽当轮的触发先入队后移除（回合结束瞬间的触发仍有效）；寿命型条目同路径 |
| 修改器撤销 | buff 移除（条目耗尽 / 清理）→ 查询聚合不再计入 | 被动加成自动回收，无手动撤销路径 |
| 场景卸载 | `BattleManager.OnDestroy` → `ClearAll()` | 全部清空 |

Run 域 buff 跨战斗存活的前提：BattleManager 与容器随 Run 存活（单场景多场战斗）；跨场景的 Run 持久化属存盘系统范畴（§2.4 存盘语义）。

---

## 4. 触发与分发（Dispatch）

### 4.1 中央订阅点（BuffEventRouter）

订阅样板独立为 `BuffEventRouter`：BuffManager 只暴露 `Dispatch<T>`，路由器持有全部 EventBinding 并转发，**buff 实例不订阅任何事件**。一个事件类型 = 一个订阅点 = 一次 `Dispatch` 调用 = 一次 Publish 的全部命中集合，批界由结构保证。事件桶空时 `Dispatch` 直接返回，无每帧扫描、无懒订阅状态机。

```csharp
// Assets/Scripts/Gameplay/Battle/Buff/BuffEventRouter.cs
/// <summary>buff 系统的中央订阅点（纯 C#）：每可路由事件类型一个 EventBinding，转发 BuffManager.Dispatch。
/// 管理器只管注册表 / 分发 / 清理 / 查询，订阅样板与逐事件绑定归路由器；
/// 新增事件类型 = 路由器加一行绑定，管理器零改动；Dispose 退订（场景卸载防重复订阅）。</summary>
public sealed class BuffEventRouter : IDisposable
{
    private readonly EventBinding<CardPlayedEvent> _onCardPlayed;
    private readonly EventBinding<PlayerTurnStartedEvent> _onPlayerTurnStarted;
    private readonly EventBinding<PlayerTurnEndedEvent> _onPlayerTurnEnded;
    private readonly EventBinding<NodeDestroyedEvent> _onNodeDestroyed;
    private readonly EventBinding<DrawFailedEvent> _onDrawFailed;

    public BuffEventRouter(BuffManager manager)
    {
        _onCardPlayed = Bind<CardPlayedEvent>(manager.Dispatch);
        _onPlayerTurnStarted = Bind<PlayerTurnStartedEvent>(manager.Dispatch);
        _onPlayerTurnEnded = Bind<PlayerTurnEndedEvent>(manager.Dispatch);
        _onNodeDestroyed = Bind<NodeDestroyedEvent>(manager.Dispatch);
        _onDrawFailed = Bind<DrawFailedEvent>(manager.Dispatch);
    }

    private static EventBinding<T> Bind<T>(Action<T> handler) where T : IEvent
    {
        var binding = new EventBinding<T>(handler);
        EventBus<T>.Subscribe(binding);
        return binding;
    }

    public void Dispose()
    {
        EventBus<CardPlayedEvent>.Unsubscribe(_onCardPlayed);
        EventBus<PlayerTurnStartedEvent>.Unsubscribe(_onPlayerTurnStarted);
        EventBus<PlayerTurnEndedEvent>.Unsubscribe(_onPlayerTurnEnded);
        EventBus<NodeDestroyedEvent>.Unsubscribe(_onNodeDestroyed);
        EventBus<DrawFailedEvent>.Unsubscribe(_onDrawFailed);
    }
}
```

### 4.2 Dispatch 管线

```csharp
/// <summary>事件分发入口（BuffEventRouter 转发）：按具体事件类型查桶。
/// ① 收集 ② 排序 ③ 构建 + 扣次数 ④ 批量入队 + 耗尽移除——寿命型条目（Effects 留空）与触发条目同路径。</summary>
internal void Dispatch<T>(T e) where T : IEvent
{
    if (!_byEvent.TryGetValue(typeof(T), out var registrations)) return;

    // ① 收集：逐条 Evaluate（寿命型条目与触发条目同桶判定）
    var hits = new List<BuffRegistration>();
    foreach (var reg in registrations)
        if (reg.Entry.Trigger.Evaluate(e))
            hits.Add(reg);

    // ② 排序：Priority 降序 → 注册序号升序（两步完全确定，无第三键）
    if (hits.Count > 0)
        hits.Sort((a, b) =>
            a.Entry.Priority != b.Entry.Priority
                ? b.Entry.Priority.CompareTo(a.Entry.Priority)
                : a.Sequence.CompareTo(b.Sequence));

    // ③ 构建 + 扣次数 + 收集耗尽者（效果目标经 effect.TargetSpec 解析，§5.2；寿命型条目不产 GA）
    var gas = new List<IGameAction>();
    var exhausted = new List<BuffRuntime>();
    foreach (var reg in hits)
    {
        var trigger = reg.Entry.Trigger;
        if (trigger.Remaining == 0) continue;                   // 同事件内已耗尽防御
        if (trigger.Remaining > 0 && --trigger.Remaining == 0)
            exhausted.Add(reg.Runtime);

        foreach (var effect in reg.Entry.Effects)
        {
            if (effect == null) continue;
            var ga = effect.Build(ResolveTargets(effect.TargetSpec, reg.Runtime.PlayerId, reg.Runtime.OwnerPlayerId));
            if (ga == null) { Debug.LogWarning("[BuffManager] 效果装配失败，跳过"); continue; }
            gas.Add(ga);
        }
    }

    // ④ 批量入队（整批保序、统一 depth、单点上限检查）后移除耗尽者：
    //    耗尽当轮的触发已入队不丢失——同一事件既是触发源又是寿命条目时（如回合结束）亦然
    if (gas.Count > 0)
        _queue.InsertFrontBatch(gas);

    foreach (var runtime in exhausted)
        RemoveBuff(runtime);   // 构建后移除：本事件内不再二次命中
}

/// <summary>效果目标解析：触发器不携带目标，目标维度在效果侧（与出牌效果同构）。
/// 确定性目标（None / SelfCarrier）直接解析；随机 / 全量经 RandomTargetResolver（§5.2），
/// 不在管理器内硬编码；Targeted 队列执行中无交互，不可用。</summary>
private IReadOnlyList<int> ResolveTargets(TargetSpec spec, int playerId, int ownerPlayerId)
{
    switch (spec.TargetType)
    {
        case TargetType.None:
            return Array.Empty<int>();
        case TargetType.SelfCarrier:
            return new[] { playerId };
        default:
            switch (spec.SelectionMode)
            {
                case SelectionMode.Random:
                case SelectionMode.All:
                    return RandomTargetResolver.Resolve(
                        spec,
                        new CardTargetSource(ownerPlayerId, spec, /* expander */ null),
                        RngSystem.BuffTarget);
                default:
                    return null;   // Targeted：队列执行中不可用，跳过
            }
    }
}
```

### 4.3 排序规则

| 键 | 规则 | 来源 |
|----|------|------|
| ① Priority | 降序（大者先执行） | `BuffTriggerEntry.Priority` 配置字段（默认 0） |
| ② Sequence | 升序（先添加先执行） | BuffManager 全局单调计数，AddBuff 时分配 |

`(Priority, Sequence)` 组合全序且 Sequence 唯一——相同游戏流程下（添加顺序由 GA 队列保证确定）排序结果必然相同，无需稳定排序保证。

### 4.4 批次与结算

| 问题 | 规则 |
|------|------|
| 一个事件的反应何时执行 | 同步收集入队；队列驱动到该批次时执行（队列空闲 → 立即启动驱动；执行中 → 当前 GA 完成后） |
| 批次内顺序 | §4.3 排序结果（整批保序，`InsertFrontBatch` 不反转） |
| 批次深度 | 队列空闲 → 0（与后续顶层效果同批结算）；执行中 → 当前执行 depth + 1（反应） |
| 结算点 | 沿用 effect-system §4.4：批次结束 + 下一条目 depth 更低或队列清空 → 结算一次 |
| 嵌套反应 | buff GA 执行中发布事件 → 二次 Dispatch → 新批次 depth + 1；depth 上限（默认 8）在 `InsertFrontBatch` 单点检查 |
| 触发先行 | 打出类事件（`CardPlayedEvent` 发布在效果入队之前）→ buff 反应先于本卡效果执行，与 effect-system 的弃牌触发先行同源 |
| OnAdd 触发 | `AddBuff` 时构建入队：`AddBuffAction` 执行中 → depth + 1（反应批）；不入事件桶、不参与 Dispatch 排序 |
| 耗尽移除 | Dispatch ④：构建入队之后移除耗尽者——同一事件既是触发源又是寿命条目时不丢触发（寿命型条目同路径） |

---

## 5. 与现有系统的接缝

### 5.1 集成点

| 位置 | 内容 |
|------|------|
| `Assets/Scripts/Utils/EventBus/Events.cs` | `CardPlayedEvent { int CardId }`（打出卡牌、效果入队前发布）、`BuffChangedEvent { int PlayerId }`（载体 buff 变更广播，纯视图） |
| `Assets/Scripts/Gameplay/Target/TargetType.cs` | `SelfPlayer`（授予己方：按来源玩家解析）、`OpponentPlayer`（授予敌方：`1 − owner`，敌方增益代价消费方）、`SelfCarrier`（buff 效果目标：以自身载体解析，§5.2） |
| `Assets/Scripts/Gameplay/Card/Runtime/CardPlayAssembler.cs` | `ResolveEffectTargets` 分支：`SelfPlayer` → `[card.OwnerPlayerId]`、`OpponentPlayer` → `[1 − card.OwnerPlayerId]`；随机/全量目标抽取经 `RandomTargetResolver`（§5.2） |
| `Assets/Scripts/Gameplay/Card/Runtime/CardPlayer.cs` | `CommitPlay` 内 `PlayCard` 之后、效果入队之前发布 `CardPlayedEvent`（buff 反应经 InsertFrontBatch 插到队首，先于本卡效果） |
| `Assets/Scripts/Gameplay/Battle/ActionQueue/ActionQueue.cs` | `InsertFrontBatch(IReadOnlyList<IGameAction>)`：保序、统一 depth（空闲 = 0 / 执行中 = 当前 + 1）、单点上限检查 |
| `Assets/Scripts/Managers/BattleManager.cs` | Awake 构造并持有 `BuffManager`（注入 ActionQueue）；`Start` 就绪 LocalPlayerId 后构造玩家侧 `BuffContainer` 并注册；`EndBattle` 调 `ClearScope(Battle)`；`OnDestroy` 调 `ClearAll()` + `Dispose()`（路由器退订） |
| `Assets/Scripts/Gameplay/Enemy/EnemyAI/EnemyController.cs` | 首次意图阶段懒构建敌方侧 `BuffContainer` 并注册（`TryBuildRuntime` 同款守卫，§3.1） |
| `Assets/Scripts/Managers/RandomManager.cs` | `RngSystem.BuffTarget` 通道（buff 触发随机目标抽样，与出牌随机流隔离） |
| `Assets/Scripts/Test/BattleFieldTestInitiator.cs` | Buff 测试面板：AddBuff（程序构建示例）/ RemoveBuff / 触发模拟（发布事件）/ 修改器查询 |

### 5.2 目标解析（两条独立管道 + 随机目标解析服务）

目标选择不属于触发器（§2.3），分两条管道解析；随机 / 全量选法统一经 `RandomTargetResolver`：

**① 卡牌授予目标（SelfPlayer / OpponentPlayer）——"加给谁"**：`IEffect.Build(selectedIds)` 拿不到卡牌归属，必须走出牌目标解析管道：

```csharp
// CardPlayAssembler.ResolveEffectTargets
if (spec.TargetType == TargetType.SelfPlayer)
    return new[] { card.OwnerPlayerId };
if (spec.TargetType == TargetType.OpponentPlayer)
    return new[] { 1 - card.OwnerPlayerId };
```

载体恒为 playerId：`SelfPlayer` → 己方（卡牌归属玩家），`OpponentPlayer` → 敌方（`1 − owner`，敌方增益代价的消费方）。授予上下文与 buff 定义分离：同一 `BuffDataSo` 资产可由多张卡引用、各自配置不同 TargetSpec（卡 A 授予己方、卡 B 授予敌方），展示元数据（名称/描述/图标）始终来自资产。

**② buff 效果目标——"触发后作用于谁"**：buff 触发时无玩家交互，目标在 Dispatch / OnAdd 内由 `ResolveTargets(effect.TargetSpec, playerId, ownerPlayerId)` 解析（§4.2）。`IEffect.TargetSpec` 字段复用，目标维度在效果侧配置——payload 不按目标维度继承：

| TargetType / SelectionMode | 解析结果 | 用途 |
|---------------------------|---------|------|
| `None` | 空数组 | 抽牌 / 得卡 / 加 buff 等无目标效果 |
| `SelfCarrier` | `[playerId]` | 以自身载体为目标（给自己加盾等） |
| 节点域 / 核心域 / 手牌域 + `Random` | `RandomTargetResolver` 抽取（§③） | 随机目标效果（"回合开始时随机对 1 个节点造成伤害"等） |
| 节点域 / 核心域 / 手牌域 + `All` | `RandomTargetResolver` 全量合法候选 | 全体效果（"给所有 X…"） |
| `Targeted` | 跳过（null → 装配失败） | 队列执行中无玩家交互，不可用 |

**③ RandomTargetResolver（随机/全量目标解析服务）**：目标解析是效果维度的职责，不内嵌在 BuffManager。与出牌随机卡共用同一实现——候选宇宙复用 `TargetResolver`（含 filter 链），抽样走 `RandomManager`（buff 侧用独立通道 `RngSystem.BuffTarget`，与出牌随机流隔离）：

```csharp
// Assets/Scripts/Gameplay/Target/RandomTargetResolver.cs
/// <summary>随机/全量目标解析服务（纯 C# 静态）：候选宇宙（TargetResolver）→ RandomManager 抽样。
/// SelectionMode.Random：合法候选集中无放回抽 TargetCount 个（GetNextInt 单次采样约定）；
/// SelectionMode.All：返回全部合法候选。
/// 候选不足 TargetCount → 返回实际能抽到的数量（调用方按 Skipped / 跳过处理）。</summary>
public static class RandomTargetResolver
{
    public static List<int> Resolve(TargetSpec spec, ITargetSource source, RngSystem channel)
    {
        var valid = TargetResolver.Resolve(source, Array.Empty<int>());
        if (spec.SelectionMode == SelectionMode.All)
            return new List<int>(valid);

        var pool = new List<int>(valid);
        var count = Mathf.Min(spec.TargetCount, pool.Count);
        var result = new List<int>(count);
        for (int i = 0; i < count; i++)
        {
            int index = RandomManager.Instance.GetNextInt(channel, 0, pool.Count);
            result.Add(pool[index]);
            pool.RemoveAt(index);   // 无放回
        }
        return result;
    }
}
```

调用方：BuffManager 以 `new CardTargetSource(ownerPlayerId, effect.TargetSpec, null)` 构造 source（buff 效果无锚点展开，expander 置空）；`CardPlayAssembler` 的随机卡抽取同样经本服务（同一逻辑，RngSystem.CardTarget 通道不变）。反伤类"攻击来源"目标属事件载荷提取，不在本服务域内（§7）。

### 5.3 AddBuffPayload 与 AddBuffAction

```csharp
// Assets/Scripts/Data/Effect/AddBuffPayload.cs
public sealed class AddBuffPayload : EffectPayload
{
    [SerializeField] private BuffDataSo _buff;

    public override IGameAction Build(IReadOnlyList<int> selectedIds)
    {
        if (_buff == null || selectedIds == null || selectedIds.Count == 0) return null;
        // 载体恒为 playerId：SelfPlayer → 己方 / OpponentPlayer → 敌方（§5.2 ①）
        return new AddBuffAction(selectedIds[0], BattleManager.Instance.LocalPlayerId, _buff);
    }
}

// Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/AddBuffAction.cs
public class AddBuffAction : GameAction
{
    private readonly int _playerId;         // 载体（容器键）
    private readonly int _ownerPlayerId;    // 授予方（Build 时解析：出牌上下文 = LocalPlayerId；AI 直调时显式传敌方侧）
    private readonly BuffDataSo _buffData;

    public AddBuffAction(int playerId, int ownerPlayerId, BuffDataSo buffData) { ... }

    public override bool Validate(GameContext ctx)
        => _buffData != null && BattleManager.Instance != null && BattleManager.Instance.BuffManager != null;

    public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
    {
        var runtime = _buffData.CreateRuntime(_playerId, _ownerPlayerId);
        BattleManager.Instance.BuffManager.AddBuff(runtime, BuffScope.Battle);
        return UniTask.FromResult(new GameActionResult(Success, $"Buff[{_buffData.BuffName}] → {_playerId}"));
    }
}
```

- 授予方（owner）在装配时解析而非执行时：卡牌效果 = 出牌上下文 `LocalPlayerId`（MoveCorePayload 先例）；敌方 AI 给自己加 buff 不经 EffectPayload，直接构造 `AddBuffAction(敌方 id, 敌方 id, buff)`。
- "添加 buff 的 buff"自然成立：buff 的 Effects 列表里放 `AddBuffPayload` 即实现（其授予方仍为原 buff 的 `OwnerPlayerId`，经 `ResolveTargets` 的 owner 参数传递）。

---

## 6. MVP 边界与扩展路径

| 方向 | 落地方式 |
|------|---------|
| 数值查询消费方接入（后续工作） | `CostSystem` 等消费方改经 `BuffManager.GetModifiedValue` 查询（当前直读原始字段）；`StatType` 随需求扩展（抽牌数 / 伤害 / HP…） |
| 眩晕等条件判定型状态 | 容器 `HasBuff<T>`：EnemyAI 经敌方容器查询（EnemyController 持有，§3.1），对接 `HpThresholdTrigger.RequiresStunned` 预留字段 |
| 反伤类（受击后反击） | 事件载荷扩展攻击来源字段——事件载荷目标提取不属于随机目标解析域，`RandomTargetResolver` 不覆盖 |
| buff 效果带区域锚点（"随机节点及其相邻"） | `RandomTargetResolver` 扩展：抽样锚点后经注入的 `ITargetExpander` 展开（与 CardPlayAssembler 派生目标同模式） |
| 触发器带区域条件（"在手牌中时"） | 触发器增条件字段（如 `CardZoneCondition`），`Evaluate` 内经 `CardManager` 查区域 |
| 需要"己方"判定的触发器 | `Evaluate` 经 `BattleManager.Instance.BattlefieldModel` 取上下文，或扩展 `Evaluate` 签名携带上下文 |
| 更多载体种类（节点 / 卡牌，需求出现时） | 新增容器实现并注册到 BuffManager（`BuffContainer` 平级扩展或接口化），`_byEvent` 索引与 Dispatch 不变 |
| 按来源 / 资产过滤移除（"移除敌方添加的所有 buff"） | `BuffRuntime` 增运行时来源标记，`ClearScope` 扩展过滤谓词 |
| 触发效果目标 Targeted（交互式） | 队列执行中无玩家交互，MVP 不可用；未来经暂停队列 + 选择会话接入（与出牌目标管道同构） |
| EnemyAI 触发器合并 | 触发器绑定模型对齐后合并为共享基类，消除 CoreDestroyed 类判定逻辑重复 |

---

## 7. 文件清单

| 文件 | 内容 |
|------|------|
| `Assets/Scripts/Data/Buff/BuffPayload.cs` | 数据多态基类（§2.1） |
| `Assets/Scripts/Data/Buff/BuffDataSo.cs` | 资产包装（§2.1） |
| `Assets/Scripts/Data/Buff/TriggerBuffPayload.cs` | 触发型数据 + `BuffTriggerEntry`（§2.2） |
| `Assets/Scripts/Data/Buff/StatBuffPayload.cs` | 被动/属性型数据 + `Modifiers`（§2.2） |
| `Assets/Scripts/Data/Buff/StatModifier.cs` | `StatModifier` + `StatType` / `ModOp`（§2.2） |
| `Assets/Scripts/Data/Buff/BuffResponder.cs` | 触发器基类：EventType + Count/Remaining（§2.3） |
| `Assets/Scripts/Data/Buff/BuffTrigger.cs` | 触发器基类 + `BuffTrigger<TEvent>` 泛型基类 + `TriggerMoment`（§2.3） |
| `Assets/Scripts/Data/Buff/Triggers/CardPlayedTrigger.cs` | 打出卡牌触发器（`BuffTrigger<CardPlayedEvent>`） |
| `Assets/Scripts/Data/Buff/Triggers/PlayerTurnStartedTrigger.cs` | 回合开始触发器（`BuffTrigger<PlayerTurnStartedEvent>`） |
| `Assets/Scripts/Data/Buff/Triggers/PlayerTurnEndedTrigger.cs` | 回合结束触发器（`Every` 参数，`BuffTrigger<PlayerTurnEndedEvent>`） |
| `Assets/Scripts/Data/Buff/Triggers/NodeDestroyedTrigger.cs` | 节点摧毁触发器（`Every` 参数，`BuffTrigger<NodeDestroyedEvent>`） |
| `Assets/Scripts/Data/Buff/Triggers/DrawFailedTrigger.cs` | 抽牌失败触发器（`BuffTrigger<DrawFailedEvent>`） |
| `Assets/Scripts/Data/Buff/Triggers/OnAddTrigger.cs` | 挂载即触发（§2.3） |
| `Assets/Scripts/Gameplay/Battle/Buff/BuffContainer.cs` | 载体容器：自持 buff 列表 + 查询接口（§3.1） |
| `Assets/Scripts/Gameplay/Battle/Buff/BuffRuntime.cs` | 运行时实例 + `BuffScope`（§3.2） |
| `Assets/Scripts/Gameplay/Battle/Buff/BuffManager.cs` | 管理器：容器注册表 + 事件桶 + Dispatch + 数值聚合 + 变更广播；构造持有 `BuffEventRouter`（§3.3/§4） |
| `Assets/Scripts/Gameplay/Battle/Buff/BuffEventRouter.cs` | 中央订阅点：每事件类型一个 EventBinding，转发 Dispatch，Dispose 退订（§4.1） |
| `Assets/Scripts/Gameplay/Target/RandomTargetResolver.cs` | 随机/全量目标解析服务（§5.2 ③） |
| `Assets/Scripts/UI/Buff/BuffMarkerView.cs` | 载体标记视图：订阅 `BuffChangedEvent` 刷新图标/名称/描述（玩家侧 / 敌方侧各一） |
| `Assets/Scripts/Data/Effect/AddBuffPayload.cs` | 添加 buff 效果（§5.3） |
| `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/AddBuffAction.cs` | 添加 buff GA（§5.3） |

---

## 8. 验收标准

- [ ] 载体容器：玩家侧容器（BattleManager 构造并注册）与敌方侧容器（EnemyController 懒构建）均注册到 BuffManager；两侧容器的 `Buffs` 列表与注册表一致
- [ ] 添加 buff：`AddBuffAction` 入队执行 → `BuffRuntime` 进入对应容器，触发器 `Reset` 被调用
- [ ] 未注册载体防御：向未注册 playerId 添加 buff → 警告并丢弃，不崩溃
- [ ] 触发与排序：同事件命中多条 buff → 按 Priority 降序、注册序号升序构建 GA，同一批次内按序执行（日志可见）
- [ ] 次数与移除：触发器 `Count = 1` 的 buff 首次命中后执行效果并被移除；`-1` 永久不减
- [ ] 批量入队：一个事件的反应 = 一个批次，统一 depth，执行中触发的批次 depth + 1
- [ ] 触发先行：打出卡牌触发的 buff 反应先于本卡效果执行（队列日志顺序验证）
- [ ] 生命周期：`ClearScope(Battle)` 后两侧容器 Battle 域 buff 清空、容器与 Run 域 buff 保留（跨战斗成长）；`ClearAll` 全清
- [ ] 数据分离：同一 BuffDataSo 资产添加给两个载体 → 各自独立触发状态（次数互不干扰），修改运行时实例不影响资产
- [ ] 目标解析：`SelfPlayer` 解析出卡牌归属玩家 id、`OpponentPlayer` 解析出 `1 − owner`；buff 效果 `SelfCarrier` 解析出载体 playerId、`None` 为空数组
- [ ] 随机目标：buff 触发效果经 `RandomTargetResolver` 抽取（无放回、`RngSystem.BuffTarget` 计数增长，不影响 `CardTarget` 流）；候选不足返回实际数量；`All` 返回全量合法候选；`Targeted` 跳过
- [ ] 数值修改：`StatModifier(CardCost, Override, 0)` 的 buff 挂载后 `GetModifiedValue` 返回 0；移除（条目耗尽 / 清理）后恢复原值；Add / Multiply 聚合顺序正确
- [ ] 状态查询：容器 `HasBuff<T>` 与 `BuffManager.HasBuff<T>(playerId)` 按载体返回正确结果
- [ ] 变更广播：Add / Remove / ClearScope / ClearAll 后发布 `BuffChangedEvent { PlayerId }`，对应侧标记视图数量与该侧容器一致
- [ ] OnAdd 触发：挂载即构建入队执行一次；无修改器的纯 OnAdd buff 不留注册（容器与事件桶无残留）
- [ ] 纯被动 buff：`StatBuffPayload` 仅 Modifiers 的 buff（无条目）挂载后留存在容器中，查询生效；`ClearScope(Battle)` 按 Scope 清理
- [ ] 寿命型条目：`PlayerTurnEndedTrigger`（Count = 1）+ Effects 留空的 buff 在首个回合结束事件后移除；同一事件既是触发源又是寿命条目时，命中入队先于耗尽移除（回合结束瞬间触发仍有效）
- [ ] 订阅点：`BuffEventRouter` 构造订阅全部可路由事件、`Dispose` 退订；场景卸载重开后无重复订阅（事件触发一次只 Dispatch 一次）
- [ ] 纯 C#：BuffManager / BuffRuntime / BuffContainer / RandomTargetResolver 无 UnityEngine.Object 依赖，BattleManager 持有
- [ ] 无泄漏：战斗结束后 Battle 域 buff 全部移除，容器仅剩 Run 域；场景卸载后容器与事件桶全空
