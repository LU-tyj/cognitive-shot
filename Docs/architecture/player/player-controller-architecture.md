---
title: PlayerController 玩家实体架构（属性 / Buff 持有与初始化分层）
status: implemented
last_updated: 2026-10-06
last_published: null
related:
  - ../battle/buff-system-architecture.md
  - ../card/card-manager-architecture.md
  - ../enemy/enemy-ai-system-architecture.md
  - ../turn/turn-system-architecture.md
  - ../infrastructure/event-bus-system.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/05-combat-system.md
  - ../../gdd/systems/06-roguelike-map-system.md
  - ../../gdd/systems/07-economy-growth-system.md
---

# PlayerController 玩家实体架构（属性 / Buff 持有与初始化分层）

**项目：** Cognitive Shot

---

## 1. 概述

### 1.1 定位与边界

PlayerController 是**玩家实体锚点**（MonoBehaviour，挂 PlayerGO）：对标 `EnemyController`（挂 Enemy GO、持有 EnemyAIRuntime + BuffContainer），玩家侧需要同等的实体载体——敌人侧有实体对象，玩家侧不应只有编排器里的私有字段。

边界依据是 GDD §7.1 的资源分层：**战斗内资源**（手牌/牌库、核心、子弹、余烬）每场战斗公平重置，**Run 层资源**（HP、金币、卡牌、遗物）跨战斗持久。PlayerController 承载玩家实体状态，卡牌资源不在此列（§2.4）。

分工一句话：**PlayerController 管玩家实体状态（属性 + Buff），CardManager 管卡牌资源，BattleManager 管编排。**

| 边界 | 内容 |
|------|------|
| 持有 | `BuffContainer`（战斗交互状态，字段持有）+ 未来 Run 级属性（HP / 金币，GDD §7.1） |
| 不持有 | 卡牌（CardManager 唯一所有者，Run 级单例，§2.4）；战场数据（BattleFieldModel）；回合编排（TurnSystem / ActionQueue） |
| 对标 | `EnemyController`（敌方实体锚点：MonoBehaviour 持 plain-C# 运行时 + 容器）——两侧同构 |
| 引用关系 | BattleManager 持有 PlayerController 引用：编排者只触发，实体自初始化（§3.1） |
| 生命周期 | Run 级实体；战斗级状态（Battle 域 buff）按场清理，Run 级状态（属性、Run 域 buff）随 Run 持久（§2.3） |
| 场景形态 | 挂 PlayerGO（BattleScene 内新建，Editor 手动接线）；不以 SceneSingleton 形态存在——由 BattleManager 组合根查找 |

### 1.2 组件总览

| 类型 | 名称 | 输入 | 输出 | 作用 |
|------|------|------|------|------|
| 实体锚点 | `PlayerController` | `localPlayerId` | — | 挂 PlayerGO：持有 BuffContainer + 未来属性；初始化入口 `Initialize`（§2.1） |
| 载体容器 | `BuffContainer` | `playerId` | — | 玩家侧 buff 存储与查询（plain C#，字段持有，§2.2） |
| 资源管理器 | `CardManager` | — | — | Run 级卡牌资源：区域/牌库/回洗——**不归属 PlayerController**（§2.4） |
| 组合根 | `RunManager` | — | — | Run 级组合根（SceneSingleton）：构造持有 BuffManager——玩家容器注册目标 |
| 编排者 | `BattleManager` | — | — | 持 PlayerController 引用；Start 时触发 `Initialize`；EndBattle 经 BuffManager 清 Battle 域 |

### 1.3 初始化流程

