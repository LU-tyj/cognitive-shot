---
title: 卡牌效果装载与目标系统扩展器化实现计划
status: in-progress
last_updated: 2026-09-12
last_published: null
related:
  - ../architecture/battle/card-effect-binding-architecture.md
  - ../architecture/battle/effect-system-architecture.md
  - ../architecture/target/target-system-architecture.md
  - ../architecture/card/card-manager-architecture.md
---

# 卡牌效果装载与目标系统扩展器化实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 按 card-effect-binding-architecture.md 落地效果装载层：CardDataSo 效果描述符（CardEffectEntry/TargetSpec + EffectPayload 层级）→ 提交边界后装配 GA 入队；同步完成目标系统扩展器化（AreaShape 移出 Target 契约，注入 ITargetExpander）与 GA 构造签名调整（DamageNodeAction int[]、MoveCoreAction (from,to)、DrawCardAction(count)、GainCardAction 取代 GainBulletAction）。

**Architecture:** 装配层是无状态一步转换——CardPlayer 在提交边界（Payment.Commit → PlayCard）后调 BuildAndEnqueueEffects：解析目标（选定卡读 StepResults / 随机卡经 TargetResolver + RandomManager / 烟雾派生 Cross 相邻随机）→ payload.Build(ids) 产出确定目标的 GA → BattleManager.Instance.ActionQueue.Enqueue。目标会话不再感知几何：ITargetSource 的 AreaShape 字段替换为可空 ITargetExpander（AreaExpander → BoardGeometry.GetArea），TargetResolver.ExpandSelection 删除。

**Tech Stack:** Unity 6.x (URP)、C#、UniTask（现有 ActionQueue）、现有 Utils.EventBus / RandomManager / BoardGeometry。无新包。

**设计文档：** `Docs/architecture/battle/card-effect-binding-architecture.md`（本计划的 spec，任务按 §2–§6 展开）

## Global Constraints

- 不使用 TDD：不建测试 asmdef、不写测试文件；每任务结束做编译验证（Unity batchmode，仅当 Editor 未运行时），最终验收由用户在 Unity Editor 手动完成（以 spec §8 验收标准为准）。
- 不直接编辑 `.unity` / `.prefab` / `.asset` 资产文件——资产侧接线（负载资产创建、Effects 挂载、IsTransient 勾选）作为 Editor 接线步骤列给用户手动完成。
- 沿用现有类名与目录结构；新文件命名与现有惯例一致（PascalCase 文件名 = 类名，单类单文件），并创建对应 `.meta` 文件。
- 文档只述当前状态：架构文档更新删过程性表述（版本号、"本次改动"等）。
- 命名空间：负载层 `Data.Effect`（目录 `Assets/Scripts/Data/Effect/`）；描述符 `Data.Card`；目标系统 `Gameplay.Target`；GA `Gameplay.Battle.ActionQueue.Actions`。

---

### Task 1: GA 基座调整——DamageNodeAction 多节点化 + MoveCoreAction/DrawCardAction 新构造

**Files:**
- Modify: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DamageNodeAction.cs`
- Modify: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/MoveCoreAction.cs`
- Modify: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DrawCardAction.cs`
- Modify: `Assets/Scripts/Utils/EventBus/Events.cs`（新增 AttackResolvedEvent）

**Interfaces:**
- Produces: `DamageNodeAction(int[] nodeIds)`、`MoveCoreAction(int fromNodeId, int toNodeId)`、`DrawCardAction(int count = 1)`；`AttackResolvedEvent { int TargetNodeId; bool HitCore; bool WasDetected; }`（effect-system §5.3 载荷定义，Task 7 文档同步用）
- 注意：此任务后旧调用点（BattleFieldTestInitiator）编译失败属预期，Task 4 修复。

- [ ] **Step 1: DamageNodeAction → int[]，逐节点摧毁 + 结果聚合 + 逐节点发布 AttackResolvedEvent**

整文件替换为：

```csharp
using Cysharp.Threading.Tasks;
using Gameplay.Data;
using Utils.EventBus;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>攻击节点集：按数组顺序逐个摧毁（含核心/假核心），命中信息逐节点发布 AttackResolvedEvent。</summary>
    public class DamageNodeAction : GameAction
    {
        private readonly int[] _nodeIds;

        public DamageNodeAction(int[] nodeIds)
        {
            _nodeIds = nodeIds;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _nodeIds == null || _nodeIds.Length == 0) return false;
            foreach (var id in _nodeIds)
            {
                var node = ctx.BattleField.GetNode(id);
                if (node == null || node.IsDestroyed) return false;
            }
            return true;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            int firstHitCoreNode = -1;
            bool hitCore = false;
            bool wasDetected = false;

            foreach (var id in _nodeIds)
            {
                var node = ctx.BattleField.GetNode(id);
                bool nodeHitCore = node.HasAnyCore;
                bool nodeWasDetected = node.InfoState == InfoState.Detected;
                if (nodeHitCore && firstHitCoreNode < 0) firstHitCoreNode = id;
                hitCore |= nodeHitCore;
                wasDetected |= nodeWasDetected;

                EventBus<AttackResolvedEvent>.Publish(new AttackResolvedEvent
                {
                    TargetNodeId = id,
                    HitCore = nodeHitCore,
                    WasDetected = nodeWasDetected,
                });

                ctx.BattleField.DestroyNode(id);
            }

            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"节点 [{string.Join(",", _nodeIds)}] 已摧毁{(hitCore ? "（命中核心）" : "")}",
                firstHitCoreNode, hitCore, wasDetected));
        }
    }
}
```

- [ ] **Step 2: Events.cs 追加 AttackResolvedEvent**

在 `DrawFailedEvent` 定义之后插入：

```csharp
    public struct AttackResolvedEvent : IEvent
    {
        public int TargetNodeId;
        public bool HitCore;
        public bool WasDetected;
    }
