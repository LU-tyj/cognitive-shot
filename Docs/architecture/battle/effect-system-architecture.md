---
title: 战斗效果执行系统架构（GameAction / ActionQueue）
status: draft
last_updated: 2026-10-27
last_published: null
related:
  - ../turn/turn-system-architecture.md
  - ../card/card-play-action-step-design.md
  - ../card/card-manager-architecture.md
  - ../card/cost-system-architecture.md
  - ../target/target-system-architecture.md
  - ../battlefield/battlefield-architecture.md
  - ../infrastructure/event-bus-system.md
  - ../infrastructure/random-manager-system.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/05-combat-system.md
---

# 战斗效果执行系统架构（GameAction / ActionQueue）

## 2026-10-27 FIFO 反应结算实现

以下现行约定取代下文旧版的前插、按深度下降结算和规划状态：

- 所有普通动作及反应仍在同一个 LinkedList 中。反应占待执行队列前缀，`_reactionTail` 标记最后一个待执行反应；新批次追加在它之后、普通动作之前。`InsertFront` 的旧 API 名保留兼容，语义统一为追加反应。
- A、B 已产生，A 执行时产生 C，执行顺序为 A、B、C，再继续普通动作。不同事件、同事件 Buff 登记、配置效果列表均保持产生顺序；Priority、InstanceId 不参与排序。
- Depth 只用于连锁上限（8），不决定先后或战斗边界。反应前缀结清，或者整个队列排空时检查胜负。Validate 跳过最后一条反应也执行边界检查，避免漏检后继续普通动作。
- `BeginSubmission/EndSubmission` 在最外层一次提交反应与普通动作，嵌套收集保持原子性；Clear 同时清除反应标记与收集列表。
- 核心死亡使用 `CoreDeathPayload → CoreDeathAction`，携带死亡位置快照。随机四邻轰炸在执行时按北、东、南、西检查合法候选，使用 BuffTarget 玩法随机源；无候选不消耗随机数。已经触发的即时动作不依赖来源 Buff 仍存活。
- `GameContext.Buffs` 可注入当前 BuffManager，核心生成后按配置列表挂载绑定 Buff，不创建其他触发管理器。

队列回归检查：`python3 Tests/ActionQueue/run.py`，覆盖跨批 FIFO、A/B/C、嵌套提交、胜负边界、深度上限、清队列重入及无效反应末尾。测试直接链接生产 ActionQueue，只替换引擎/调度边界；Unity 实测结果另见 [本次实施记录](../../plan/2026-10-27-core-buffs-card-data.md)。

## 2026-10-26 实现同步

新增 `BeginSubmission/EndSubmission` 同步收集协议：提交期间 Enqueue 暂存顶层动作，InsertFront/InsertFrontBatch 暂存反应；结束时反应按产生顺序放前，本卡动作顺序放后，统一启动驱动。嵌套收集只在最外层放行；必须在 finally 结束。旧 Pause/Resume 仍只是暂停执行，不能代替提交收集。

DriveQueue 的异常路径清队列，finally 释放 IsRunning/_executing。Clear 即使当前 Cancel 抛异常也在 finally 清待执行、收集列表与暂停标志。队列启动/结束发布 CardPlayStateChangedEvent，让异步动作结束后的手牌高亮能恢复。

提交已变为：支付与区域/来源响应同步完成 → 通知 → 效果装配入队 → 表现动画。动画回调只回收视图；原 PaymentSession.Commit/动画回调提交方案失效。最后一次 Buff 即时效果可以在来源卸载后执行，但迟到 AddModifierAction 必须拒绝失效来源。

当前验证包括跨事件反应保序、异步队列结束通知、失败支付停止及异常门控释放；真实 PlayerLoop/场景退出中的异步取消仍未运行，见 [实施记录](../../plan/2026-10-26-card-modifier-implementation.md)。


**项目：** Cognitive Shot
**状态：** Draft（构思稿，待讨论确认后实施）