```mermaid
flowchart TB
    subgraph ENTITY["实体层初始化（场景加载，一次性）"]
        BMS["BattleManager.Start<br/>LocalPlayerId 就绪（BattleFieldController）"]
        PCI["PlayerController.Initialize(localPlayerId)<br/>new BuffContainer → RunManager.BuffManager.RegisterContainer"]
        BMS -->|"FindFirstObjectByType + 调用"| PCI
    end

    subgraph BATTLE["战斗层初始化（每场战斗，链路保持现状）"]
        CI["CombatInitState → BattleManager.InitBattle()<br/>核心放置 + ProbabilityManager 重建"]
        CD["玩家部署核心 → CoresDeployedEvent"]
        CM["CardManager 订阅自初始化<br/>回洗 + 洗牌 + 抽 5"]
        CI --> CD --> CM
    end

    subgraph RUN["Run 层初始化（未来，肉鸽地图落地时）"]
        RD["Run 入口：初始牌组（GDD §4.6）→ CardManager"]
        RA["Run 入口：属性初始化（HP / 金币，GDD §7.1）→ PlayerController"]
    end
```

---

## 2. 运行时模型

### 2.1 PlayerController 类结构

```csharp
// Assets/Scripts/Gameplay/Player/PlayerController.cs
/// <summary>玩家实体锚点（挂 PlayerGO，对标 EnemyController 持有 EnemyAIRuntime 的模式）：
/// 持有战斗交互状态（BuffContainer）+ 未来 Run 级属性（GDD §7.1）；
/// 不持有卡牌资源（CardManager 唯一所有者，§2.4）。
/// 初始化由 BattleManager 触发——编排者只触发，实体自初始化。</summary>
public class PlayerController : MonoBehaviour
{
    private BuffContainer _buffContainer;

    /// <summary>BattleManager.Start 调用（LocalPlayerId 就绪后）。
    /// 容器键 = LocalPlayerId，Awake 阶段未知——创建与注册必须在 Initialize 内完成。</summary>
    public void Initialize(int localPlayerId)
    {
        _buffContainer = new BuffContainer(localPlayerId);
        if (RunManager.Instance == null)
            Debug.LogError("[PlayerController] 场景中未找到 RunManager，玩家 Buff 容器未注册");
        else
            RunManager.Instance.BuffManager.RegisterContainer(_buffContainer);
    }
}
```

玩家容器以 playerId 为键注册到 Run 级 BuffManager（RunManager 持有）后，一切查询（`GetBuffs` / `HasBuff`）仍经 BuffManager 按 playerId 进行——容器搬移不改变任何查询路径；玩家 Run 生命周期与容器对齐（跨战斗存活）。PlayerController 后续只新增 Run 级属性字段，无战斗逻辑方法。

### 2.2 容器归属与注册

与敌方侧同构：

| 侧 | 归属 | 注册时机 |
|----|------|---------|
| 玩家侧 | `PlayerController` 构造并持有（玩家实体锚点） | `Initialize(localPlayerId)`：BattleManager.Start 就绪 LocalPlayerId 时调用（容器键 = LocalPlayerId，Awake 阶段未知） |
| 敌方侧 | `EnemyController` 构造并持有（与 EnemyAIRuntime 同模式） | 首次意图阶段懒构建（`TryBuildRuntime` 守卫：首回合意图展示先于一切出牌，玩家授予敌方 buff 时容器必已存在） |

### 2.3 战斗级与 Run 级数据分层

PlayerController 是 Run 级实体，但其持有的数据跨两个作用域（GDD §7.1 分层）：

| 数据 | 作用域 | 清理 |
|------|--------|------|
| BuffContainer 内容（Battle 域 buff） | 战斗级 | EndBattle → `BuffManager.ClearScope(Battle)`（容器保留，仅内容清空） |
| BuffContainer 内容（Run 域 buff） | Run 级 | 随 Run 存活（战斗外添加路径：卡牌升级 / 遗物） |
| 属性（HP / 金币，未来） | Run 级 | 随 Run 存活，Run 结束释放 |

实体不提供战斗级清理方法：Battle 域 buff 的清理统一由 `BuffManager.ClearScope` 完成（buff 系统 §3.4），PlayerController 不在其上叠加清理逻辑。