```

- [ ] **Step 3: MoveCoreAction 构造 (from, to)，执行期按 LocalPlayerId 取己方核心**

整文件替换为：

```csharp
using Cysharp.Threading.Tasks;
using Gameplay.Data;
using Gameplay.Data.Node;
using Managers;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>移动己方核心：from → to。执行期按 LocalPlayerId 在 from 节点取己方核心。</summary>
    public class MoveCoreAction : GameAction
    {
        private readonly int _fromNodeId;
        private readonly int _toNodeId;

        public MoveCoreAction(int fromNodeId, int toNodeId)
        {
            _fromNodeId = fromNodeId;
            _toNodeId = toNodeId;
        }

        public override bool Validate(GameContext ctx)
        {
            if (ctx.BattleField == null || _fromNodeId == _toNodeId) return false;
            var from = ctx.BattleField.GetNode(_fromNodeId);
            var to = ctx.BattleField.GetNode(_toNodeId);
            if (from == null || to == null || from.IsDestroyed || to.IsDestroyed) return false;
            return FindOwnCore(from) != null;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var from = ctx.BattleField.GetNode(_fromNodeId);
            var core = FindOwnCore(from).Value;
            ctx.BattleField.MoveCore(_fromNodeId, _toNodeId, core.CoreId);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success,
                $"Core#{core.CoreId}: 节点 {_fromNodeId} → {_toNodeId}"));
        }

        private static CoreInfo? FindOwnCore(NodeModel node)
        {
            foreach (var core in node.Cores)
                if (core.IsReal && core.OwnerPlayerId == BattleManager.Instance.LocalPlayerId)
                    return core;
            return null;
        }
    }
}
```

- [ ] **Step 4: DrawCardAction 构造 (int count)，逐张抽取、中途耗尽停止**

整文件替换为：

```csharp
using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>抽 count 张牌；中途牌库耗尽则停止并返回 Skipped（DrawFailedEvent 由 CardManager 发布）。</summary>
    public class DrawCardAction : GameAction
    {
        private readonly int _count;

        public DrawCardAction(int count = 1)
        {
            _count = count;
        }

        public override bool Validate(GameContext ctx)
        {
            return Managers.CardManager.Instance != null && Managers.CardManager.Instance.DeckCount > 0;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var manager = Managers.CardManager.Instance;
            int drawn = 0;
            while (drawn < _count && manager.DrawCard())
                drawn++;

            if (drawn == 0)
                return UniTask.FromResult(new GameActionResult(
                    GameActionResult.Kind.Skipped, "牌库为空，抽牌失败"));

            bool partial = drawn < _count;
            return UniTask.FromResult(new GameActionResult(
                partial ? GameActionResult.Kind.Skipped : GameActionResult.Kind.Success,
                partial ? $"牌库提前耗尽，仅抽 {drawn}/{_count} 张" : $"抽牌 {drawn} 张"));
        }
    }
}
```

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DamageNodeAction.cs \
        Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/MoveCoreAction.cs \
        Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/DrawCardAction.cs \
        Assets/Scripts/Utils/EventBus/Events.cs
git commit -m "Rework GA constructors: DamageNodeAction takes int[] with aggregated result and per-node AttackResolvedEvent publish, MoveCoreAction takes (from,to) and resolves own core by LocalPlayerId at execution, DrawCardAction takes count and stops mid-way on deck exhaustion"
```

---

### Task 2: 效果数据层——EffectPayloadSo 层级 + CardEffectEntry/TargetSpec + CardDataSo 加字段

**Files:**
- Create: `Assets/Scripts/Data/Effect/`（新目录 + 文件夹 `.meta`）
- Create: `Assets/Scripts/Data/Effect/EffectPayloadSo.cs`（+ `.meta`）
- Create: `Assets/Scripts/Data/Effect/NodeAreaPayload.cs`（+ `.meta`）
- Create: `Assets/Scripts/Data/Effect/DamagePayload.cs`（+ `.meta`）
- Create: `Assets/Scripts/Data/Effect/ScanPayload.cs`（+ `.meta`）
- Create: `Assets/Scripts/Data/Effect/MoveCorePayload.cs`（+ `.meta`）
- Create: `Assets/Scripts/Data/Effect/DrawCardPayload.cs`（+ `.meta`）
- Create: `Assets/Scripts/Data/Effect/GainCardPayload.cs`（+ `.meta`）
- Create: `Assets/Scripts/Data/Card/CardEffectEntry.cs`（+ `.meta`，含 CardEffectEntry 与 TargetSpec 两类）
- Modify: `Assets/Scripts/Data/Card/CardDataSo.cs`（加 `_effects` / `_isTransient`，旧目标字段暂留，Task 6 移除）

**Interfaces:**
- Consumes: Task 1 的 GA 构造签名
- Produces: `EffectPayloadSo.Build(IReadOnlyList<int>) → IGameAction`（null = 无法构建）；`NodeAreaPayload.AreaShape`；`CardEffectEntry.Payload/TargetSpec`；`TargetSpec.TargetType/SelectionMode/TargetCount/Filters`；`CardDataSo.Effects/IsTransient`
- 决策说明：`DamagePayload` 直接继承 `NodeAreaPayload`（spec §7 范围攻击卡由此成为纯数据扩展）；`MoveCorePayload` 的 `AreaShape = Cross` 表达目的地派生（解析层消费，§4.2）；每个新 `.meta` 文件生成全新随机 GUID，格式复制同目录现有 `.meta`。

- [ ] **Step 1: 新建目录与 EffectPayloadSo / NodeAreaPayload**

`Assets/Scripts/Data/Effect.meta`（文件夹 meta，新 GUID）；`Assets/Scripts/Data/Effect/EffectPayloadSo.cs`：

```csharp
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>效果负载基类：类型即判别符，Build 把解析层产出的确定目标翻译为 GA（纯翻译函数，零环境依赖）。</summary>
    public abstract class EffectPayloadSo : ScriptableObject
    {
        /// <summary>装配期构建 GA。selectedIds 为域无关的确定实体 ID（可为空：无目标效果）。
        /// 目标不足无法构建时返回 null，由装配层跳过并警告。</summary>
        public abstract IGameAction Build(IReadOnlyList<int> selectedIds);

        protected static int[] ToArray(IReadOnlyList<int> ids)
        {
            if (ids == null || ids.Count == 0) return System.Array.Empty<int>();
            var array = new int[ids.Count];
            for (int i = 0; i < ids.Count; i++)
                array[i] = ids[i];
            return array;
        }
    }
}
```

`Assets/Scripts/Data/Effect/NodeAreaPayload.cs`：

```csharp
using Gameplay.Target;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>节点域负载共享基类：锚点形状是节点域效果的公共参数（None = 不展开）。</summary>
    public abstract class NodeAreaPayload : EffectPayloadSo
    {
        [SerializeField] private AreaShape _areaShape;
        public AreaShape AreaShape => _areaShape;
    }
}
```

- [ ] **Step 2: 五个具体负载**

`DamagePayload.cs`：

```csharp
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>摧毁节点集。AreaShape 非 None 时选择会话经扩展器展开成组（范围攻击卡）。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/DamagePayload", fileName = "DamagePayload")]
    public sealed class DamagePayload : NodeAreaPayload
    {
        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => new DamageNodeAction(ToArray(selectedIds));
    }
}
```

