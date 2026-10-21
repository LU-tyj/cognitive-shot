---
title: 敌方 AI 系统架构设计
status: implemented
last_updated: 2026-09-27
last_published: null
related:
  - ../turn/turn-system-architecture.md
  - ../battle/effect-system-architecture.md
  - ../battlefield/battlefield-architecture.md
  - ../infrastructure/event-bus-system.md
  - ../infrastructure/random-manager-system.md
  - ../../gdd/systems/05-combat-system.md
  - ../../gdd/systems/03-battlefield-node-system.md
---

# 敌方 AI 系统架构设计（EnemyAI / Intent）

**项目：** Cognitive Shot

## 1. 总体架构

敌方 AI 系统拆分为四个正交模块，职责边界如下：

| 模块 | 回答的问题 | 组成 | 性质 |
|------|-----------|------|------|
| 意图系统 | 敌人每回合干什么**种类**（Scan/Attack/Move 的序列与切换） | `EnemyAIDataSo`（嵌套树配置）+ `EnemyAIRuntime`（运行时游标） | 数据驱动 |
| 目标选择 | 每个意图具体落在**哪些节点** | `IIntentResolver`（Top-K 等算法） | 算法驱动 |
| 概率矩阵 | 哪个节点最可能有玩家核心 | `ProbabilityManager`（贝叶斯信念，只读） | 事件驱动更新 |
| 意图展示 | Intent 图标 + 目标显示 | `EnemyIntentDisplay`（订阅事件） | 纯视图 |

```
BattleManager（门面）
  ├─ ProbabilityManager      （纯 C#，每场战斗重建，只读接口）
  ├─ ActionQueue             （AI 行动经它入队——唯一跨系统执行入口）
  └─ EnemyController         （MonoBehaviour，挂敌人身上）
        └─ EnemyAIRuntime    （纯 C#：游标 / 返回栈 / pending / 装填结果）
              ├─ EnemyAIDataSo      （SO 资产：嵌套树行为配置）
              └─ IIntentResolver    （目标选择算法，读 ProbabilityManager）

EnemyIntentDisplay（MonoBehaviour，挂敌人身上）——只订阅 EnemyIntentShowEvent，不碰 AI 逻辑
```

接线遵循门面事件原则：`BattleManager` 不直接调用 EnemyController 的内部方法，交互经事件广播；AI 行动执行经 `ActionQueue` 入队。

## 2. 数据模型（EnemyAIDataSo 嵌套树）

行为结构采用**嵌套树**序列化——树形结构直接就是序列化结构，零索引、零交叉引用，纯 Inspector 可配置：

```csharp
public class EnemyAIDataSo : ScriptableObject
{
    public IntentChain MainChain;                 // 主循环（嵌套展开）
    public List<TriggerBranch> GlobalBranches;    // 全局响应（任意节点当前都响应，如「HP<150」）
    public int TopKOffset;                        // Top-K 公式偏移：精英/BOSS 为负，难度越高越小
}

[Serializable]
public class IntentChain                          // 一条链 = 多回合序列，链尾自动回链头循环
{
    public string Id;                             // 如「常规循环」「狂暴模式」
    public List<IntentPatternNode> Turns;         // 每元素 = 一回合的意图组
}

[Serializable]
public class IntentPatternNode                    // 一回合
{
    public List<IntentStepEntry> Steps;           // 本回合意图组：同回合同时揭示、按配置顺序结算
    public List<TriggerBranch> Branches;          // 节点级响应（可选，多数敌人留空）
}

[Serializable]
public class IntentStepEntry
{
    [SerializeReference, SubclassSelector] public IIntentStep Step;  // Steps 列表中每条目 = 一次意图执行
}

[Serializable]
public class TriggerBranch
{
    [SerializeReference, SubclassSelector] public TriggerSession Trigger;  // 多态：条件自带参数
    [SerializeReference] public IntentChain Response;  // 嵌套响应链：SR 切断序列化递归环（by-value 嵌套超过 Unity 深度上限 10 会被静默截断）
    public bool IsPermanent;                      // true=永久切换（鹿式换模式） false=执行完回主链
}

// 触发器多态基类（SubclassSelector 选择具体类型）
public abstract class TriggerSession
{
    public abstract void Bind(EnemyAIRuntime runtime, TriggerBranch owner, bool isGlobal);
    public abstract void Unbind();
    public virtual void Validate() { }
}
[Serializable] public class HpThresholdTrigger : TriggerSession { public int HpBelow; public bool RequiresStunned; }
[Serializable] public class CoreDestroyedTrigger : TriggerSession { public int Count; }
[Serializable] public class TurnCountTrigger : TriggerSession { public int Every; }
```