### 2.4 为什么 PlayerController 不持有卡牌

牌组是 **Run 级资源**，不是玩家实体属性——GDD 与既有架构决策一致：

- **GDD §7.1**：卡牌列为 Run 层资源（跨战斗持久），且 v2.10 修订明确"牌库集合为 Run 级持久（跨战斗保留，卡牌获取/删除/升级影响牌库本身）"。
- **GDD §4.6**：初始牌组（15 张 8 种）Run 开始时构建一次，新卡从 Run 奖励引入——牌组随 Run 成长，不由实体字段承载。
- **已定架构（card-manager-architecture.md）**：CardManager 是 Run 级场景单例，牌库跨战斗持久，回洗时机在 InitBattle；跨场景访问统一 `CardManager.Instance`。
- **GDD §2 的"手牌：玩家持有、可打出的牌"**：该"持有"是交互归属（只有玩家有手牌，敌人没有牌），不是数据结构归属。

若 PlayerController 也"知道自己有什么卡牌"，即引入第二所有者：复制 CardManager 状态（双源不一致风险）或纯转发其 API（无行为收益的胶水）。效果需要查询牌库/手牌时，直接经 `CardManager.Instance`。

---

## 3. 初始化协议

### 3.1 三层初始化

**实体层（PlayerController 自身）**——场景加载时一次性：

```csharp
// BattleManager.Start
LocalPlayerId = controller.LocalPlayerId;
_playerController = FindFirstObjectByType<PlayerController>();
if (_playerController == null)
    Debug.LogError("[BattleManager] 场景中未找到 PlayerController，玩家 Buff 容器未注册");
else
    _playerController.Initialize(LocalPlayerId);   // 容器创建 + 注册在此完成
```

容器创建与注册是实体自身的初始化职责，编排者只负责触发（与敌方侧 EnemyController 懒构建同构）。

**战斗层（牌与战场）**——每场战斗，链路保持现状，与 PlayerController 无关：

1. `CombatInitState` → `BattleManager.InitBattle()`：核心放置 + ProbabilityManager 重建（GDD §5.1 CombatInit 阶段）
2. 玩家部署核心 → `OnCoresDeployed` 发布 `CoresDeployedEvent`
3. `CardManager` 订阅该事件**自初始化**：区域清场回洗 + 洗牌 + 抽 5（CardManager.cs `OnCoresDeployed` → `InitBattle`）

牌由 CardManager 自己初始化自己——"谁的数据谁初始化"，PlayerController 不介入牌的任何初始化。

**Run 层（未来）**——Run 开始时一次性，肉鸽地图系统（GDD §6）落地时由 Run 入口驱动：

- 初始牌组（GDD §4.6）构建进 CardManager（经 `AddCardToDeck`，CardDatabase 为未来数据源）
- 属性初始化（GDD §7.1：HP、金币）写入 PlayerController 属性字段
- GDD §6 目前只有地图拓扑与节点配比，尚无 Run 入口流程定义——本节为预留协议，MVP 不实现

### 3.2 初始化时序约束

| 约束 | 处理 |
|------|------|
| 容器键 = LocalPlayerId，Awake 阶段未知 | 创建与注册放在 `Initialize`（Start 阶段调用），不在 Awake |
| BuffManager 必须先于注册存在 | BuffManager 由 RunManager.Awake 构造（Run 级，SceneSingleton）；Initialize 在 BattleManager.Start 调用，天然有序 |
| 玩家侧容器先于一切出牌 | Start 注册，早于首回合；敌方侧由 EnemyController 首意图懒构建（§2.2） |

---

## 4. 与现有系统的接缝