`ScanPayload.cs`：

```csharp
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Gameplay.Data;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>扫描节点集：叠层 + 核心总数。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/ScanPayload", fileName = "ScanPayload")]
    public sealed class ScanPayload : NodeAreaPayload
    {
        [SerializeField] private OverlayType _overlayType;
        public OverlayType OverlayType => _overlayType;

        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => new ScanNodeAction(ToArray(selectedIds), _overlayType);
    }
}
```

`MoveCorePayload.cs`：

```csharp
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>移动己方核心。AreaShape（Cross）表达目的地派生——解析层按形状展开相邻节点随机取 1，平铺为 [from, to]。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/MoveCorePayload", fileName = "MoveCorePayload")]
    public sealed class MoveCorePayload : NodeAreaPayload
    {
        public override IGameAction Build(IReadOnlyList<int> selectedIds)
        {
            if (selectedIds == null || selectedIds.Count < 2) return null;
            return new MoveCoreAction(selectedIds[0], selectedIds[1]);
        }
    }
}
```

`DrawCardPayload.cs`：

```csharp
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>抽牌。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/DrawCardPayload", fileName = "DrawCardPayload")]
    public sealed class DrawCardPayload : EffectPayloadSo
    {
        [SerializeField] private int _count = 1;
        public int Count => _count;

        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => new DrawCardAction(_count);
    }
}
```

`GainCardPayload.cs`：

```csharp
using Data.Card;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>获得卡牌：模板 × 数量。</summary>
    [CreateAssetMenu(menuName = "Data/Effect/GainCardPayload", fileName = "GainCardPayload")]
    public sealed class GainCardPayload : EffectPayloadSo
    {
        [SerializeField] private CardDataSo _template;
        [SerializeField] private int _count = 1;

        public override IGameAction Build(IReadOnlyList<int> selectedIds)
            => _template != null ? new GainCardAction(_template, _count) : null;
    }
}
```

- [ ] **Step 3: 为 7 个新脚本 + 文件夹创建 `.meta` 文件**（格式复制同目录现有 `.meta`，guid 为 32 位随机十六进制）

- [ ] **Step 4: CardEffectEntry.cs（CardEffectEntry + TargetSpec）**

```csharp
using System;
using System.Collections.Generic;
using Data.Effect;
using Gameplay.Card;
using Gameplay.Target;
using UnityEngine;

namespace Data.Card
{
    /// <summary>效果描述符：负载 + 目标规格。目标信息唯一存在于 entry（卡级不设目标字段）。</summary>
    [Serializable]
    public class CardEffectEntry
    {
        [SerializeField] private EffectPayloadSo _payload;
        [SerializeField] private TargetSpec _targetSpec = new();

        public EffectPayloadSo Payload => _payload;
        public TargetSpec TargetSpec => _targetSpec;
    }

    /// <summary>目标规格：只承载选择会话消费的字段（域 / 选法 / 次数 / 约束），不含形状。</summary>
    [Serializable]
    public class TargetSpec
    {
        [SerializeField] private TargetType _targetType = TargetType.None;
        [SerializeField] private SelectionMode _selectionMode = SelectionMode.None;
        [SerializeField] private int _targetCount = 1;
        [SerializeReference] private List<ITargetFilter> _filters;

        public TargetType TargetType => _targetType;
        public SelectionMode SelectionMode => _selectionMode;
        public int TargetCount => _targetCount;
        public IReadOnlyList<ITargetFilter> Filters => _filters ?? Array.Empty<ITargetFilter>();
    }
}
```

- [ ] **Step 5: CardDataSo 加 `_effects` / `_isTransient`（旧目标字段暂留，Task 6 移除）**

在 `_targetCount` 字段后追加：

```csharp
        [SerializeField] private List<CardEffectEntry> _effects = new();
        [SerializeField] private bool _isTransient;
```

在 `RequiresTarget` 属性后追加：

```csharp
        public IReadOnlyList<CardEffectEntry> Effects => _effects;
        public bool IsTransient => _isTransient;
```

并加 `using System.Collections.Generic;`（若未引用）。

- [ ] **Step 6: Commit**

```bash
git add Assets/Scripts/Data/Effect Assets/Scripts/Data/Card/CardEffectEntry.cs Assets/Scripts/Data/Card/CardEffectEntry.cs.meta Assets/Scripts/Data/Card/CardDataSo.cs
git commit -m "Add effect data layer: EffectPayloadSo hierarchy (NodeAreaPayload base with AreaShape, Damage/Scan/MoveCore/DrawCard/GainCard payloads) and CardEffectEntry/TargetSpec descriptors, CardDataSo gains _effects/_isTransient"
```

---

### Task 3: GainCardAction 新增 + CardManager GainCard API（删除 GainBulletAction）

**Files:**
- Create: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainCardAction.cs`（+ `.meta`）
- Delete: `Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainBulletAction.cs`（+ `.meta`）
- Modify: `Assets/Scripts/Managers/CardManager.cs`

**Interfaces:**
- Consumes: Task 2 的 `CardDataSo.IsTransient`
- Produces: `GainCardAction(CardDataSo template, int count = 1)`；`CardManager.GainCard(CardDataSo, int)`；`CardManager.BulletCard`（测试面板与连锁奖励查询用）

- [ ] **Step 1: GainCardAction.cs（+ .meta）**

```csharp
using Cysharp.Threading.Tasks;
using Data.Card;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>获得卡牌：模板实例化 ×count 入手牌（瞬态标记由模板 IsTransient 数据驱动）。</summary>
    public class GainCardAction : GameAction
    {
        private readonly CardDataSo _template;
        private readonly int _count;

        public GainCardAction(CardDataSo template, int count = 1)
        {
            _template = template;
            _count = count;
        }

        public override bool Validate(GameContext ctx)
        {
            return _template != null && Managers.CardManager.Instance != null;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            Managers.CardManager.Instance.GainCard(_template, _count);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success, $"获得 {_count} 张 {_template.CardName}"));
        }
    }
}
```

- [ ] **Step 2: CardManager——GainCard 新 API、CreateCard 瞬态登记、GainBullet 复用、BulletCard 查询属性**

`CreateCard` 替换为：

```csharp
        private CardModel CreateCard(CardDataSo data)
        {
            var card = data.ToModel();
            card.CardId = _nextCardId++;
            if (data.IsTransient)
                _transientCardIds.Add(card.CardId);
            return card;
        }