- 触发器通过 `Bind` 订阅事件（全局分支构造时绑定、节点级分支进入该回合节点时绑定），命中后调 `runtime.NotifyTriggerHit(branch, isGlobal)` 记录 pending；`Unbind` 解绑防泄漏。
- `HpThresholdTrigger` 目前为惰性实现（Bind/Unbind 为空）——HP 系统与 `HpChangedEvent` 落地后再订阅。

### 2.1 树语义（三种行为）

1. **顺序边（链内 Turns）**：每回合游标沿 Turns 前进，链尾自动回链头循环——链就是"多回合序列循环"。
2. **临时响应**：`IsPermanent = false` 的响应链 = 响应一次（或多回合）后回到主链被打断处的下一回合。
3. **永久切换**：`IsPermanent = true` 的响应链 = 进入后循环自身不再返回，直到另一个触发器再切走（鹿式「血量<150 后永久换行为」）。

嵌套的取舍：两个循环若共享同一响应子树需各配一份（配置重复换索引安全），MVP 可接受。

### 2.2 触发优先级与 pending

同一玩家回合多个触发器命中时：**全局 > 节点级 > 先触发者优先**；pending 只有一个槽位，已 pending 期间后来的触发忽略。

### 2.3 Inspector 配置与校验

- 意图步骤（`IIntentStep`）与触发器（`TriggerSession`）均走 `SubclassSelector` 下拉多态选择（MackySoft 包，与 `CardDataSo._effects` 同款工具）。
- `OnValidate` 轻量校验：每链 Turns 非空、每回合 Steps 非空、阈值范围、嵌套深度超过 2 层警告、Id 重复提示。
- 树形 GraphView 可视化编辑器为后置优化，MVP 用默认 Inspector + Id 注释。

## 3. 意图与目标选择接口

```csharp
// 意图数据（SO 内嵌，不可变）——意图系统
public interface IIntentStep
{
    IntentType Type { get; }                       // Scan / Damage / Move / Special
    IIntentResolver Resolver { get; }              // null = 无需目标选择（如固定区域侦察）
    IGameAction Build(IReadOnlyList<int> lockedTargets);   // 纯翻译：锁定目标 → GA（不执行）
}

// 目标选择算法（代码）——目标选择系统
public interface IIntentResolver
{
    IReadOnlyList<int> Resolve(ProbabilityMatrix matrix, BattleFieldModel battlefield, int k);
}
```

- **K 由调用方传入**：`EquipIntents` 按 GDD §5.4 公式计算 `k = 剩余核心数 + 2 + TopKOffset` 后传入，Resolver 不自己持有 K。随机数从 `RandomManager` 取（种子 + 计数约定）。
- **多目标（N）**：`DamageStep` / `ScanStep` 的 `TargetCount`（默认 1）配置单次意图锁定的节点数——攻击摧毁 N 个节点、侦察探查 N 个节点，共用同一 `TopKResolver`。候选池取概率最高的 `max(K, N)` 个 + 边界平局扩展，池内不放回抽 N 个互异节点；可用候选不足 N 时打满可用的（揭示只显示实际锁定目标）。N=1 时与单目标 Top-K 行为一致。
- **Resolve 返回空 = 无合法目标**（全被摧毁等）→ 按 Skip 政策放弃该意图。
- `IIntentStep.Build` 对齐 `IEffect.Build` 的形状：目标已确定的纯翻译，执行只经 ActionQueue。
- `IntentType` 供展示层与揭示事件使用；`Special` 为未来扩展（Buff/召唤）。