| 位置 | 目标状态 |
|------|---------|
| `Assets/Scripts/Managers/BattleManager.cs` | 持有 `PlayerController` 引用；Start 就绪 LocalPlayerId 后查找并调用 `Initialize`（未找到时 LogError，战斗可继续但玩家 buff 不可用）；BuffManager 引用从 RunManager 获取并 `SetQueue` 注入队列 |
| `Assets/Scripts/Managers/RunManager.cs` | Run 级组合根（SceneSingleton）：构造持有 BuffManager；玩家容器经其注册——与玩家 Run 生命周期对齐 |
| `Assets/Scripts/Gameplay/Battle/Buff/BuffManager.cs` | 不变：注册表按 playerId 键，注册方从 BattleManager 换为 PlayerController，管理器无感知 |
| `Assets/Scripts/Gameplay/Battle/Buff/BuffContainer.cs` | 不变：plain C# 保持，不转为 MonoBehaviour |
| `Assets/Scripts/Gameplay/Enemy/EnemyAI/EnemyController.cs` | 不变：敌方侧先例，懒构建守卫保持 |
| `Assets/Scripts/Managers/CardManager.cs` / `CardPlayer.cs` | 不变：Run 级单例与 SceneSingleton 形态保持，不收入 PlayerController |
| 场景（BattleScene.unity） | PlayerGO 挂载 PlayerController（Editor 手动接线，不入代码） |

查询路径全部不变：`GetBuffs` / `HasBuff` 经 BuffManager 按 playerId 进行；卡牌查询经 `CardManager.Instance`。

---

## 5. MVP 边界与扩展路径

| 方向 | 落地方式 |
|------|---------|
| 属性系统（GDD §7.1） | HP / 金币为纯数值字段挂 PlayerController（Run 级）；遗物走 BuffManager Run 域 buff（`AddBuff(..., BuffScope.Run)`，buff 系统已预留战斗外添加路径）——遗物不另设实体字段 |
| Multi-Scene（Run 持久场景） | PlayerController 场景归属待定：属性 Run 级倾向持久场景；Battle 域 buff 由 BattleManager 按场清理、容器保留，与场景归属解耦。跨场景访问沿用 Instance 约定（同 CardManager） |
| 两侧同构泛化 | 容器键 playerId 已就绪；若出现"侧实体"需求，PlayerController 与 EnemyController 可泛化为同一侧实体基类（MVP 不做） |
| 卡牌集合查询 | 不提供：直经 `CardManager.Instance` |

---

## 6. 文件清单

| 文件 | 内容 |
|------|------|
| `Assets/Scripts/Gameplay/Player/PlayerController.cs` | 玩家实体锚点（§2.1，新增） |
| `Assets/Scripts/Managers/RunManager.cs` | Run 级组合根：持有 BuffManager（§4，新增） |
| `Assets/Scripts/Managers/BattleManager.cs` | 持有 PlayerController 引用；Start 触发 `Initialize`（§3.1，修改） |
| 场景 `Assets/Scenes/BattleScene.unity` | PlayerGO + PlayerController 挂载、RunManager GO（Editor 手动） |

---

## 7. 验收标准

- [ ] BattleScene 存在 PlayerGO（挂 PlayerController）与 RunManager GO（挂 RunManager，Editor 手动接线）
- [ ] BattleManager.Start 经 `Initialize(LocalPlayerId)` 完成玩家容器创建与注册（注册目标 = RunManager 持有的 BuffManager）；容器键 = LocalPlayerId
- [ ] 玩家容器查询（GetBuffs / HasBuff）行为与迁移前一致
- [ ] 敌方侧容器懒构建不受影响；两侧容器注册时序正确（玩家侧 Start、敌方侧首意图）
- [ ] EndBattle 后 Battle 域 buff 清除、容器与 Run 域 buff 保留（跨战斗成长）
- [ ] CardManager 初始化链路不受影响（CoresDeployedEvent → 回洗 + 抽 5）
- [ ] PlayerController 无卡牌 API：不复制、不转发 CardManager 状态
- [ ] 场景卸载 / 重载后玩家容器随 BuffManager.ClearAll 清空，无残留引用
