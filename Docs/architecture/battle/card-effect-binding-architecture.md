---
title: 卡牌效果装载架构（IEffect / EffectPayload → GA 装配）
status: implemented
last_updated: 2026-09-16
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

# 卡牌效果装载架构（效果实例 → GA 装配）

**项目：** Cognitive Shot
**状态：** 已落地

---

## 1. 概述

### 1.1 定位与边界

出牌流程在提交边界（`Payment.Commit → PlayCard`）之后进入**效果装载层**：把卡牌上的效果实例装配为 GA，入队 `ActionQueue`。

分工一句话：**ActionStep 等输入，效果装载层装弹，ActionQueue 执行效果。**

```
CardDataSo（卡牌模板）
  └─ 效果列表（IEffect 实例，[SerializeReference, SubclassSelector] 内嵌于资产）
        ├─ 效果参数        —— 类型即判别符，字段即参数（含节点足迹形状）
        └─ TargetSpec      —— 每效果目标规格：域 / 选法 / 次数 / 约束

CardModel（运行时卡牌实例）
  └─ Effects —— 构造时经 IEffect.Clone 派生的逐卡副本（资产保持只读）

出牌流程（CardPlayer 编排 + CardPlayAssembler 装配，提交边界之后）
  1. 解析目标：选定卡读 StepResults；随机卡经 TargetResolver + RandomManager
  2. effect.Build(目标节点集) → IGameAction（构造参数 = 确定目标 + 效果参数）
  3. BattleManager.Instance.ActionQueue.Enqueue(ga)（入队由 CardPlayer 执行）
```

装配层是**无状态的一步转换**（`CardPlayAssembler`，纯 C#，产出 GA 列表、不入队）：不设运行时管理器，不持有队列或会话状态。执行期的一切（顺序、插队、暂停、结算）归 ActionQueue；装配期的一切（目标解析、随机抽取）由 CardPlayAssembler 与 effect.Build 承担；入队由编排方 CardPlayer 执行。

---

## 2. 数据模型

### 2.1 IEffect 与 EffectPayload

```csharp
// Assets/Scripts/Data/Effect/IEffect.cs
public interface IEffect
{
    TargetSpec TargetSpec { get; }
    IGameAction Build(IReadOnlyList<int> selectedIds);   // 目标已确定的纯翻译；无法构建返回 null
    IEffect Clone();                                     // 运行时深拷贝：资产引用共享，可变参数逐实例复制
}

// Assets/Scripts/Data/Effect/EffectPayload.cs
[Serializable]
public abstract class EffectPayload : IEffect
{
    [SerializeField] private TargetSpec _targetSpec = new();
    public TargetSpec TargetSpec => _targetSpec;

    public abstract IGameAction Build(IReadOnlyList<int> selectedIds);
    public virtual IEffect Clone() { ... }               // MemberwiseClone + TargetSpec 深拷贝（§2.5）
    protected static int[] ToArray(IReadOnlyList<int> ids) { ... }
}
```

- 效果是**内嵌于卡牌资产的数据实例**：类型即判别符，字段即参数。一个效果类对应一个 GA 类（唯一同步点），效果量字段各效果类独立声明。
- Inspector 经 SubclassSelector 插件（`com.mackysoft.serializereference-extensions`）下拉选择类型；`[AddTypeMenu("Data/Effect/…")]` 定制菜单路径。
- MVP 约定：一张卡一个效果实例；多实例为多效果卡预留（§7）。步骤链当前按单效果构建。
- 目标规格**唯一存在于效果实例**——卡级不设目标字段。卡 = 效果列表，效果 = 参数 + 目标规格。

### 2.2 TargetSpec

```csharp
// Assets/Scripts/Data/Card/TargetSpec.cs
[Serializable]
public class TargetSpec
{
    [SerializeField] private TargetType _targetType;        // None = 无目标效果
    [SerializeField] private SelectionMode _selectionMode;
    [SerializeField] private int _targetCount;
    [SerializeReference, SubclassSelector] private List<ITargetFilter> _filters;

    public TargetType TargetType => _targetType;
    public SelectionMode SelectionMode => _selectionMode;
    public int TargetCount => _targetCount;
    public IReadOnlyList<ITargetFilter> Filters => _filters;
}
```