## 4. 概率矩阵（ProbabilityManager）

```csharp
// 纯 C#，由 BattleManager 持有，InitBattle 时重建（战斗级状态，不做场景单例）
public class ProbabilityManager
{
    public event Action MatrixUpdated;
    public ProbabilityMatrix GetMatrix(int observerPlayerId);   // 观察方视角的信念矩阵（对敌方核心）
}
```

- **只读接口**：不提供写入，不做具体目标选择——只负责"哪个节点最可能有核心"，如何处理交由调用方。
- **事件驱动更新**（内部订阅，全部为双方公开信息）：
  - `BattleFieldModel.ScanAreaAdded` / `ScanAreaCountsChanged`（扫描约束 → 贝叶斯后验；扫描区域初次建立只广播前者，故两者都要订阅）
  - `AttackResolvedEvent` / `NodeDestroyedEvent`（公开命中信息；均由 `BattleFieldModel.DestroyNode` 发布）
  - 不触碰敌方隐藏状态（符合隐藏信息过滤器原则）
- **按观察者分两份矩阵**：玩家对敌矩阵 + 敌人对玩家矩阵。信息规则对称（GDD §5.4 全盲初始 + 自排除推理），玩家侧未来 UI 显示概率时复用同一 Manager。
- 贝叶斯更新算法是 Manager 内部实现细节，接口只定"事件进、矩阵出"。

## 5. 运行时（EnemyAIRuntime）

```csharp
public class EnemyAIRuntime
{
    private IntentChain _currentChain;
    private int _turnIndex;                                      // 当前链内回合下标
    private readonly Stack<(IntentChain chain, int turnIndex)> _returnStack;
    private (TriggerBranch branch, bool isGlobal)? _pending;     // 单槽：全局 > 节点级 > 先触发者优先

    public int EnemyId { get; }                                  // 敌方玩家 ID（观察方视角）
    public IReadOnlyList<EquippedIntent> CurrentIntents { get; } // 展示层只读

    public void GetNextIntent();      // Intent 阶段（同步，无异步成分）
    public UniTask ExecuteIntent();   // EnemyTurn 阶段（异步等待队列排空）
    private void EquipIntents(IntentPatternNode node);           // 装填：K 计算 + 目标选择
    public void NotifyTriggerHit(TriggerBranch branch, bool isGlobal);  // 触发器命中记录 pending
    public void Dispose();            // 解绑全局 + 节点级触发器
}

// 装填结果（运行时可变状态，class）
public class EquippedIntent
{
    public IIntentStep Step;
    public int[] LockedTargets;   // Intent 阶段锁定，EnemyTurn 不再改
    public bool Done;             // 已执行或已放弃（Skip 也算 Done——不卡死）
}
```

### 5.1 GetNextIntent（Intent 阶段）

1. 应用 pending（若有）：`_currentChain = branch.Response`、`_turnIndex = 0`（响应链从头开始）；非永久 → 压入 `(原链, _turnIndex + 1)` 作为返回点（链尾回绕 0）；响应链无效 → 忽略本次触发走正常前进。
2. 否则沿链前进：`_turnIndex++`；链尾时弹栈返回（响应结束）/ 主链回 0（循环）。
3. 逐条 `EquipIntents`：Steps 列表中每条目 = 一次意图执行；单次锁定的节点数由步骤自身配置（`DamageStep` / `ScanStep` 的 `TargetCount`）。`Resolver == null` 则无需目标选择，否则计算 K 并调 `Resolve` 锁定目标，空结果 = 放弃该意图（Skip 政策）。
4. 发布 `EnemyIntentShowEvent`（类型 + 锁定目标）。

### 5.2 ExecuteIntent（EnemyTurn 阶段）