---

## 1. 概述

### 1.1 背景与定位

出牌流程以 ActionStep 链收尾于「提交边界」（ApplyPayment → ApplyPlayedCard → ConsumeUsedSources → 事后通知，见 card-play-action-step-design.md）。本文档定义提交之后的**效果执行层**：效果如何被装载、排序、执行与记录。

分工一句话：**ActionStep 等输入，ActionQueue 执行效果。**

GameAction（下称 GA）的定义：**战斗中「有序、可被反应插入、结果需记录」的领域变更单元**——玩家卡牌效果、AI 原子操作、触发式效果三类的统一执行载体。

| 消费者 | 效果 | 入队时机 |
|--------|------|---------|
| 玩家卡牌效果 | 攻击 / 侦察 / 移动核心 / 放置假核心 | 出牌流程提交后（CardPlayer 接入为规划，不在本次范围） |
| AI 原子操作 | 侦察 / 攻击 / 移动（GDD §5.4） | EnemyTurn 按意图组入队（EnemyController → ActionQueue，见 enemy-ai-system-architecture.md） |
| 触发式效果 | 弃牌触发、假核心死亡触发、连锁奖励、加速终结 | 触发系统订阅事件后入队（§5.2） |

**哪些操作不是 GA**（直接调用，保持原子事务）：

| 操作 | 归属 | 理由 |
|------|------|------|
| 回合开始抽牌 + 得子弹 | 直接调用（现状：CardManager 订阅 `TurnPhaseEvent(PlayerTurn)`） | 无反应窗口、无排序竞争 |
| 支付代价（ConsumeCards）、打出（PlayCard 区域流转） | 直接调用（现状：CardPlayer 提交边界） | 事务边界原子性；D35 约定 Commit 之后无取消路径 |
| 支付**引发的**弃牌触发效果 | GA 入队 | 代价支付的副作用，有自己的目标与伤害，需与出牌卡效果排序（§5.4） |

### 1.2 范围

- **本次实施**：GameAction / ActionQueue 重写为异步接口 + 双端队列 + 深度结算，配测试面板独立验证（不接入出牌流程、不涉及卡牌）。
- **规划（本文档定义、本次不实现）**：触发系统与反应链（§5）、新事件契约、主 GA（§3.3）。

### 1.3 设计决策记录

| # | 决策 | 依据 |
|---|------|------|
| 1 | Execute 为异步接口 `UniTask<GameActionResult>`，MVP 具体 GA 全部同步完成 | 接口一次到位：未来敌方回合演出 / 特效等待直接 await，无需改接口 |
| 2 | 单链表，反应 FIFO 前缀，不引入 Priority | 已产生反应先于普通动作；后产生反应不可越过已有反应 |
| 3 | 反应前缀结清或队列清空时检查胜负 | Depth 只限制连锁增长；FIFO 下深度下降不代表反应结清 |
| 4 | 结算只清队列，**不广播胜负**——胜负转移与广播由 TurnFSM 每帧 `Any()` 承担 | 避免与 BM.EndBattle 双重广播；队列不触碰状态机标志 |
| 5 | 弃牌触发效果先于本卡自身效果（触发先行） | 支付 Commit 先于效果入队，FIFO 自然顺序即触发先行；零额外机制 |
| 6 | **GA 永远携带确定目标（原子操作）**；随机目标解析只有两种位置：① 打出时由 CardPlayer 决定；② 主 GA 决定其子 GA 的目标 | 效果执行与目标解析分离：单一效果类、无重复代码；解析职责集中在两处（§2.1） |
| 7 | ActionQueue 纯 C#，BattleManager 持有；胜负判定以委托注入 | 与 TurnManager / EmberManager 先例一致；队列与胜负规则解耦 |
| 8 | Cancel 语义 = 战斗级中止（中断当前异步执行），**非效果回滚** | 效果入队即处于提交边界之后（D35 无取消路径）；回滚需状态快照，MVP 不做 |
| 9 | 反应深度上限（防御假核心互炸无限链，默认 8） | depth 已跟踪，上限守卫零成本；超限拒绝入队 + 警告 |
| 10 | 跨系统反应经 EventBus（事件 → 订阅 → 入队）；GA 内部直调领域模型 | ActionQueue 管顺序，EventBus 管解耦；模型变更驱动 View 沿用现状模式 |