- TargetSpec 只承载**选择会话消费的字段**：域（TargetType）、选法（SelectionMode）、次数（TargetCount）、约束（Filters）。
- **不含形状**：足迹是效果参数（效果类字段，§2.3），选择会话经注入的 `ITargetExpander` 消费（§4.2）。会话核心不感知几何。
- Filters 为合法性约束（`[SerializeReference, SubclassSelector]`，与 `CostFilter` 同模式）；当前无 filter 实现类，槽位留空——现有合法性已内置于 TargetResolver 的域枚举（如 AnyNode 排除已摧毁节点）。SubclassSelector 插件提供 Inspector 类型下拉，无自定义 PropertyDrawer 需要。
- 计数归属：选择计数（点几个 / 随机抽几个目标）在 TargetCount——选择会话靠它判断完成（`RequiredCount`）；效果量（抽几张牌 / 得几张卡）在效果类字段（§2.3）。两者不同源，不合并。
- 深拷贝为逐字段复制 + 每个 filter 的 Clone（§2.5）。

### 2.3 效果类层级

```csharp
// Assets/Scripts/Data/Effect/NodeAreaPayload.cs
/// <summary>节点域效果共享基类：锚点形状是节点域效果的公共参数。</summary>
[Serializable]
public abstract class NodeAreaPayload : EffectPayload
{
    [SerializeField] private AreaShape _areaShape;  // None = 不展开
    public AreaShape AreaShape => _areaShape;
}
```

节点域共享的锚点形状经 `NodeAreaPayload` 基类承载——语义 IS-A 用继承，不因资产数量合并字段。

| 效果类 | 字段 | Build 产物 | 状态 |
|------|------|-----------|------|
| `DamagePayload` | —（继承 NodeAreaPayload） | `DamageNodeAction(int[] nodeIds)` | 实施 |
| `ScanPayload` | `OverlayType _overlayType`（继承 NodeAreaPayload） | `ScanNodeAction(int[] nodeIds, overlayType)` | 实施 |
| `MoveCorePayload` | 继承 NodeAreaPayload（`_areaShape = Cross` 表达目的地派生） | `MoveCoreAction(from, to)`——[from, to] 由解析层按效果目标组件产出（选定 SelfCore + 随机相邻派生） | 实施 |
| `DrawCardPayload` | `int _count` | `DrawCardAction(count)` | 实施 |
| `GainCardPayload` | `CardDataSo _template; int _count` | `GainCardAction(template, count)` | 实施 |
| `PlaceFakeCorePayload` | `FakeCoreKind _kind` | `PlaceFakeCoreAction(kind, nodeId)`（GA 类本身规划中） | 规划 |

命名空间 `Data.Effect`，目录 `Assets/Scripts/Data/Effect/`。

### 2.4 CardDataSo 字段

| 字段 | 类型 | 说明 |
|------|------|------|
| `_effects` | `List<IEffect>`（`[SerializeReference, SubclassSelector]`） | 效果实例列表，内嵌于资产（MVP 单条目；空列表 = 打出无效果入队，旧资产不报错） |
| `_isTransient` | `bool` | 瞬态标记：`CreateCard` 时自动登记 `_transientCardIds` |

目标信息不属 CardDataSo：`_targetType / _selectionMode / _targetCount` 由效果实例的 TargetSpec 承载（§2.1/§2.2）。CardModel 无目标属性，消费方改读 CardModel.Effects 的效果实例。

### 2.5 静态数据与运行时数据分离

```
CardDataSo._effects  —— 静态数据（资产上编辑，全 Run 共享，只读）
        │ CardModel 构造时逐项 IEffect.Clone()
        ▼
CardModel.Effects    —— 运行时副本（每卡实例独立；Run 中修改 / 升级作用于副本）
```

- **深拷贝语义**：`EffectPayload.Clone` 默认 MemberwiseClone 复制全部值类型字段与共享资产引用（如 `GainCardPayload._template` 按引用共享——模板是持久数据，不改写）；`TargetSpec` 逐实例深拷贝（逐字段复制 + 每个 filter 逐一 Clone——JsonUtility 不支持 `[SerializeReference]` 多态，filter 的多态复制由其自身 Clone 承担）。子类新增可变引用类型字段时须重写 Clone。
- **消费方一律读 `CardModel.Effects`**（CardPlayAssembler 装配、未来的升级系统），不读 `CardDataSo.Effects`；运行时修改不触及资产，也不波及同模板的其他卡牌实例。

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