```

`GainBullet` 替换为（在 `DrawCard` 之后）：

```csharp
        /// <summary>
        /// 获得卡牌：模板 → 实例 ×count → 入手牌（手牌满溢出走 AddToHand 统一路由）。
        /// </summary>
        public void GainCard(CardDataSo template, int count)
        {
            if (!EnsureReady()) return;
            if (template == null)
            {
                Debug.LogError("[CardManager] GainCard 收到 null 模板", this);
                return;
            }

            for (int i = 0; i < count; i++)
            {
                var card = CreateCard(template);
                AddToHand(card, CardZone.None);
            }
        }

        /// <summary>
        /// 获得子弹（回合开始入口）：复用 GainCard。Config 未配置 BulletCard 时报错拒绝。
        /// </summary>
        public void GainBullet()
        {
            if (!EnsureReady()) return;

            if (_config.BulletCard == null)
            {
                Debug.LogError("[CardManager] Config 未配置 BulletCard，无法获得子弹", this);
                return;
            }

            GainCard(_config.BulletCard, 1);
        }

        /// <summary>Config 的子弹模板（连锁奖励 / 测试面板查询用）。</summary>
        public CardDataSo BulletCard => _config != null ? _config.BulletCard : null;
```

（`GainBullet` 原实现中 `_transientCardIds.Add(bullet.CardId)` 移除——瞬态登记下沉到 `CreateCard`。）

- [ ] **Step 3: 删除 GainBulletAction.cs 与 GainBulletAction.cs.meta**

```bash
rm Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainBulletAction.cs \
   Assets/Scripts/Gameplay/Battle/ActionQueue/Actions/GainBulletAction.cs.meta
```

- [ ] **Step 4: Commit**

```bash
git add -A Assets/Scripts/Gameplay/Battle/ActionQueue/Actions Assets/Scripts/Managers/CardManager.cs
git commit -m "Add GainCardAction and CardManager.GainCard; delete GainBulletAction: transient registration sinks into CreateCard driven by CardDataSo.IsTransient, GainBullet reuses GainCard(BulletCard, 1), BulletCard exposed for chain reward and test panel"
```

---

### Task 4: 测试面板适配新 GA 构造

**Files:**
- Modify: `Assets/Scripts/Test/BattleFieldTestInitiator.cs`

**Interfaces:**
- Consumes: Task 1/3 的构造签名

- [ ] **Step 1: GA 条目表——GainBullet → GainCard**

`_gaEntries` 初始化替换为：

```csharp
            _gaEntries = new (string, string, System.Func<IGameAction>)[]
            {
                ("DamageNode", "全部选中节点", BuildDamageNode),
                ("ScanNode", "全部选中节点", BuildScanNode),
                ("MoveCore", "前2个选中节点", BuildMoveCore),
                ("DrawCard", "抽 1 张", () => new DrawCardAction()),
                ("GainCard", "子弹模板 ×1", BuildGainCard),
            };
```

- [ ] **Step 2: 构造方法适配**

`BuildDamageNode` 替换为：

```csharp
        private IGameAction BuildDamageNode()
        {
            if (_selectedNodeIds.Count == 0) return null;
            return new DamageNodeAction(_selectedNodeIds.ToArray());
        }
```

`BuildMoveCore` 替换为（不再取 coreId，执行期按 LocalPlayerId 解析）：

```csharp
        private IGameAction BuildMoveCore()
        {
            if (_battleManager == null || _selectedNodeIds.Count < 2) return null;
            var ids = _selectedNodeIds.Take(2).ToArray();
            var from = _battleManager.BattlefieldModel.GetNode(ids[0]);
            if (from.TotalCoreCount == 0) return null;
            return new MoveCoreAction(ids[0], ids[1]);
        }
```

新增 `BuildGainCard`：

```csharp
        private IGameAction BuildGainCard()
        {
            var template = CardManager.Instance != null ? CardManager.Instance.BulletCard : null;
            return template != null ? new GainCardAction(template) : null;
        }
```

- [ ] **Step 3: 插队测试的 DamageNodeAction 数组化**

`EnqueueInsertFrontTest` 中 `new DamageNodeAction(ids[1])` → `new DamageNodeAction(new[] { ids[1] })`；`TestCompositeAction.ExecuteAsync` 中 `new DamageNodeAction(_childNodeId)` → `new DamageNodeAction(new[] { _childNodeId })`。

- [ ] **Step 4: Commit**

```bash
git add Assets/Scripts/Test/BattleFieldTestInitiator.cs
git commit -m "Adapt BattleFieldTestInitiator to new GA constructors: DamageNodeAction int[], MoveCoreAction (from,to), GainBullet entry replaced by GainCard(BulletCard template)"
```

---

### Task 5: 目标系统扩展器化——AreaShape 移出 Target 契约

**Files:**
- Create: `Assets/Scripts/Gameplay/Target/ITargetExpander.cs`（+ `.meta`）
- Create: `Assets/Scripts/Gameplay/Target/AreaExpander.cs`（+ `.meta`）
- Modify: `Assets/Scripts/Gameplay/Target/AreaShape.cs`（+ Cross）
- Modify: `Assets/Scripts/Gameplay/BattleField/BoardGeometry.cs`（GetArea 支持 Cross）
- Modify: `Assets/Scripts/Gameplay/Target/ITargetSource.cs`（AreaShape → Expander）
- Modify: `Assets/Scripts/Gameplay/Target/TargetResolver.cs`（删 ExpandSelection）
- Modify: `Assets/Scripts/Gameplay/Target/TargetSelector.cs`（点击经注入 expander + ⊆ ValidIds 校验）
- Modify: `Assets/Scripts/Gameplay/Card/ActionSteps/SelectCostStep.cs`（HandCostTargetSource 加 Expander）
- Modify: `Assets/Scripts/Gameplay/Card/Runtime/CardTargetSource.cs`（AreaShape 参数 → ITargetExpander；构造仍收 CardModel，Task 6 换 TargetSpec）
- Modify: `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs`（UpdateAreaPreview 经 Expander）

**Interfaces:**
- Produces: `ITargetExpander { IReadOnlyList<int> Expand(int anchorId); }`（纯函数）；`AreaExpander(AreaShape)`；`AreaShape.Cross`（锚点 + 上下左右正交邻点，越界裁剪）；`ITargetSource.Expander`（可空 = 不展开）
- 决策说明：Cross 展开含锚点自身（锚点展开语义一致）；MoveCore 的"排除自身"由 Task 6 解析层过滤。BattleFieldView 悬停预览显示扩展器原始输出（与现状一致，不含 ValidIds 过滤）。

- [ ] **Step 1: ITargetExpander.cs + AreaExpander.cs（+ .meta）**

```csharp
using System.Collections.Generic;