---

## 2. 核心概念

### 2.1 原子 GA 与目标解析的两种方式

**GA 不混入解析与执行**：每个 GA 只执行一种效果、永远携带确定的目标（构造参数）。随机目标的解析只发生在两个位置（决策 #6）：

| 方式 | 解析位置 | 场景 |
|------|---------|------|
| ① 打出时由 CardPlayer 决定 | 出牌流程内（现状 `ResolveRandom` 保留） | 随机目标卡（盲击/探风）：CardPlayer 经 TargetResolver + RandomManager 解析出确定目标 → 入队携带确定目标的原子 GA |
| ② 主 GA 决定其子 GA 的目标 | 队列执行中（主 GA 内部） | 触发式效果的随机（假核心死亡轰炸、加速终结）：主 GA 在执行时解析随机目标，经 `ctx.Queue.InsertFront` 生成携带确定目标的原子子 GA（§3.3） |

同一种效果永远只有一个 GA 类：随机攻击与选定攻击是同一个 `DamageNodeAction`，差异只在目标由谁解析。

### 2.2 GameContext —— 战斗执行环境

```csharp
/// <summary>效果执行的战斗级共享环境（纯数据）。BattleManager 构建，战斗生命周期。
/// Run 级单例（CardManager / RandomManager）沿用现状经 Instance 访问，不重复注入。</summary>
public sealed class GameContext
{
    public BattleFieldModel BattleField;    // 战场领域模型（原子 GA 的唯一写入口）
    public ActionQueue Queue;               // 主 GA 生成子 GA 的入队通道（ActionQueue 构造时注入自身）
}
```

- 与 `ActionContext` **不合并**：ActionContext 是一次出牌流程的输入/事务上下文（链结束即亡），GameContext 是战斗执行环境（随战斗存活）。两者的传递关系是单向的：CardPlayer 读 ActionContext → 解析目标 → 构造 GA（确定目标进构造参数）→ 入队。
- 未来扩展：来源实体（出牌卡/敌方）、当前回合信息。

### 2.3 GameActionResult —— 执行结果

```csharp
public readonly struct GameActionResult
{
    public enum Kind { Success, Skipped, Failed }

    public Kind ResultKind { get; }              // Success / Skipped（无合法目标）/ Failed
    public string Description { get; }           // 日志与回放记录
    public int TargetNodeId { get; }             // 攻击类效果载荷（连锁奖励等消费，§5.1）
    public bool HitCore { get; }
    public bool WasDetected { get; }             // 命中前节点是否 Detected（连锁奖励判定依据，GDD §5.3）
}
```

- 用途：队列日志 / 批界结算记录 / 上层读取。
- 跨系统反应**不依赖** Result 传递——GA 发布 EventBus 事件，触发系统订阅后入队（§5.1）。

---

## 3. 接口与数据结构

### 3.1 IGameAction / GameAction

**命名规范**：具体 GA 类名统一为 `[形容词.]动词+名词+Action` 形式，如 `DamageNodeAction` / `ScanNodeAction` / `MoveCoreAction`。

```csharp
namespace Gameplay.Battle.ActionQueue
{
    public interface IGameAction
    {
        bool Validate(GameContext ctx);                       // 廉价前置校验（目标未摧毁、牌库非空等）
        UniTask<GameActionResult> ExecuteAsync(GameContext ctx);   // 效果执行；MVP 实现全部同步完成
        void Cancel(GameContext ctx);                         // 战斗级中止：中断当前异步执行（MVP 空实现）
    }

    public abstract class GameAction : IGameAction
    {
        public virtual bool Validate(GameContext ctx) => true;
        public abstract UniTask<GameActionResult> ExecuteAsync(GameContext ctx);
        public virtual void Cancel(GameContext ctx) { }
    }
}
```