- `CardManager` 提供 `GainCard(CardDataSo template, int count)`；`GainBullet()` 内部复用 `GainCard(_config.BulletCard, 1)`（回合开始得子弹入口）。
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

- 单抽卡（MVP）count = 1，与现状行为一致；多抽卡直接填效果类参数。

---

## 4. 装配流程（CardPlayAssembler / CardPlayer）

### 4.1 位置与顺序

提交边界之后：`Payment.Commit → PlayCard（区域流转）→ 装配入队`。装配不改变支付与区域流转的原子性（效果系统 §1.1：支付与打出仍是直接调用，不是 GA）。

### 4.2 装配逻辑

```csharp
// CardPlayAssembler.BuildSteps：代价步骤 + 按效果实例逐个生成目标步骤
bool hasCost = card.Cost.DiscardCount > 0;
if (hasCost)
    steps.Add(new SelectCostStep(card.Cost, card.CardId));
foreach (var effect in card.Effects)
{
    if (effect.TargetSpec.SelectionMode != SelectionMode.Targeted) continue;  // 非定向效果不产生步骤
    ITargetExpander expander = effect is NodeAreaPayload area
        ? new AreaExpander(area.AreaShape)
        : null;
    steps.Add(new SelectTargetStep(
        new CardTargetSource(card.OwnerPlayerId, effect.TargetSpec, expander), arrowOrigin, hasCost));
}

// CardPlayAssembler.AssembleEffects：返回 GA 列表，不入队
// 装配时按定向效果序数索引 StepResults：代价结果进 Payment、非定向效果无步骤，
// 因此效果序号 ≠ 步骤结果序号（targetStepIndex 只对定向效果递增）
foreach (var effect in card.Effects)          // 运行时副本（§2.5）
{
    var ids = ResolveEffectTargets(card, effect, ctx, targetStepIndex);
    IGameAction ga = effect.Build(ids);
}

// CardPlayer 提交边界后：PlayCard → 装配 → 入队
foreach (var ga in assembler.AssembleEffects(card, ctx))
    BattleManager.Instance.ActionQueue.Enqueue(ga);

private IReadOnlyList<int> ResolveEffectTargets(CardModel card, IEffect effect, ActionContext ctx, int targetStepIndex)
{
    // 目标规格：effect.TargetSpec
    // 选定卡：取 StepResults[targetStepIndex]（点击时经注入的 expander 展开成组）
    // 随机卡（不经步骤链）：TargetResolver.Resolve 合法集 → RandomManager（RngSystem.CardTarget）
    //                        抽 TargetCount 个不重复 → 返回
    // 派生目标（烟雾的随机相邻）：效果 AreaShape（Cross）锚定已选目标经 BoardGeometry 展开
    //                        + 非摧毁过滤 + RandomManager 抽 1，按效果目标组件顺序平铺进 ids
    // 无目标卡（TargetType.None）：返回空
}
```

- 队列访问经 `BattleManager.Instance.ActionQueue`（SceneSingleton 门面，测试面板同款路径）。
- 随机卡按 `TargetCount` 抽取（RngSystem.CardTarget），选定 / 随机两路径统一收敛到 `CommitPlay` 后的装配点。
- **展开器契约**：`ITargetExpander` 为纯函数（`IReadOnlyList<int> Expand(int anchorId)`），由 CardPlayAssembler 从效果形状构造（`AreaExpander` → `BoardGeometry.GetArea`）；`TargetSelector` 点击时调用并校验输出 ⊆ ValidIds，任一输出不合法即按无效点击处理。数据仍是数据（形状为可序列化枚举），扩展器只是它的运行时适配。

### 4.3 与触发系统的衔接（规划）

弃牌触发等触发式效果在未来复用装配层：触发系统（订阅 EventBus）拿到卡牌数据后执行同样的「解析 → Build」，经 `InsertFront` 入队（反应深度沿用）。装配层不感知触发来源——它只做「效果实例 + 目标 → GA」。

---

## 5. 与既有系统的关系

