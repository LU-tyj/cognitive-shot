---
title: 卡牌效果装载架构（CardEffectEntry / EffectPayload → GA 装配）
status: draft
last_updated: 2026-09-12
last_published: null
related:
  - effect-system-architecture.md
  - ../card/card-play-action-step-design.md
  - ../card/card-manager-architecture.md
  - ../card/cost-system-architecture.md
  - ../target/target-system-architecture.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/05-combat-system.md
---

# 卡牌效果装载架构（数据描述符 → GA 装配）

**项目：** Cognitive Shot
**状态：** Draft（构思稿，待讨论确认后实施）

---

## 1. 概述

### 1.1 定位与边界

出牌流程在提交边界（`Payment.Commit → PlayCard`）之后进入**效果装载层**：把 `CardDataSo` 上的效果描述符装配为 GA，入队 `ActionQueue`。

分工一句话：**ActionStep 等输入，效果装载层装弹，ActionQueue 执行效果。**

```
CardDataSo（卡牌模板）
  └─ 效果描述符（CardEffectEntry 列表，MVP 单条目）
        ├─ EffectPayload 资产      —— 效果类型判别 + 效果参数（含节点足迹形状）
        └─ TargetSpec              —— 每效果目标规格：域 / 选法 / 次数 / 约束

出牌流程（CardPlayer，提交边界之后）
  1. 解析目标：选定卡读 StepResults；随机卡经 TargetResolver + RandomManager
  2. payload.Build(目标节点集) → IGameAction（构造参数 = 确定目标 + payload 参数）
  3. BattleManager.Instance.ActionQueue.Enqueue(ga)
```

装配层是**无状态的一步转换**：不设运行时管理器，不持有队列或会话状态。执行期的一切（顺序、插队、暂停、结算）归 ActionQueue；装配期的一切（目标解析、随机抽取）由 CardPlayer 与 payload.Build 承担。

---

## 2. 数据描述符

### 2.1 CardEffectEntry

```csharp
// Assets/Scripts/Data/Card/CardEffectEntry.cs
[Serializable]
public class CardEffectEntry
{
    [SerializeField] private EffectPayloadSo _payload;
    [SerializeField] private TargetSpec _targetSpec;  // 必填；TargetType.None = 无目标效果

    public EffectPayloadSo Payload => _payload;
    public TargetSpec TargetSpec => _targetSpec;
}
```

- MVP 约定：一张卡一个 entry；多条目为多效果卡预留（§7）。
- 目标规格**唯一存在于 entry**——卡级不设目标字段。卡 = 效果列表，效果 = 负载 + 目标规格；卡级字段会把首个效果的目标规格复制到卡上，形成恒同值的双份数据。

### 2.2 TargetSpec

```csharp
// Assets/Scripts/Data/Card/CardEffectEntry.cs
[Serializable]
public class TargetSpec
{
    [SerializeField] private TargetType _targetType;        // None = 无目标效果
    [SerializeField] private SelectionMode _selectionMode;
    [SerializeField] private int _targetCount;
    [SerializeReference] private List<ITargetFilter> _filters;

    public TargetType TargetType => _targetType;
    public SelectionMode SelectionMode => _selectionMode;
    public int TargetCount => _targetCount;
    public IReadOnlyList<ITargetFilter> Filters => _filters;
}
```

- TargetSpec 只承载**选择会话消费的字段**：域（TargetType）、选法（SelectionMode）、次数（TargetCount）、约束（Filters）。
- **不含形状**：足迹是效果参数（负载字段，§2.3），选择会话经注入的 `ITargetExpander` 消费（§4.2）。会话核心不感知几何。
- Filters 为合法性约束（`[SerializeReference]` 序列化具体类，与 `CostFilter` 同模式）；MVP 可为空——现有合法性已内置于 TargetResolver 的域枚举（如 AnyNode 排除已摧毁节点）。
- 计数归属：选择计数（点几个 / 随机抽几个目标）在 TargetCount——选择会话靠它判断完成（`RequiredCount`）；效果量（抽几张牌 / 得几张卡）在负载字段（§2.3）。两者不同源，不合并。

### 2.3 EffectPayload 层级