- `Validate` 失败 → 队列跳过 + 警告，不中断队列（沿用现状语义）。
- `Cancel` 不回滚已执行效果；效果入队后无玩家取消路径（提交边界之后），仅战斗结束 / 异常时由 `ActionQueue.Clear` 调用。

### 3.2 原子 GA 清单

| GA | 效果 | 目标来源 | 状态 |
|----|------|---------|------|
| `DamageNodeAction` | 攻击节点：命中即摧毁（含核心/假核心） | 构造参数——选定目标由 CardPlayer 解析；随机目标（盲击/假核心死亡轰炸）同样以确定目标传入 | 本次重写（原 DamageAction） |
| `ScanNodeAction` | 扫描指定节点，返回核心总数 + 覆盖层 | 构造参数（扫视 = Grid2x2 展开后的 4 节点；探风的随机 2 节点由 CardPlayer 解析） | 本次重写（原 ScanAction） |
| `MoveCoreAction` | 移动核心：from → to | 构造参数（from = 选定核心；烟雾的 to 由 CardPlayer 解析为随机相邻非摧毁节点，`RngSystem.CoreMove`） | 本次重写（原 MoveAction） |
| `DrawCardAction` | 抽 1 张（牌库空 → DrawFailedEvent，加速终结钩子） | 无目标 | 本次重写 |
| `GainCardAction` | 获得指定卡牌模板 × 数量（子弹卡为瞬态模板；GDD §5.3 额外子弹不可再触发连锁，由奖励系统校验） | 无目标 | 本次新增 |
| `PlaceFakeCoreAction` | 放置红色/蓝色假核心（死亡触发由触发系统响应，§5.2） | 构造参数 | 规划 |
| `DestroyNodeAction` | 直接摧毁节点（加速终结用：仅空节点，无命中判定） | 构造参数（加速终结的 N 个空节点由主 GA 解析，§3.3） | 规划 |

- 多目标卡（急袭攻击 2 节点）= 一个 GA 内部遍历目标列表，顺序由列表决定。
- 多效果卡（瞄准 = 探查 + 攻击）= 多个 GA 按效果顺序入队。

### 3.3 主 GA（效果编排 GA）

携带解析职责的 GA：执行时决定其子 GA 的目标，并生成**携带确定目标的原子子 GA**（§2.1 方式②）。自身不直接执行效果。

```csharp
// 形态示例（规划，本次不实现）：触发式效果的主 GA
public abstract class CompositeGameAction : GameAction
{
    public sealed override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
    {
        var subs = ResolveSubActions(ctx);      // 解析随机目标（TargetResolver + RandomManager）
        if (subs == null) return Skipped(...);  // 无合法目标：不生成子 GA
        foreach (var sub in subs)
            ctx.Queue.InsertFront(sub);         // 子 GA 前端插队，depth 由队列装配（§4.2）
        return Success(...);
    }

    protected abstract IReadOnlyList<IGameAction> ResolveSubActions(GameContext ctx);
}
```

| 主 GA（规划） | 解析内容 | 生成的原子子 GA |
|--------------|---------|----------------|
| 假核心死亡触发 | 随机 1 个相邻节点（4 方向十字） | `DamageNodeAction`（确定节点） |
| 照明弹死亡触发 | 相邻节点集（十字，≤4） | `ScanNodeAction`（确定节点集） |
| 弃牌触发（盲击/探风） | 随机 1 / 2 个节点 | `DamageNodeAction` / `ScanNodeAction` |
| 加速终结 | 随机 N 个未被占用的空节点（N = 累计抽牌失败次数，GDD §5.7） | N × `DestroyNodeAction` |