| 系统 | 关系 |
|------|------|
| ActionQueue | 装配层是入队方；`Enqueue`（尾插，depth 0）。装配层不触碰 Pause/Resume/Clear |
| TargetResolver / TargetSelector | 目标解析与选择沿用；`ITargetSource` 不持有形状字段，展开行为经注入的 `ITargetExpander` 提供（会话点击时调用并校验输出 ⊆ ValidIds）；效果实例 TargetSpec 驱动 `CardTargetSource` 构造；Filters 槽走既有过滤器链 |
| CardManager | `GainCard` API；`IsTransient` 标记下沉到数据；区域流转、余烬、事件契约不变 |
| EventBus | 装配层不发布事件；GA 执行期事件流沿用 effect-system §5 |
| CostSystem | 无交互——装配位于支付提交之后 |

---

## 6. 文件清单

| 文件 | 内容 |
|------|------|
| `Assets/Scripts/Data/Effect/IEffect.cs` | 效果统一接口（§2.1） |
| `Assets/Scripts/Data/Effect/EffectPayload.cs` | 抽象效果基类：TargetSpec 持有 + Clone 基实现（§2.1/§2.5） |
| `Assets/Scripts/Data/Effect/NodeAreaPayload.cs` | 节点域效果共享基类（`_areaShape`） |
| `Assets/Scripts/Data/Effect/DamagePayload.cs` | 效果类，继承 NodeAreaPayload → `DamageNodeAction` |
| `Assets/Scripts/Data/Effect/ScanPayload.cs` | `OverlayType`（继承 NodeAreaPayload）→ `ScanNodeAction` |
| `Assets/Scripts/Data/Effect/MoveCorePayload.cs` | 继承 NodeAreaPayload（Cross 目的地派生）→ `MoveCoreAction` |
| `Assets/Scripts/Data/Effect/DrawCardPayload.cs` | `_count` → `DrawCardAction(count)` |
| `Assets/Scripts/Data/Effect/GainCardPayload.cs` | 模板 + 数量 → `GainCardAction` |
| `Assets/Scripts/Data/Card/TargetSpec.cs` | `TargetSpec`（§2.2）+ 逐字段深拷贝（filter 逐一 Clone） |
| `Assets/Scripts/Data/Card/CardDataSo.cs` | `_effects`（`List<IEffect>`，SerializeReference 内嵌）/ `_isTransient`（§2.4） |
| `Assets/Scripts/Gameplay/Card/CardModel.cs` | 运行时效果副本（构造时 Clone，§2.5） |
| `Assets/Scripts/Gameplay/Target/ITargetExpander.cs` | 锚点扩展接口（§4.2） |
| `Assets/Scripts/Gameplay/Target/AreaExpander.cs` | `AreaShape → BoardGeometry.GetArea` 的扩展器实现 |
| `Assets/Scripts/Gameplay/Target/ITargetSource.cs` | `ITargetExpander Expander`（可空 = 不展开） |
| `Assets/Scripts/Gameplay/Target/TargetResolver.cs` | 候选宇宙 + filter 链 + ResolveTargets |
| `Assets/Scripts/Gameplay/Target/TargetSelector.cs` | 点击调用注入 expander + 输出 ⊆ ValidIds 校验 |
| `Assets/Scripts/Gameplay/Card/Runtime/CardTargetSource.cs` | 构造 `(sourcePlayerId, TargetSpec, ITargetExpander)` |
| `Assets/Scripts/Gameplay/Card/ActionSteps/SelectCostStep.cs` | 代价 source 的 `Expander` 置空 |
| `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DamageNodeAction.cs` | `int[]` + 聚合 result + 逐节点 AttackResolvedEvent（§3.1） |
| `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainCardAction.cs` | 模板 + 数量（§3.2） |
| `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/MoveCoreAction.cs` | 构造 `(from, to)`，执行期按 LocalPlayerId 取己方核心（§3.3） |
| `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DrawCardAction.cs` | 构造参数 `(int count)`（§3.4） |
| `Assets/Scripts/Managers/CardManager.cs` | `GainCard` API；`CreateCard` 按 `IsTransient` 登记；`GainBullet` 复用 `GainCard`；`BulletCard` 查询 |
| `Assets/Scripts/Gameplay/Card/Runtime/CardPlayAssembler.cs` | 步骤链构建 + 目标解析 + GA 构建（§4）；消费 `CardModel.Effects` 运行时副本；随机抽 `TargetCount` 个不重复 |
| `Assets/Scripts/Gameplay/Card/Runtime/CardPlayer.cs` | 出牌流程编排：驱动步骤链、提交边界、装配结果入队（§4） |
| `Assets/Scripts/Test/BattleFieldTestInitiator.cs` | GA 测试按钮按新构造签名构建 |