```csharp
// Assets/Scripts/Data/Effect/EffectPayloadSo.cs
public abstract class EffectPayloadSo : ScriptableObject
{
    /// <summary>装配期构建 GA——纯翻译函数，零环境依赖。selectedIds 为解析层产出的
    /// 确定实体 ID（可为空：无目标效果），域无关（节点 ID / 卡牌 ID），由负载按自身
    /// 效果类型解释，顺序按 entry 目标组件契约。一切游戏状态解析（选定/随机/派生）
    /// 归解析层（CardPlayer + 目标系统）；产出 GA 时全部目标已确定。</summary>
    public abstract IGameAction Build(IReadOnlyList<int> selectedIds);
}

// Assets/Scripts/Data/Effect/NodeAreaPayload.cs
/// <summary>节点域负载共享基类：锚点形状是节点域效果的公共参数。</summary>
public abstract class NodeAreaPayload : EffectPayloadSo
{
    [SerializeField] private AreaShape _areaShape;  // None = 不展开
    public AreaShape AreaShape => _areaShape;
}
```

负载是效果的**定义资产**：类型即判别符，字段即参数。新 GA 的接入点 = 新增一个负载类（与 GA 类一一对应，唯一同步点）。效果量字段各负载独立声明；节点域共享的锚点形状经 `NodeAreaPayload` 基类承载——语义 IS-A 用继承，不因资产数量合并字段。

| 负载 | 字段 | Build 产物 | 状态 |
|------|------|-----------|------|
| `DamagePayload` | — | `DamageNodeAction(int[] nodeIds)` | 实施 |
| `ScanPayload` | `OverlayType _overlayType`（继承 NodeAreaPayload） | `ScanNodeAction(int[] nodeIds, overlayType)` | 实施 |
| `MoveCorePayload` | 继承 NodeAreaPayload（`_areaShape = Cross` 表达目的地派生） | `MoveCoreAction(from, to)`——[from, to] 由解析层按 entry 目标组件产出（选定 SelfCore + 随机相邻派生） | 实施 |
| `DrawCardPayload` | `int _count` | `DrawCardAction(count)` | 实施 |
| `GainCardPayload` | `CardDataSo _template; int _count` | `GainCardAction(template, count)` | 实施 |
| `PlaceFakeCorePayload` | `FakeCoreKind _kind` | `PlaceFakeCoreAction(kind, nodeId)`（GA 类本身规划中） | 规划 |

命名空间 `Data.Effect`，目录 `Assets/Scripts/Data/Effect/`。

### 2.4 CardDataSo 字段

| 字段 | 类型 | 说明 |
|------|------|------|
| `_effects` | `List<CardEffectEntry>` | 效果描述符列表（MVP 单条目；空列表 = 打出无效果入队，旧资产不报错） |
| `_isTransient` | `bool` | 瞬态标记：`CreateCard` 时自动登记 `_transientCardIds` |

目标信息不属 CardDataSo：`_targetType / _selectionMode / _targetCount` 由 entry 的 TargetSpec 承载（§2.1/§2.2）。CardModel 的目标属性（`TargetType / SelectionMode / TargetCount / RequiresTarget`）同步移除，消费方改读 entry。

---

## 3. GA 调整

### 3.1 DamageNodeAction → int[]

```csharp
public class DamageNodeAction : GameAction
{
    private readonly int[] _nodeIds;

    public DamageNodeAction(int[] nodeIds) { _nodeIds = nodeIds; }

    // Validate：全部节点存在且未摧毁（与 ScanNodeAction 一致，全有或全无）
    // Execute：按数组顺序逐节点摧毁；result 聚合：
    //   TargetNodeId = 首个命中核心的节点（无则 -1）
    //   HitCore      = 任一节点命中核心
    //   WasDetected  = 任一目标摧毁前为 Detected
    //   逐节点命中信息发布 AttackResolvedEvent（连锁奖励消费，effect-system §5.3）
}
```

- 单节点用法不变（长度 1 的数组）；主 GA（假核心死亡轰炸）与多目标卡共用同一类。
- GA 只收确定节点集：几何展开发生在选择/解析阶段（expander 与派生，§4.2），不进 GA。

### 3.2 GainCardAction

```csharp
public class GainCardAction : GameAction
{
    private readonly CardDataSo _template;
    private readonly int _count;

    public GainCardAction(CardDataSo template, int count = 1) { ... }

    // Validate：template 非空
    // Execute：CardManager.Instance.GainCard(template, count)
}
```