- 主 GA 本身也是队列条目（顶层 depth=0 或作为反应 depth>0），其子 GA 经 `InsertFront` 深度 +1（§4.2）——批界结算（§4.4）在主 GA 及其全部子 GA 完成后触发。
- 主 GA 与原子 GA 的边界：**解析职责只在主 GA / CardPlayer；原子 GA 只做确定目标上的效果执行**。

---

## 4. ActionQueue 执行模型

### 4.1 双端队列与 GAEntry

```csharp
public struct GAEntry
{
    public IGameAction Action;
    public int Depth;        // 0 = 顶层行动；N = 第 N 层反应（谁的子 GA）
}
```

```csharp
public class ActionQueue
{
    public ActionQueue(GameContext context, Func<GameContext, bool> isBattleOver);
    public bool IsRunning { get; }

    public void Enqueue(IGameAction action);       // 尾插（顶层行动，depth = 0）；空闲时启动驱动循环
    public void InsertFront(IGameAction action);   // 头插（反应 / 子 GA，depth = 当前执行 depth + 1）
    public void Pause();                           // 暂停驱动（保留队列）
    public void Resume();
    public void Clear();                           // 战斗级中止：Cancel 当前执行 + 清空队列
}
```

- 纯 C# 类，BattleManager 持有（`ActionQueue` 公开属性已存在，turn-system-architecture.md §1.1）；`isBattleOver` 委托由 BM 注入（内部即 `CountAliveRealCores(0) == 0 || CountAliveRealCores(1) == 0` 逻辑）。构造时向 `context.Queue` 注入自身。
- 唯一允许跨系统直接调用的入口（turn-system-architecture.md §2 规则 4）。
- 原 `Gameplay/GameAction/` 空占位文件删除，队列与 GA 统一在 `Gameplay/Battle/ActionQueue/`。

### 4.2 深度装配

- `Enqueue` → `Depth = 0`（玩家出牌效果、AI 行动循环序列、回合级效果均为顶层）。
- `InsertFront` → `Depth = 当前执行条目 depth + 1`（子 GA / 反应是其触发者的下一层）。队列装配，调用方不传 depth。
- 主 GA 在执行中生成的子 GA 经 `InsertFront` 天然获得「主 GA depth + 1」——主 GA 完成时子 GA 已位于队首，驱动循环立即执行。
- 反应深度上限（决策 #9）：`InsertFront` 时 depth 超上限 → 拒绝入队 + 警告。

### 4.3 驱动循环

```
Enqueue / InsertFront
    └─ 队列空闲 → 启动驱动（UniTask）：
         while (队列非空 && !_paused)
             entry = 弹出队首
             if (!entry.Action.Validate(ctx)) { 警告 + 跳过; continue; }
             await entry.Action.ExecuteAsync(ctx)
             结算点判定（§4.4）
```

- MVP 下所有 GA 同步完成，`await` 立即返回；驱动循环本身为 UniTask（未来演出等待的接入点）。
- `Pause`：驱动循环挂起（保留队列）；`Resume` 继续。

### 4.4 结算点（CheckState）

结算触发条件（用户决议）：**当前条目执行完毕，且（下一条目 depth < 当前条目 depth，或队列清空）**——即一个顶层行动及其全部链式反应（含主 GA 子链）结算完毕后。

结算内容（用户决议）：**胜负判定**——调用注入的 `isBattleOver(ctx)`：

- true → `Clear()`（清空剩余队列，战斗已结束不执行后续效果）；
- false → 继续执行。

胜负**转移与广播不由队列承担**：TurnFSM 的 `Any()` 每帧评估 `IsBattleOver`（现状机制，兜底），经 BattleEnd → `BM.EndBattle()` 广播（决策 #4）。队列结算点是演出节奏上的提前终止点：攻击摧毁最后一个核心后，同队列中的后续行动不再执行。

### 4.5 Clear 与 Cancel 语义