1. 组内按配置顺序 `Build(lockedTargets)` 产 GA，全部入队 `ActionQueue`（FIFO 保序）。入队循环不含 await，事件处理器同步完成入队——BattleManager 广播阶段事件后以 `ActionQueue.IsRunning` 等待即可等价等待敌方行动序列完成。
2. `await UniTask.WaitWhile(() => ActionQueue.IsRunning)` 等待排空——无需给 ActionQueue 加事件；战斗中途结束队列自清，等待自然解除。
3. Skip 政策：`Build` 返回 null（无法构建）→ 放弃 + Done 置位；GA 入队后被队列跳过（Validate 失败，如目标已被玩家摧毁）同样视为放弃，行为链不卡死。

### 5.3 诚实原则的两个推论

- **pending 延迟应用**：意图在玩家回合前已揭示；玩家回合内触发的事件（打掉 AI 血量跨阈值）若立即切模式，已揭示的意图就成了谎言。触发只记录 pending，下一次 GetNextIntent 才应用。
- **同回合「同时」组的全部目标在 GetNextIntent 装填时刻锁定**：本回合侦察的结果只影响下一回合的揭示；若要让"扫了立刻打"成立，必须牺牲精确节点揭示（设计取舍，保持现状）。

## 6. 事件与展示

```csharp
public struct EnemyIntentShowEvent : IEvent
{
    public int EnemyId;
    public IntentDisplayData[] Intents;   // { IntentType Type; int[] NodeIds; }
}
```

- `EnemyIntentDisplay` 订阅 `EnemyIntentShowEvent` → 渲染意图文本（Type + 目标节点），持续展示至下一回合揭示自然替换，战斗结束收起。
- 揭示时对目标节点短暂着色（`BattleFieldView.SetIntentTint`，`_showDuration` 秒后自动消失）；鼠标悬浮在显示组件上时重新着色，离开后消失。着色是 NodeView 基色通道，优先级见 battlefield 架构 §6.6（让位于目标选择会话交互态，高于 Focused 等瞬态预览）。
- BattleField 上的 Node 选中效果：未来新订阅者订阅同一事件即可，事件已带 NodeIds，接口无需变更。

## 7. 与既有系统集成

### 7.1 TurnFSM 接入点

| 接入点 | 行为 |
|--------|------|
| `IntentState` → `BM.RevealEnemyIntent()` | 广播 `EnemyIntentPhaseEvent` → `EnemyController` 调 `GetNextIntent()` 揭示并锁定本回合意图 |
| `EnemyTurnState` → `BM.ExecuteEnemyTurn(ct)` | 广播 `EnemyTurnPhaseEvent` → `EnemyController` 同步完成 GA 入队；随后 `await` 队列排空即过渡 |

### 7.2 ActionQueue 复用

- `ScanNodeAction`（扫描节点集 + 叠层）：AI 侦察直接复用，双边透明（GDD §5.4）。
- `DamageNodeAction`（逐节点摧毁）：AI 攻击直接复用。命中事件（`AttackResolvedEvent`/`NodeDestroyedEvent`）由它调用的 `BattleFieldModel.DestroyNode` 发布——GA 自身不发布事件。
- `MoveCoreAction`：构造参数 `ownerPlayerId`，AI 移动己方核心时传入敌方 id。

### 7.3 事件补充（Events.cs）

- 已有：`EnemyIntentShowEvent`（揭示展示）、`EnemyIntentPhaseEvent`（意图阶段）、`EnemyTurnPhaseEvent`（行动阶段）。
- 待对应系统落地后补充：`HpChangedEvent`（HP 系统）、`StunnedEvent`（Buff 系统）——届时扩 `TriggerSession` 子类即可，机制不变。

## 8. MVP 边界

- 触发器先只映射已有事件（`AttackResolvedEvent`、`EnemyTurnPhaseEvent`）；HP/Stun 事件不存在，`HpThresholdTrigger` 为惰性实现，等对应系统落地再订阅。
- 触发器列表留空的敌人 = 纯固定循环，机制不受影响。
- 每关 1 个敌人、3 个核心（GDD §5.4），不支持多敌人同时在场。
- 移动类 Resolver（威胁回避等）MVP 敌人若不使用可暂不实现（`MoveCoreAction` 的 ownerId 改造已完成，随时可用）。
- 树形 GraphView 编辑器、BattleField Intent 视觉、Buff/打断系统均为后续项。