- `CardManager` 新增 `GainCard(CardDataSo template, int count)`；`GainBullet()` 内部复用 `GainCard(_config.BulletCard, 1)`（回合开始得子弹入口）。
- 模板引用方式：GA 直接持 `CardDataSo` 引用——与 `CardManagerConfig.CardCountEntry` 的项目惯例一致，免模板目录；CardDatabase 落地后换 string ID + 目录查询。`CardDataSo` 是持久数据资产而非场景对象，GA 无场景对象依赖的约定不受影响。
- 与 `DrawCardAction` **不合并**：抽牌走牌库、触发 `DrawFailedEvent`（加速终结钩子），语义不同。

### 3.3 MoveCoreAction

```csharp
public class MoveCoreAction : GameAction
{
    private readonly int _fromNodeId;
    private readonly int _toNodeId;

    public MoveCoreAction(int fromNodeId, int toNodeId) { ... }

    // Validate：from/to 存在且未摧毁，from 节点持有己方核心
    // Execute：按 LocalPlayerId 在 from 节点取己方核心 → MoveCore(from, to, core)
}
```

- 构造参数只收 from/to；执行期经 `BattleManager.Instance.LocalPlayerId` 在 from 节点取己方核心。
- 移动核心恒为「移动己方核心」：敌方核心位置不可见、不可选（`TargetType.SelfCore` 唯一语义），不存在按 owner 区分核心的场景。
- 同节点堆多个己方核心、需精确指定的场景，由目标系统产出 CoreId（核心级选择），构造参数再扩展。

### 3.4 DrawCardAction → count

```csharp
public class DrawCardAction : GameAction
{
    private readonly int _count;

    public DrawCardAction(int count = 1) { ... }

    // Validate：CardManager 存在且牌库非空
    // Execute：逐张抽取；中途牌库耗尽则停止并返回 Skipped
    //          （DrawFailedEvent 由 CardManager 发布，加速终结钩子沿用）
}
```

- 单抽卡（MVP）count = 1，与现状行为一致；多抽卡直接填负载参数。

---

## 4. 装配流程（CardPlayer）

### 4.1 位置与顺序

提交边界之后：`Payment.Commit → PlayCard（区域流转）→ 装配入队`。装配不改变支付与区域流转的原子性（效果系统 §1.1：支付与打出仍是直接调用，不是 GA）。

### 4.2 装配逻辑

```csharp
// CardPlayer 步骤链构建（MVP 单 entry）：目标规格与展开器在此组装
var spec = entry.TargetSpec;
ITargetExpander expander = entry.Payload is NodeAreaPayload area
    ? new AreaExpander(area.AreaShape)
    : null;
steps.Add(new SelectTargetStep(
    new CardTargetSource(card.OwnerPlayerId, spec, expander), arrowOrigin, hasCost));

// CardPlayer 提交边界后追加
private void BuildAndEnqueueEffects(CardModel card, ActionContext ctx)
{
    foreach (var entry in card.Data.Effects)          // MVP 单条目
    {
        var ids = ResolveEffectTargets(card, entry, ctx);
        IGameAction ga = entry.Payload.Build(ids);
        BattleManager.Instance.ActionQueue.Enqueue(ga);
    }
}

private IReadOnlyList<int> ResolveEffectTargets(CardModel card, CardEffectEntry entry, ActionContext ctx)
{
    // 目标规格：entry.TargetSpec
    // 选定卡：取对应步骤的 StepResults[0]（点击时经注入的 expander 展开成组）
    // 随机卡（不经步骤链）：TargetResolver.Resolve 合法集 → RandomManager（RngSystem.CardTarget）
    //                        抽 TargetCount 个不重复 → 返回
    // 派生目标（烟雾的随机相邻）：payload.AreaShape（Cross）锚定已选目标经 BoardGeometry 展开
    //                        + 非摧毁过滤 + RandomManager 抽 1，按 entry 目标组件顺序平铺进 ids
    // 无目标卡（TargetType.None）：返回空
}
```

- 队列访问经 `BattleManager.Instance.ActionQueue`（SceneSingleton 门面，测试面板同款路径）。
- 随机卡现状 `ResolveRandom`（固定抽 1 个）泛化为按 `TargetCount` 抽取，两路径（选定/随机）统一收敛到 `CommitPlay` 后的装配点。
- **展开器契约**：`ITargetExpander` 为纯函数（`IReadOnlyList<int> Expand(int anchorId)`），由 CardPlayer 从负载形状构造（`AreaExpander` → `BoardGeometry.GetArea`）；`TargetSelector` 点击时调用并校验输出 ⊆ ValidIds，任一输出不合法即按无效点击处理。数据仍是数据（形状为可序列化枚举），扩展器只是它的运行时适配。