namespace Gameplay.Target
{
    /// <summary>锚点扩展器：纯函数——锚点 ID → 展开的 ID 集（选择会话消费，不感知几何）。</summary>
    public interface ITargetExpander
    {
        IReadOnlyList<int> Expand(int anchorId);
    }
}
```

```csharp
using System.Collections.Generic;
using Gameplay.Data;

namespace Gameplay.Target
{
    /// <summary>AreaShape → BoardGeometry.GetArea 的运行时适配。</summary>
    public sealed class AreaExpander : ITargetExpander
    {
        private readonly AreaShape _shape;

        public AreaExpander(AreaShape shape)
        {
            _shape = shape;
        }

        public IReadOnlyList<int> Expand(int anchorId)
            => BoardGeometry.GetArea(anchorId, _shape);
    }
}
```

- [ ] **Step 2: AreaShape 加 Cross**

```csharp
namespace Gameplay.Target
{
    public enum AreaShape
    {
        None,
        Grid2x2,
        Cross,
    }
}
```

- [ ] **Step 3: BoardGeometry.GetArea 支持 Cross**（switch 改写）

```csharp
        /// <summary>区域展开：None → 锚点自身；Cross → 锚点 + 正交邻点（越界裁剪）；
        /// Grid2x2 → anchor 为左上角，右/下越界收缩。</summary>
        public static int[] GetArea(int anchorId, AreaShape shape)
        {
            var (row, col) = IdToRowCol(anchorId);

            if (shape == AreaShape.None)
                return new[] { anchorId };

            if (shape == AreaShape.Cross)
            {
                var cross = new List<int> { anchorId };
                if (row > 0) cross.Add(RowColToId(row - 1, col));
                if (row < GridRows - 1) cross.Add(RowColToId(row + 1, col));
                if (col > 0) cross.Add(RowColToId(row, col - 1));
                if (col < GridCols - 1) cross.Add(RowColToId(row, col + 1));
                return cross.ToArray();
            }

            int rows = Math.Min(2, GridRows - row);
            int cols = Math.Min(2, GridCols - col);
            var result = new int[rows * cols];
            int i = 0;
            for (int r = row; r < row + rows; r++)
                for (int c = col; c < col + cols; c++)
                    result[i++] = RowColToId(r, c);
            return result;
        }
```

- [ ] **Step 4: ITargetSource——AreaShape → Expander**

```csharp
using System.Collections.Generic;

namespace Gameplay.Target
{
    public interface ITargetSource
    {
        int SourcePlayerId { get; }
        TargetType TargetType { get; }
        int RequiredCount { get; }
        ITargetExpander Expander { get; }
        IReadOnlyList<ITargetFilter> Filters { get; }
    }
}
```

- [ ] **Step 5: TargetResolver 删除 ExpandSelection**

删除整个 `ExpandSelection` 方法（`Resolve` / `ResolveTargets` 不变），文件头注释中"区域展开"措辞同步为"候选宇宙枚举 + filter 链 + 目标实体解析"。

- [ ] **Step 6: TargetSelector——点击经注入 expander**

`OnTargetClicked` 中：

```csharp
                var expanded = TargetResolver.ExpandSelection(_context.Source, entityId, _context.ValidIds);
                if (expanded == null) return;
```

替换为：

```csharp
                var expanded = ExpandClick(entityId);
                if (expanded == null) return;
```

新增私有方法：

```csharp
        /// <summary>点击展开：无扩展器 → 单点组；有扩展器 → 输出必须全部 ⊆ ValidIds，任一不合法按无效点击处理。</summary>
        private List<int> ExpandClick(int entityId)
        {
            var expander = _context.Source.Expander;
            if (expander == null)
                return new List<int> { entityId };

            var area = expander.Expand(entityId);
            var result = new List<int>(area.Count);
            foreach (var id in area)
            {
                if (!_context.ValidIds.Contains(id)) return null;
                result.Add(id);
            }
            return result;
        }
```

- [ ] **Step 7: SelectCostStep.HandCostTargetSource——Expander 置空**

```csharp
            public AreaShape AreaShape => AreaShape.None;
```
替换为：
```csharp
            public ITargetExpander Expander => null;
```

- [ ] **Step 8: CardTargetSource——AreaShape 参数 → ITargetExpander（构造仍收 CardModel，Task 6 换 TargetSpec）**

```csharp
using System;
using System.Collections.Generic;
using Gameplay.Target;

namespace Gameplay.Card.Runtime
{
    public sealed class CardTargetSource : ITargetSource
    {
        public int SourcePlayerId { get; }
        public TargetType TargetType { get; }
        public int RequiredCount { get; }
        public ITargetExpander Expander { get; }
        public IReadOnlyList<ITargetFilter> Filters { get; }

        public CardTargetSource(CardModel card, ITargetExpander expander = null,
                                IReadOnlyList<ITargetFilter> filters = null)
        {
            SourcePlayerId = card.OwnerPlayerId;
            TargetType = card.TargetType;
            RequiredCount = card.TargetCount;
            Expander = expander;
            Filters = filters ?? Array.Empty<ITargetFilter>();
        }
    }
}
```

- [ ] **Step 9: BattleFieldView.UpdateAreaPreview——经 Expander**

方法体替换为：

```csharp
        private void UpdateAreaPreview(int anchorId)
        {
            var raw = anchorId >= 0 && _context.Source.Expander != null
                ? _context.Source.Expander.Expand(anchorId)
                : null;
            int[] newIds = raw == null ? null : raw.ToArray();

            foreach (var id in _previewIds)
                if (newIds == null || System.Array.IndexOf(newIds, id) < 0)
                    NodeViews[id].ShowGroupOutline(false);
            if (newIds != null)
                foreach (var id in newIds)
                    if (!_previewIds.Contains(id))
                        NodeViews[id].ShowGroupOutline(true);

            _previewIds.Clear();
            if (newIds != null)
                _previewIds.AddRange(newIds);
        }