| 场景 | 行为 |
|------|------|
| 结算点判定战斗结束 | `Clear()`：清队列（不广播，胜负由 FSM 转移） |
| 战斗异常中止 / 场景卸载 | `BM` 调 `Clear()`：`Cancel` 当前 GA（中断异步演出）+ 丢弃待执行 |
| 玩家取消 | 不存在——效果入队位于提交边界之后（D35 无取消路径） |

---

## 5. 反应链与 EventBus

### 5.1 分工原则

**ActionQueue 管顺序，EventBus 管解耦。** GA 内部直调领域模型方法（现状模式：BattleFieldModel 自身 C# 事件驱动 View 同步）；跨系统反应走「事件 → 订阅 → 入队」：

```
GA.ExecuteAsync
  ├─ 直调 BattleFieldModel（DestroyNode / MoveCore / AddScanArea…）
  └─ 发布领域事件（EventBus）
         │
         ▼
触发系统（纯 C#，BattleManager 持有）
  └─ 订阅事件 → 构造主 GA / 原子 GA → ActionQueue.InsertFront
```

### 5.2 触发系统模式

与 EmberManager 同模式（纯 C#、BM 持有、战斗生命周期内订阅/退订）：

| 触发系统 | 订阅 | 反应 |
|---------|------|------|
| DiscardTriggerSystem | `CardDiscardedEvent`（已有；仅 Consumed/Overflow） | 弃置卡带弃牌触发效果 → 入队弃牌触发**主 GA**（随机目标由主 GA 解析，§3.3） |
| FakeCoreTriggerSystem | `CoreDestroyedEvent`（规划） | 假核心死亡 → 入队死亡触发**主 GA**（随机相邻节点由主 GA 解析） |
| ChainRewardSystem | `AttackResolvedEvent`（规划） | 命中核心且节点 UnDetected 且非额外子弹 → 入队 `GainCardAction`（子弹模板）（无随机，直接入队） |
| 加速终结 | `DrawFailedEvent`（已有） | 入队加速终结**主 GA**（N 个空节点由主 GA 解析） |

### 5.3 事件契约（规划，本次不实现）

`Utils/EventBus/Events.cs` 新增：

```csharp
public struct AttackResolvedEvent  : IEvent { public int TargetNodeId; public bool HitCore; public bool WasDetected; }
public struct CoreDestroyedEvent   : IEvent { public int NodeId; public int CoreId; public bool IsFakeCore; public int OwnerSide; }
public struct NodeDestroyedEvent   : IEvent { public int NodeId; }
```

- `AttackResolvedEvent` 载荷与 `GameActionResult` 字段同源（GA 发布，非队列代发）。
- ActionQueue 可选广播 `ActionExecutedEvent { IGameAction Action; GameActionResult Result; }` 供日志 / 回放消费（本次不实现）。

### 5.4 弃牌触发的顺序（触发先行）

支付弃牌发生在 `Payment.Commit()`（先于效果入队）→ `ConsumeCards` → `CardDiscardedEvent` → DiscardTriggerSystem 立即入队 → 随后 CardPlayer 才入队本卡效果。FIFO 自然顺序即**弃牌触发效果先于本卡自身效果执行**（决策 #5）。

边缘情况：触发的随机攻击可能摧毁本卡已选中的目标节点 → 本卡对应 GA 的 `Validate` 失败 → 跳过 + 警告（§4.3）。

---

## 6. 文件清单

### 本次实施（测试范围）