### 4.3 与触发系统的衔接（规划）

弃牌触发等触发式效果在未来复用装配层：触发系统（订阅 EventBus）拿到卡牌数据后执行同样的「解析 → Build」，经 `InsertFront` 入队（反应深度沿用）。装配层不感知触发来源——它只做「描述符 + 目标 → GA」。

---

## 5. 与既有系统的关系

| 系统 | 关系 |
|------|------|
| ActionQueue | 装配层是入队方；`Enqueue`（尾插，depth 0）。装配层不触碰 Pause/Resume/Clear |
| TargetResolver / TargetSelector | 目标解析与选择沿用；`ITargetSource` 不再持有形状字段，展开行为经注入的 `ITargetExpander` 提供（会话点击时调用并校验输出 ⊆ ValidIds）；entry TargetSpec 驱动 `CardTargetSource` 构造；Filters 槽走既有过滤器链 |
| CardManager | 新增 `GainCard` API；`IsTransient` 标记下沉到数据；区域流转、余烬、事件契约不变 |
| EventBus | 装配层不发布事件；GA 执行期事件流沿用 effect-system §5 |
| CostSystem | 无交互——装配位于支付提交之后 |

---

## 6. 文件清单

| 操作 | 文件 | 内容 |
|------|------|------|
| 新增 | `Assets/Scripts/Data/Effect/EffectPayloadSo.cs` | 抽象负载基类（§2.3） |
| 新增 | `Assets/Scripts/Data/Effect/NodeAreaPayload.cs` | 节点域负载共享基类（`_areaShape`） |
| 新增 | `Assets/Scripts/Data/Effect/DamagePayload.cs` | 无字段负载 → `DamageNodeAction` |
| 新增 | `Assets/Scripts/Data/Effect/ScanPayload.cs` | `OverlayType`（继承 NodeAreaPayload）→ `ScanNodeAction` |
| 新增 | `Assets/Scripts/Data/Effect/MoveCorePayload.cs` | 继承 NodeAreaPayload（Cross 目的地派生）→ `MoveCoreAction` |
| 新增 | `Assets/Scripts/Data/Effect/DrawCardPayload.cs` | `_count` → `DrawCardAction(count)` |
| 新增 | `Assets/Scripts/Data/Effect/GainCardPayload.cs` | 模板 + 数量 → `GainCardAction` |
| 新增 | `Assets/Scripts/Data/Card/CardEffectEntry.cs` | `CardEffectEntry` + `TargetSpec`（§2.1/§2.2） |
| 修改 | `Assets/Scripts/Data/Card/CardDataSo.cs` | 加 `_effects` / `_isTransient`；移除 `_targetType / _selectionMode / _targetCount`（§2.4） |
| 修改 | `Assets/Scripts/Gameplay/Card/CardModel.cs` | 移除目标属性（TargetType/SelectionMode/TargetCount/RequiresTarget），消费方改读 entry |
| 新增 | `Assets/Scripts/Gameplay/Target/ITargetExpander.cs` | 锚点扩展接口（§4.2） |
| 新增 | `Assets/Scripts/Gameplay/Target/AreaExpander.cs` | `AreaShape → BoardGeometry.GetArea` 的扩展器实现 |
| 修改 | `Assets/Scripts/Gameplay/Target/ITargetSource.cs` | `AreaShape` 字段 → `ITargetExpander Expander`（可空 = 不展开） |
| 修改 | `Assets/Scripts/Gameplay/Target/TargetResolver.cs` | 移除 `ExpandSelection`（展开经注入扩展器） |
| 修改 | `Assets/Scripts/Gameplay/Target/TargetSelector.cs` | 点击调用注入 expander + 输出 ⊆ ValidIds 校验 |
| 修改 | `Assets/Scripts/Gameplay/Card/Runtime/CardTargetSource.cs` | 构造改 `(sourcePlayerId, TargetSpec, ITargetExpander)` |
| 修改 | `Assets/Scripts/Gameplay/Card/ActionSteps/SelectCostStep.cs` | 代价 source 的 `Expander` 置空 |
| 修改 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DamageNodeAction.cs` | 单节点 → `int[]` + 聚合 result（§3.1） |
| 新增 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainCardAction.cs` | 模板 + 数量（§3.2） |
| 删除 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainBulletAction.cs` | 职责由 GainCardAction 承担 |
| 修改 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/MoveCoreAction.cs` | 构造 `(from, to)`，执行期按 LocalPlayerId 取己方核心（§3.3） |
| 修改 | `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DrawCardAction.cs` | 构造参数 `(int count)`（§3.4） |
| 修改 | `Assets/Scripts/Managers/CardManager.cs` | `GainCard` 新 API；`CreateCard` 按 `IsTransient` 登记；`GainBullet` 内部复用 `GainCard` |
| 修改 | `Assets/Scripts/Gameplay/Card/Runtime/CardPlayer.cs` | 步骤链与装配由 entry 驱动（§4）；`ResolveRandom` 泛化为 `TargetCount` 抽取 |
| 修改 | `Assets/Scripts/Test/BattleFieldTestInitiator.cs` | MoveCore 测试按钮适配新构造参数 `(from, to)` |
| 修改 | `Docs/architecture/target/target-system-architecture.md` | ITargetSource 契约同步（`AreaShape` 字段 → 注入的 `ITargetExpander`） |