```

（`raw.ToArray()` 需文件已有 `using System.Linq;`，没有则补上。）

- [ ] **Step 10: Commit**

```bash
git add Assets/Scripts/Gameplay/Target Assets/Scripts/Gameplay/BattleField/BoardGeometry.cs Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs Assets/Scripts/Gameplay/Card/ActionSteps/SelectCostStep.cs Assets/Scripts/Gameplay/Card/Runtime/CardTargetSource.cs
git commit -m "Remove AreaShape from target contracts: inject ITargetExpander (AreaExpander wrapping BoardGeometry.GetArea) into ITargetSource, delete TargetResolver.ExpandSelection, TargetSelector expands on click with all-outputs-valid check, AreaShape gains Cross and GetArea supports orthogonal neighbors"
```

---

### Task 6: 卡牌流程 entry 驱动化——CardDataSo/CardModel 目标字段移除 + CardPlayer 装配

**Files:**
- Modify: `Assets/Scripts/Data/Card/CardDataSo.cs`（移除 `_targetType/_selectionMode/_targetCount` + 4 个属性）
- Modify: `Assets/Scripts/Gameplay/Card/CardModel.cs`（移除目标属性 + AsTargetSource）
- Modify: `Assets/Scripts/Gameplay/Card/Runtime/CardTargetSource.cs`（构造改 `(sourcePlayerId, TargetSpec, ITargetExpander)`）
- Modify: `Assets/Scripts/Gameplay/Card/Runtime/CardPlayer.cs`（entry 驱动步骤链与装配）

**Interfaces:**
- Consumes: Task 2 的 CardEffectEntry/TargetSpec/Effects、Task 5 的 ITargetExpander/AreaExpander
- Produces: `CardPlayer` 内部 `BuildAndEnqueueEffects / ResolveEffectTargets / ResolveRandomTargets / ResolveMoveCoreTargets`
- 决策说明：
  - 出牌流程统一走 `PlayCardAsync`（旧"无代价随机快路径"合并——随机带代价卡因此修复了此前不解析目标的缺口）；无交互卡（无效果/随机无代价）步骤链为空，直接提交。
  - 扩展器注入仅当 `TargetType == AnyNode`（核心域 id 不可做节点几何展开；MoveCore 的 Cross 在解析层派生）。
  - 随机卡抽 `TargetCount` 个不重复（RngSystem.CardTarget，swap-remove 池）；烟雾相邻派生用 RngSystem.CoreMove（枚举注释即"烟雾结算"）。
  - `SelectionMode.All` 当前无卡使用 → 默认分支警告 + 空目标（不实现）。
  - 装配位于 PlayCard（区域流转）之后、动画回调内；payload.Build 返回 null（目标不足）→ 跳过 + 警告。

- [ ] **Step 1: CardDataSo 移除目标字段与属性**

删除 `_targetType/_selectionMode/_targetCount` 三个字段与 `TargetType/SelectionMode/TargetCount/RequiresTarget` 四个属性；`using Gameplay.Target;` 若不再使用则删除。

- [ ] **Step 2: CardModel 移除目标属性与 AsTargetSource**

删除 `TargetType/SelectionMode/TargetCount/RequiresTarget` 属性与 `AsTargetSource()` 方法（`ITarget` 实现保留：`EntityId => CardId`）。

- [ ] **Step 3: CardTargetSource 新构造**

```csharp
using System.Collections.Generic;
using Data.Card;
using Gameplay.Target;

namespace Gameplay.Card.Runtime
{
    public sealed class CardTargetSource : ITargetSource
    {
        public int SourcePlayerId { get; }
        public TargetType TargetType { get; }
        public int RequiredCount { get; }
        public ITargetExpander Expander { get; }
        public IReadOnlyList<ITargetFilter> Filters { get; }

        public CardTargetSource(int sourcePlayerId, TargetSpec spec, ITargetExpander expander)
        {
            SourcePlayerId = sourcePlayerId;
            TargetType = spec.TargetType;
            RequiredCount = spec.TargetCount;
            Expander = expander;
            Filters = spec.Filters;
        }
    }
}
```

（`Filters` 空安全由 `TargetSpec.Filters` 的 `Array.Empty` 兜底，不再需要 `??`。）

- [ ] **Step 4: CardPlayer 重写（整文件替换）**

```csharp
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Data.Card;
using Data.Effect;
using Gameplay.Battle.ActionQueue;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Cost;
using Gameplay.Card.Zones;
using Gameplay.Data;
using Gameplay.Data.Node;
using Gameplay.Target;
using Managers;
using UnityEngine;

namespace Gameplay.Card.Runtime
{
    /// <summary>出牌流程编排：组装 ActionStep 链、消费步骤结果、提交边界（Payment.Commit → 动画 → PlayCard → 效果装配入队）。
    /// 不实现代价规则、不判断目标合法性。</summary>
    public class CardPlayer : SceneSingleton<CardPlayer>
    {
        [SerializeField] private HandView _handView;

        #region Unity Lifecycle
        private void Start()
        {
            if (_handView == null)
                _handView = FindFirstObjectByType<HandView>();
        }
        #endregion

        # region Public API - 出牌流程
        /// <summary>出牌意图（CardViewController.PlayedState.OnEnter 直调）。</summary>
        public void OnPlayRequested(int cardId)
        {
            var manager = CardManager.Instance;
            if (manager == null) return;
            var card = FindCard(cardId);
            if (card == null) return;
            if (!TryGetView(cardId, out var view)) return;

            if (!CostSystem.CanPlay(card.Cost, manager.HandModels, 0, card.CardId))
            {
                view.NotifyCancelled();
                Debug.Log("[CardPlayer] 代价不足，取消出牌");
                return;
            }

            Debug.Log($"[CardPlayer] 开始出牌流程：{card.CardName}（代价 {card.Cost.DiscardCount}，效果 {card.Data.Effects.Count} 条）");
            PlayCardAsync(card, view).Forget();
        }
        #endregion

        #region Private API - 私有辅助方法
        private async UniTaskVoid PlayCardAsync(CardModel card, CardViewController view)
        {
            var ctx = new ActionContext
            {
                PlayedCard = card,
                Player = this,
                Payment = new PaymentSession(card.Cost),
            };

            var steps = BuildSteps(card, view.transform);
            try
            {
                foreach (var step in steps)
                {
                    step.OnEnter(ctx);
                    try
                    {
                        var result = await step.ExecuteAsync();
                        HandleStepResult(step, result, ctx);
                    }
                    finally
                    {
                        step.OnExit();
                    }
                }

                if (!ctx.Payment.Validate())
                    throw new OperationCanceledException("支付组合校验失败");

                if (!ctx.Payment.Commit())
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 支付提交失败");

                CommitPlay(card, view, ctx);
            }
            catch (OperationCanceledException)
            {
                ctx.Payment.Cancel();
                view.NotifyCancelled();
            }
        }

        private void CommitPlay(CardModel card, CardViewController view, ActionContext ctx)
        {
            // 动画须在 PlayCard 之前：PlayCard 触发 CardZoneChangedEvent → HandView 回收视图
            view.PlayUseAnimation(() =>
            {
                CardManager.Instance.PlayCard(card.CardId);
                BuildAndEnqueueEffects(card, ctx);
            });
        }