| 操作 | 文件 | 内容 |
|------|------|------|
| 重写 | `Assets/Scripts/Gameplay/Battle/ActionQueue/GameAction.cs` | IGameAction 接口 + GameAction 抽象基类（异步，§3.1）；移除现有具体 GA（迁至 Actions/ 并重命名） |
| 重写 | `Assets/Scripts/Gameplay/Battle/ActionQueue/ActionQueue.cs` | 双端队列 + GAEntry depth + 结算点 + Pause/Resume/Clear（§4） |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/GameContext.cs` | 战斗执行环境（§2.2） |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/GameActionResult.cs` | 执行结果（§2.3） |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DamageNodeAction.cs` | 原 DamageAction 重命名，异步化 |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/ScanNodeAction.cs` | 原 ScanAction 重命名，异步化 |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/MoveCoreAction.cs` | 原 MoveAction 重命名，异步化 |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DrawCardAction.cs` | 异步化 |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainCardAction.cs` | 获得指定卡牌模板 × 数量（子弹卡为瞬态模板） |
| 修改 | `Assets/Scripts/Managers/BattleManager.cs` | Awake 构造 ActionQueue 时注入 `GameContext` + `isBattleOver` 委托 |
| 修改 | `Assets/Scripts/Test/BattleFieldTestInitiator.cs` | Action 测试按钮改走新队列 API（顺序 / 插队 / 暂停按钮） |
| 删除 | `Assets/Scripts/Gameplay/GameAction/ActionQueue.cs` | 空占位，与 Battle/ActionQueue 重复 |

无 Editor 接线步骤（纯 C# 类；BattleManager 场景对象已存在）。

### 规划（本文档定义、本次不实现）

`CompositeGameAction` 基类与主 GA（§3.3）；`Actions/` 下 PlaceFakeCoreAction / DestroyNodeAction；触发系统（§5.2）；新事件（§5.3）；RelicManager 反应（InsertFront 已就绪）。

---

## 7. 边界情况

| 场景 | 处理 |
|------|------|
| Validate 失败（目标已摧毁等） | 跳过 + 警告，不中断队列 |
| 队列执行中战斗结束（结算点判定） | `Clear()` 清空剩余队列；胜负转移由 TurnFSM `Any()` 兜底 |
| 解析方（CardPlayer / 主 GA）无合法随机目标 | 不入队 / 不生成子 GA，返回 `Skipped`（主 GA） |
| 反应深度超上限 | 拒绝入队 + 警告（防假核心互炸无限链） |
| 手牌满时连锁奖励得子弹 | GainCardAction 内走 `AddToHand` 溢出路径（现状语义，进弃牌堆计余烬） |
| 结算点判定与 FSM 每帧检查竞争 | 结算点只清队列不广播；FSM 转移是胜负唯一入口（决策 #4） |

---

## 8. 验收标准（本次实施）

- [ ] 队列顺序执行：依次 Enqueue 多个 GA，按 FIFO 顺序完成，日志可见
- [ ] 前端插队：执行中 InsertFront 的 GA 在当前 GA 完成后立即执行，先于队列中其余条目
- [ ] 深度结算：顶层 GA（d0）→ 子 GA（d1）执行完毕后触发一次结算；无子 GA 时队列清空触发结算
- [ ] 结算判定战斗结束 → 队列清空（剩余 GA 不执行）；正常时继续执行
- [ ] Validate 失败 → 跳过 + 警告，后续 GA 继续
- [ ] Pause / Resume：暂停后入队不执行，恢复后按序执行
- [ ] Clear：当前执行中止、待执行清空
- [ ] 异步接口：全部测试 GA 同步完成（无 await 挂起），接口为 UniTask
- [ ] 测试面板按钮走新队列 API（DamageNode / ScanNode / MoveCore / DrawCard / GainCard）
- [ ] 纯 C#：无 UnityEngine.Object 依赖，BattleManager 持有并注入
- [ ] 删除空占位后无编译错误（无引用残留）

---

## 9. 未来扩展

- **卡牌绑定与效果装载**：数据驱动（CardDatabase + Excel 效果描述符）——CardPlayer 接入后由数据装配 GA 列表，不做模板硬编码
- **Power 牌持续效果 / buff 系统**：回合开始效果经 GA 入队；持续效果为 buff 专项，不在本系统范围
- **RelicManager**：反应型遗物经 `InsertFront` 接入（turn-system-architecture.md §8 占位）
- **演出节奏**：GA 内 await 动画 / 延迟，驱动循环无需改动