Editor 接线步骤：

1. 为每个有效果的卡牌资产创建对应负载资产（CreateAssetMenu，如 `Data/Effect/ScanPayload`），填参数（扫视填 `OverlayType` 与 `AreaShape = Grid2x2`；烟雾填 `AreaShape = Cross`；子弹相关卡填模板与数量；抽牌卡填数量）；
2. 卡牌资产上 `Effects` 列表挂入负载资产（MVP 一条）并填写 entry 的 `TargetSpec`（域/选法/次数/约束；无目标效果填 `TargetType.None`）；
3. 卡级目标字段（TargetType/SelectionMode/TargetCount）的数据迁入 entry 的 TargetSpec（字段移除前完成，避免资产数据丢失）；
4. `Bullet.asset` 勾选 `IsTransient`。

---

## 7. 扩展路径

| 方向 | 落地方式 |
|------|---------|
| 多效果卡（瞄准 = 探查 + 攻击） | `_effects` 多条目 + 每 entry 独立 `TargetSpec`；步骤链按 entry 生成（MVP 单条目已按此驱动），`StepResults[i]` 对应 `entry[i]` |
| 范围攻击卡 | `DamagePayload` 挂 `NodeAreaPayload` 基类（`_areaShape`），选择会话经扩展器自动展开成组 |
| 触发条件（弃牌触发 / 假核心死亡触发） | `CardDataSo` 增 `CardTriggerEntry { EventType, effects }`；触发系统订阅事件后复用装配层（解析 + Build）经 `InsertFront` 入队（§4.3）。零代价弃牌触发必须随机目标（GDD §4.6 约束）由数据配置保证 |
| StatModifier / Power 持续效果 | 新增 `StatModifierPayload` 类接入同一 entry 结构；buff 为独立系统（effect-system §9 结论不变） |
| 数值调优（连锁奖励子弹数等，GDD §5.3） | 负载字段即调优点——改资产，不改代码 |
| CardDatabase（模板目录 + 权重随机） | 落地后 `GainCardPayload` 模板引用换 string ID + 目录查询，`GainCardAction` 构造签名同步 |

---

## 8. 验收标准

- [ ] 盲击：随机 1 节点 → `DamageNodeAction`（单节点数组）入队执行，摧毁节点，队列日志可见
- [ ] 扫视：选定锚点（点击经 AreaExpander 展开 Grid2x2）→ `ScanNodeAction`（4 节点）→ 叠层 + 核心总数
- [ ] 急袭：多选 2 节点 → 单个 `DamageNodeAction`（长度 2）队列条目，逐个摧毁
- [ ] 烟雾：选定己方核心 → `MoveCoreAction`（to 由 payload 的 Cross 派生：BoardGeometry + 非摧毁过滤 + 随机）
- [ ] 子弹：`GainCardAction(Bullet 模板)` → 手牌 +1，瞬态标记由 `IsTransient` 数据驱动
- [ ] `Validate` 失败路径：目标已摧毁 → 跳过 + 警告，后续 GA 继续（多节点卡全有或全无）
- [ ] `Effects` 为空的旧资产打出无效果入队，不报错
- [ ] 弃牌触发先行：支付弃牌触发的效果先于本卡效果执行（FIFO 自然顺序；依赖触发系统落地，属扩展路径 §7）