Inspector 配置步骤：

1. 卡牌资产的 `Effects` 列表添加效果实例：元素下拉选择类型（菜单路径 `Data/Effect/Damage` / `Scan` / `MoveCore` / `DrawCard` / `GainCard`），填参数（扫视填 `OverlayType` 与 `AreaShape = Grid2x2`；烟雾填 `AreaShape = Cross`；子弹相关卡填模板与数量；抽牌卡填数量）；
2. 每条效果填写 `TargetSpec`（域 / 选法 / 次数 / 约束；无目标效果填 `TargetType.None`）；
3. `Bullet.asset` 勾选 `IsTransient`。

---

## 7. 扩展路径

| 方向 | 落地方式 |
|------|---------|
| 多效果卡（瞄准 = 探查 + 攻击） | `_effects` 多效果实例 + 每实例独立 `TargetSpec`；步骤链按效果实例生成（已落地）；`StepResults` 按定向效果序数索引，与效果序号不对齐（代价结果进 Payment、非定向效果无步骤） |
| 范围攻击卡 | `DamagePayload` 挂 `NodeAreaPayload` 基类（`_areaShape`），选择会话经扩展器自动展开成组 |
| 触发条件（弃牌触发 / 假核心死亡触发） | `CardDataSo` 增 `CardTriggerEntry { EventType, effects }`；触发系统订阅事件后复用装配层（解析 + Build）经 `InsertFront` 入队（§4.3）。零代价弃牌触发必须随机目标（GDD §4.6 约束）由数据配置保证 |
| StatModifier / Power 持续效果 | 新增效果类接入同一 IEffect 结构；buff 为独立系统（effect-system §9 结论不变） |
| 数值调优（连锁奖励子弹数等，GDD §5.3） | 效果实例字段即调优点——改卡牌资产上的效果实例，不改代码；每数值变体不再需要独立负载资产 |
| CardDatabase（模板目录 + 权重随机） | 落地后 `GainCardPayload` 模板引用换 string ID + 目录查询，`GainCardAction` 构造签名同步 |
| Run 中卡牌效果修改（升级，GDD §7.6） | 运行时效果副本已就位（`CardModel.Effects`，§2.5）：升级修改作用于逐卡副本，资产保持只读，同模板其他实例不受影响。升级数值语义 GDD 未定义，待设计时定 |
| 新效果类 | 实现 `IEffect`（或继承 `EffectPayload` / `NodeAreaPayload`），加 `[Serializable]` 与 `[AddTypeMenu]`；若含可变引用类型字段则重写 `Clone` |

---

## 8. 验收标准

- [ ] 盲击：随机 1 节点 → `DamageNodeAction`（单节点数组）入队执行，摧毁节点，队列日志可见
- [ ] 扫视：选定锚点（点击经 AreaExpander 展开 Grid2x2）→ `ScanNodeAction`（4 节点）→ 叠层 + 核心总数
- [ ] 急袭：多选 2 节点 → 单个 `DamageNodeAction`（长度 2）队列条目，逐个摧毁
- [ ] 烟雾：选定己方核心 → `MoveCoreAction`（to 由效果的 Cross 派生：BoardGeometry + 非摧毁过滤 + 随机）
- [ ] 子弹：`GainCardAction(Bullet 模板)` → 手牌 +1，瞬态标记由 `IsTransient` 数据驱动
- [ ] `Validate` 失败路径：目标已摧毁 → 跳过 + 警告，后续 GA 继续（多节点卡全有或全无）
- [ ] `Effects` 为空的旧资产打出无效果入队，不报错
- [ ] Inspector 中 `Effects` 列表可下拉选择效果类型并配置参数与 TargetSpec
- [ ] 运行时深拷贝：修改某卡实例的效果参数（如抽牌数量）不影响资产与同模板其他实例
- [ ] 弃牌触发先行：支付弃牌触发的效果先于本卡效果执行（FIFO 自然顺序；依赖触发系统落地，属扩展路径 §7）