        #region 效果装配（提交边界之后）
        private void BuildAndEnqueueEffects(CardModel card, ActionContext ctx)
        {
            var effects = card.Data.Effects;
            for (int i = 0; i < effects.Count; i++)
            {
                var entry = effects[i];
                if (entry.Payload == null)
                {
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 第 {i} 条效果缺少 Payload，跳过");
                    continue;
                }

                var ids = ResolveEffectTargets(card, entry, ctx, i);
                IGameAction ga = entry.Payload.Build(ids);
                if (ga == null)
                {
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 效果装配失败（目标不足），跳过");
                    continue;
                }

                BattleManager.Instance.ActionQueue.Enqueue(ga);
                Debug.Log($"[CardPlayer] {card.CardName} 效果入队：{ga.GetType().Name}（目标 {ids.Count} 个）");
            }
        }

        private IReadOnlyList<int> ResolveEffectTargets(CardModel card, CardEffectEntry entry, ActionContext ctx, int stepIndex)
        {
            var spec = entry.TargetSpec;
            if (spec.TargetType == TargetType.None)
                return Array.Empty<int>();

            switch (spec.SelectionMode)
            {
                case SelectionMode.Targeted:
                {
                    if (stepIndex >= ctx.StepResults.Count)
                    {
                        Debug.LogWarning($"[CardPlayer] {card.CardName} 缺少步骤结果，目标解析失败");
                        return Array.Empty<int>();
                    }
                    var selected = ctx.StepResults[stepIndex].TargetIds;
                    return entry.Payload is MoveCorePayload move
                        ? ResolveMoveCoreTargets(move, selected)
                        : selected;
                }
                case SelectionMode.Random:
                    return ResolveRandomTargets(card, spec);
                default:
                    Debug.LogWarning($"[CardPlayer] {card.CardName} 的选择模式 {spec.SelectionMode} 未支持，目标解析为空");
                    return Array.Empty<int>();
            }
        }

        /// <summary>随机目标：合法集抽 TargetCount 个不重复（RngSystem.CardTarget）。</summary>
        private static IReadOnlyList<int> ResolveRandomTargets(CardModel card, TargetSpec spec)
        {
            if (spec.TargetCount <= 0) return Array.Empty<int>();

            var source = new CardTargetSource(card.OwnerPlayerId, spec, null);
            var pool = new List<int>(TargetResolver.Resolve(source, Array.Empty<int>()));
            if (pool.Count == 0)
            {
                Debug.LogWarning($"[CardPlayer] {card.CardName} 无合法随机目标");
                return Array.Empty<int>();
            }

            int count = Mathf.Min(spec.TargetCount, pool.Count);
            var result = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                int index = RandomManager.Instance.GetNextInt(RngSystem.CardTarget, 0, pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }

            Debug.Log($"[CardPlayer] {card.CardName} 随机命中目标 [{string.Join(",", result)}]");
            return result;
        }

        /// <summary>烟雾目的地派生：选定核心所在节点 → Cross 相邻（非摧毁、排除自身）→ 随机 1（RngSystem.CoreMove），平铺为 [from, to]。</summary>
        private static IReadOnlyList<int> ResolveMoveCoreTargets(MoveCorePayload payload, IReadOnlyList<int> selectedIds)
        {
            if (selectedIds == null || selectedIds.Count == 0)
            {
                Debug.LogWarning("[CardPlayer] 烟雾目标解析：未选定核心");
                return Array.Empty<int>();
            }

            var model = BattleManager.Instance?.BattlefieldModel;
            if (model == null) return Array.Empty<int>();

            NodeModel fromNode = null;
            foreach (var node in model.NodeModels)
            {
                if (node.FindCore(selectedIds[0]))
                {
                    fromNode = node;
                    break;
                }
            }
            if (fromNode == null)
            {
                Debug.LogWarning($"[CardPlayer] 烟雾目标解析：核心 #{selectedIds[0]} 未找到所在节点");
                return Array.Empty<int>();
            }

            var candidates = new List<int>();
            foreach (var id in BoardGeometry.GetArea(fromNode.NodeId, payload.AreaShape))
            {
                if (id == fromNode.NodeId) continue;
                var neighbor = model.GetNode(id);
                if (neighbor != null && !neighbor.IsDestroyed)
                    candidates.Add(id);
            }
            if (candidates.Count == 0)
            {
                Debug.LogWarning("[CardPlayer] 烟雾目标解析：无可移动的相邻节点");
                return Array.Empty<int>();
            }

            int toNodeId = candidates[RandomManager.Instance.GetNextInt(RngSystem.CoreMove, 0, candidates.Count)];
            Debug.Log($"[CardPlayer] 烟雾：核心 #{selectedIds[0]} 节点 {fromNode.NodeId} → {toNodeId}");
            return new[] { fromNode.NodeId, toNodeId };
        }
        #endregion

        /// <summary>步骤链（MVP 单 entry）：代价步骤 + 目标步骤（entry TargetSpec 驱动；扩展器仅节点域注入）。</summary>
        private IReadOnlyList<IActionStep<TargetResult>> BuildSteps(CardModel card, Transform arrowOrigin)
        {
            var steps = new List<IActionStep<TargetResult>>();
            bool hasCost = card.Cost.DiscardCount > 0;
            if (hasCost)
                steps.Add(new SelectCostStep(card.Cost, card.CardId));

            var effects = card.Data.Effects;
            if (effects.Count == 0) return steps;

            var entry = effects[0];
            var spec = entry.TargetSpec;
            if (spec.SelectionMode != SelectionMode.Targeted) return steps;

            ITargetExpander expander = null;
            if (spec.TargetType == TargetType.AnyNode && entry.Payload is NodeAreaPayload area)
                expander = new AreaExpander(area.AreaShape);

            steps.Add(new SelectTargetStep(
                new CardTargetSource(card.OwnerPlayerId, spec, expander), arrowOrigin, hasCost));
            return steps;
        }

        private void HandleStepResult(IActionStep<TargetResult> step, TargetResult result, ActionContext ctx)
        {
            switch (step)
            {
                case SelectCostStep:
                    ctx.Payment.Reserve(result.TargetIds);
                    if (!ctx.Payment.Validate())
                        throw new OperationCanceledException("支付组合校验失败");
                    break;
                case SelectTargetStep:
                    ctx.StepResults.Add(result);
                    break;
            }
        }

        private static CardModel FindCard(int cardId)
        {
            foreach (var card in CardManager.Instance.HandModels)
                if (card.CardId == cardId)
                    return card;
            return null;
        }

        private bool TryGetView(int cardId, out CardViewController view)
        {
            if (_handView != null && _handView.TryGetCardView(cardId, out view))
                return true;
            view = null;
            return false;
        }
        #endregion
    }
}
```

- [ ] **Step 5: Commit**

```bash
git add Assets/Scripts/Data/Card/CardDataSo.cs Assets/Scripts/Gameplay/Card/CardModel.cs Assets/Scripts/Gameplay/Card/Runtime/CardTargetSource.cs Assets/Scripts/Gameplay/Card/Runtime/CardPlayer.cs
git commit -m "Drive card play flow from CardEffectEntry: CardDataSo/CardModel drop target fields, CardTargetSource builds from (sourcePlayerId, TargetSpec, expander), CardPlayer resolves targets per entry after payment commit and enqueues payload-built GAs (random picks TargetCount distinct, smoke derives Cross-adjacent destination via CoreMove rng)"
```

---

### Task 7: 文档同步

**Files:**
- Modify: `Docs/architecture/target/target-system-architecture.md`
- Modify: `Docs/architecture/battle/card-effect-binding-architecture.md`
- Modify: `Docs/architecture/battle/effect-system-architecture.md`
- Modify: `Docs/README.md`

- [ ] **Step 1: target-system-architecture.md——契约同步**

按实际代码更新以下位置（文档只述当前状态，删过程性措辞）：
- 协议层清单（约 54 行）：`AreaShape` 移出 → 列入 `ITargetExpander`；
- TargetResolver 落地清单（约 56 行）：删除 `ExpandSelection`；
- 解析 L2 职责（约 276 行）：区域展开措辞改为"锚点扩展经注入的 ITargetExpander（AreaExpander → BoardGeometry.GetArea）"；
- 已落地清单（约 287 行）：`AreaShape（None / Grid2x2）` → `ITargetExpander / AreaExpander`；
- 点击处理（约 369 行）：`TargetResolver.ExpandSelection` → 注入的扩展器 + 输出 ⊆ ValidIds 校验；
- BoardGeometry 行（约 561 行）：`GetArea` 补 Cross。

- [ ] **Step 2: card-effect-binding-architecture.md——状态落地**

- frontmatter `status: draft` → `status: implemented`；`last_updated: 2026-09-12` 保持；
- 第 19 行 "**状态：** Draft（构思稿，待讨论确认后实施）" → "**状态：** 已落地"；
- §6 文件清单"操作"列删去（增删改已完成），表格改为现状文件清单；"Editor 接线步骤"保留（用户仍需手动完成资产侧配置）；
- 移除"（MVP 单条目，待……）"类过程性括注中已过时的部分（如无必要不动）。

- [ ] **Step 3: effect-system-architecture.md——GainBulletAction 引用替换**

- GA 清单表中 `GainBulletAction` 行 → `GainCardAction`（模板 × 数量；瞬态标记由模板数据驱动）；
- ChainRewardSystem 行（约 293 行）"入队 `GainBulletAction`" → "入队 `GainCardAction`（子弹模板）"。

- [ ] **Step 4: Docs/README.md 索引状态**

约 136 行 `battle/card-effect-binding-architecture.md`（status: draft）→ （status: implemented）。

- [ ] **Step 5: Commit**

```bash
git add Docs/
git commit -m "Sync architecture docs to implemented state: target-system contract now uses injected ITargetExpander, effect-binding doc marked implemented, effect-system references GainCardAction"
```

---

### Task 8: 编译验证

**Files:** 无

- [ ] **Step 1: Unity batchmode 编译**（仅当 Unity Editor 未运行时执行；正开着则跳过，由用户 Editor 内编译）

```bash
/Applications/Unity/Hub/Editor/6000.2.10f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -quit -projectPath /Users/touyijun/unity_proj/Cards \
  -logFile /tmp/cards_compile.log
grep -E "error CS|Scripts have compiler errors" /tmp/cards_compile.log
```

预期：无 `error CS` 输出（有则修复后重跑）。

- [ ] **Step 2: 全局 grep 确认无残留旧引用**

```bash
grep -rn "ExpandSelection\|GainBulletAction\|\.AreaShape" Assets/Scripts --include="*.cs"
```

预期：`GainBulletAction` 零结果；`ExpandSelection` 零结果；`.AreaShape` 仅出现在 NodeAreaPayload（`_areaShape` 字段）、AreaExpander、BoardGeometry（GetArea 内）。

---

## Editor 接线步骤（用户手动完成）

1. **新建负载资产**（建议目录 `Assets/Data/Effects/`，Create → Data/Effect/…）：
   - `DamagePayload`（盲击/急袭/子弹用；范围攻击时 AreaShape 填 Grid2x2）
   - `ScanPayload`（OverlayType 自选；AreaShape = Grid2x2）
   - `MoveCorePayload`（AreaShape = Cross）
   - `DrawCardPayload`（Count = 1）
   - `GainCardPayload`（Template = Bullet.asset；Count = 1）
2. **迁移卡牌目标数据 → Effects 条目**（字段移除前记录旧值；TestCard.asset 现值：TargetType=AnyCore、SelectionMode=Random、TargetCount=0）：
   - 盲击（TestCard）：Effects[0] = DamagePayload + TargetSpec（AnyNode / Random / 1）
   - Bullet.asset：勾选 **Is Transient**；Effects[0] = DamagePayload + TargetSpec（AnyNode / Targeted / 1）
3. `DefaultCardManagerConfig` 无需改动（InitialDeck / BulletCard 引用不变）。

## 验收标准（spec §8，用户 Editor 手动验证）

- [ ] 盲击：随机 1 节点 → DamageNodeAction（单节点数组）入队执行，摧毁节点，队列日志可见
- [ ] 扫视：选定锚点（点击经 AreaExpander 展开 Grid2x2）→ ScanNodeAction（4 节点）→ 叠层 + 核心总数
- [ ] 急袭：多选 2 节点 → 单个 DamageNodeAction（长度 2）队列条目，逐个摧毁
- [ ] 烟雾：选定己方核心 → MoveCoreAction（to 由 payload 的 Cross 派生：BoardGeometry + 非摧毁过滤 + 随机）
- [ ] 子弹：GainCardAction(Bullet 模板) → 手牌 +1，瞬态标记由 IsTransient 数据驱动
- [ ] Validate 失败路径：目标已摧毁 → 跳过 + 警告，后续 GA 继续（多节点卡全有或全无）
- [ ] Effects 为空的旧资产打出无效果入队，不报错
