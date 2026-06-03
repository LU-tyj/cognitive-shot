# 代码框架：回合流程原型

**项目：** Cognitive Shot
**目的：** 提供类结构、接口定义、数据流方向。**不包含实现代码**——你需要自己写逻辑体。

---

## 1. 文件结构

```
Assets/Scripts/_Gameplay/Battle/
├── Core/
│   ├── BattlefieldNode.cs        // 节点数据结构
│   ├── InfoState.cs              // 枚举：Unknown / Fuzzy / Clear
│   ├── Core.cs                   // 核心数据结构
│   ├── CardData.cs               // 卡牌数据（ScriptableObject）
│   ├── CardEffectType.cs         // 枚举：9 种效果类型
│   └── BehaviourPattern.cs       // 枚举：攻击型 / 侦察型 / 隐蔽型
│
├── Systems/
│   ├── BattlefieldManager.cs     // S2：管理 16 个节点
│   ├── CoreManager.cs            // S3：管理双方核心
│   ├── CardEffectEngine.cs       // S4：执行卡牌效果
│   ├── EnergySystem.cs           // S5：能量管理
│   ├── HandManager.cs            // S6：手牌管理
│   ├── EnemyAIController.cs      // S7：敌方决策
│   └── IntentDisplayer.cs       // S8：意图展示
│
├── TurnFSM/
│   ├── TurnFSM.cs                // 回合状态机（继承 BaseStateMachine）
│   ├── DrawState.cs              // 抽牌阶段
│   ├── IntentState.cs            // 意图展示阶段
│   ├── PlayState.cs              // 玩家出牌阶段
│   ├── ResolveState.cs           // 结算阶段
│   └── DecayState.cs             // 信息衰减阶段
│
└── BattleManager.cs              // 战斗入口，组装所有系统
```

## 2. 数据结构

### InfoState.cs

```csharp
// 节点信息状态
public enum InfoState
{
    Unknown,    // 不知道是否有核心
    Fuzzy,      // 知道可能有核心（概率性）
    Clear       // 精确知道核心数量与归属
}
```

### BattlefieldNode.cs

```csharp
// 战场节点。纯数据类，不继承 MonoBehaviour
[Serializable]
public class BattlefieldNode
{
    // --- 你需要实现的字段 ---
    public string NodeId;                    // "Zone_01" ~ "Zone_16"
    public InfoState InfoState;              // 当前信息状态
    public List<string> OccupantCoreIds;     // 该节点内的核心ID列表
    public List<string> EffectMarkers;       // 附着效果（如 "Decoy_2turns"）
    public List<string> ConnectedNodeIds;    // 相邻节点ID列表
    public bool IsExposed;

    // --- 你需要实现的方法 ---
    public bool HasCore();                   // 是否有真实核心
    public bool HasDecoy();                  // 是否有假核心
    public void AddEffect(string marker);
    public void RemoveEffect(string marker);
    public void ClearDestroyedEffects();
}
```

### Core.cs

```csharp
// 核心。纯数据类
[Serializable]
public class Core
{
    public string CoreId;
    public CoreOwner Owner;          // Player 或 Enemy
    public string CurrentNodeId;     // 当前所在节点
    public bool IsDestroyed;
}
```

### CardData.cs

```csharp
// 卡牌数据。ScriptableObject，在 Unity Editor 中创建资产文件
[CreateAssetMenu(menuName = "CognitiveShot/Card")]
public class CardData : ScriptableObject
{
    public string CardId;            // "scout_basic_01"
    public string CardName;          // "基础侦察"
    public CardSchool School;        // Scout / Bombard / Obscure
    public int Cost;                 // 1-3
    public CardRarity Rarity;        // Common / Uncommon / Rare
    public List<CardEffectDef> Effects;
}

[Serializable]
public class CardEffectDef
{
    public CardEffectType Type;      // 9 种效果类型之一
    public int Magnitude;            // 效果强度（如提升几级、伤害多少）
    public string TargetHint;        // "SingleNode" / "AreaNode" / "SelfCore"
}
```

### 枚举汇总

```csharp
public enum CardSchool      { Scout, Bombard, Obscure }
public enum CardRarity      { Common, Uncommon, Rare }
public enum CoreOwner       { Player, Enemy }
public enum BehaviourPattern { Aggressive, Scout, Stealthy }

public enum CardEffectType
{
    ScoutNode,      // 单节点 InfoState +1
    ScoutArea,      // 目标+相邻节点 InfoState +1
    AttackNode,     // 攻击单节点
    AttackArea,     // 攻击目标+相邻节点
    HideCore,       // 己方核心所在节点 InfoState -1
    MoveCore,       // 移动己方核心至相邻节点
    DecoyNode,      // 放置假核心
    SeverLink,      // 切断连接
    RevealIntent    // 提升敌方意图可见度
}
```

---

## 3. 系统类框架

### BattlefieldManager.cs（S2）

```csharp
// 管理 16 个节点的生命周期
public class BattlefieldManager
{
    // --- 你需要实现的字段 ---
    private Dictionary<string, BattlefieldNode> _nodes;  // NodeId -> Node
    private const int GRID_WIDTH = 4;
    private const int GRID_HEIGHT = 4;

    // --- 你需要实现的方法 ---
    public void Initialize();                                    // 创建 4x4 网格，建立邻接关系
    public BattlefieldNode GetNode(string nodeId);
    public List<BattlefieldNode> GetAllNodes();
    public List<BattlefieldNode> GetNeighbors(string nodeId);    // 获取相邻节点
    public void SetInfoState(string nodeId, InfoState state);
    public void DecayAllInfo();                                  // 所有非Unknown节点降1级
    public void SeverLink(string nodeA, string nodeB);           // 切断连接
    public void CreateLink(string nodeA, string nodeB);          // 建立连接
}
```

### CoreManager.cs（S3）

```csharp
// 管理双方核心的创建/移动/销毁
public class CoreManager
{
    // --- 你需要实现的字段 ---
    private List<Core> _playerCores;
    private List<Core> _enemyCores;
    private BattlefieldManager _battlefield;  // 依赖注入

    // --- 你需要实现的方法 ---
    public void Initialize(BattlefieldManager battlefield);      // 随机分配6个核心到不同节点
    public List<Core> GetPlayerCores();
    public List<Core> GetEnemyCores();
    public Core GetCore(string coreId);
    public void MoveCore(string coreId, string toNodeId);        // 移动核心（含挤出逻辑）
    public void DestroyCore(string coreId);                      // 摧毁核心，节点状态重置
    public bool AreAllEnemyCoresDestroyed();                     // 胜利判定
    public bool AreAllPlayerCoresDestroyed();                    // 失败判定
}
```

### EnergySystem.cs（S5）

```csharp
// 极简能量管理
public class EnergySystem
{
    // --- 你需要实现的字段 ---
    private int _currentEnergy;
    private const int MAX_ENERGY = 3;

    // --- 你需要实现的方法 ---
    public void ResetForTurn();                  // 回合开始补至3
    public bool CanAfford(int cost);
    public void Spend(int cost);
    public void ApplyAdrenaline(int reduction);  // 盲打命中：下张牌费用减免
    public int GetCurrentEnergy();
}
```

### HandManager.cs（S6）

```csharp
// 手牌管理
public class HandManager
{
    // --- 你需要实现的字段 ---
    private List<CardData> _hand;              // 当前手牌
    private List<CardData> _drawPile;          // 抽牌堆
    private List<CardData> _discardPile;       // 弃牌堆
    private const int MAX_HAND_SIZE = 5;

    // --- 你需要实现的方法 ---
    public void Initialize(List<CardData> startingDeck);
    public void DrawToFull();                  // 补至手牌上限
    public void PlayCard(CardData card);       // 从手牌移除，放入弃牌堆
    public void DiscardHand();                 // 回合结束弃掉所有手牌
    public List<CardData> GetHand();
    public void ShuffleDiscardIntoDraw();      // 抽牌堆空时洗入
}
```

### CardEffectEngine.cs（S4）

```csharp
// 卡牌效果执行引擎。这是最核心的系统——所有卡牌的逻辑都在这里。
public class CardEffectEngine
{
    // --- 依赖注入 ---
    private BattlefieldManager _battlefield;
    private CoreManager _coreManager;
    private EnergySystem _energy;
    private HandManager _hand;

    // --- 你需要实现的方法 ---
    public void Initialize(/* 4 个依赖 */);

    // 主入口：执行一张卡牌的所有效果
    public EffectResult ExecuteCard(CardData card, string targetNodeId);

    // 9 种效果各自的方法（你来实现逻辑体）
    private EffectResult DoScoutNode(string nodeId, int magnitude);
    private EffectResult DoScoutArea(string centerNodeId, int magnitude);
    private EffectResult DoAttackNode(string nodeId);
    private EffectResult DoAttackArea(string centerNodeId);
    private EffectResult DoHideCore(string nodeId);
    private EffectResult DoMoveCore(string coreId, string toNodeId);
    private EffectResult DoDecoyNode(string nodeId, int duration);
    private EffectResult DoSeverLink(string nodeA, string nodeB);
    private EffectResult DoRevealIntent();
}

// 效果执行结果
public class EffectResult
{
    public bool Success;
    public string Message;           // 给玩家的反馈文本
    public bool CoreDestroyed;       // 是否摧毁了核心
    public string DestroyedCoreId;
    public bool WasBlindShot;        // 是否盲打（用于肾上腺素判定）
}
```

### EnemyAIController.cs（S7）

```csharp
// 敌方 AI。MVP 只实现攻击型行为模式。
public class EnemyAIController
{
    // --- 你需要实现的字段 ---
    private BehaviourPattern _pattern;
    private BattlefieldManager _battlefield;
    private CoreManager _coreManager;

    // --- 你需要实现的方法 ---
    public void Initialize(BehaviourPattern pattern, /* 依赖 */);

    // 核心方法：决定本回合的 3 个行动（行动数 = 剩余核心数）
    public List<EnemyAction> DecideActions();

    // 根据行为模式分配行动权重
    private EnemyAction DecideSingleAction();
}

public class EnemyAction
{
    public CardEffectType ActionType;
    public string TargetNodeId;     // 目标节点
    public string Description;      // 意图展示文本："敌方将攻击 Zone_07"
}
```

### IntentDisplayer.cs（S8）

```csharp
// 敌方意图展示。MVP 完全可见。
public class IntentDisplayer
{
    // --- 你需要实现的方法 ---
    public string FormatIntent(List<EnemyAction> actions);   // "敌方将：攻击Zone_07、侦察Zone_03、遮蔽自身"
    public List<string> GetIntentAsList();                   // UI 可直接绑定的列表
}
```

---

## 4. 回合状态机

### TurnFSM.cs

```csharp
// 继承项目现有的 BaseStateMachine
public class TurnFSM : BaseStateMachine
{
    // --- 依赖注入 ---
    private BattlefieldManager _battlefield;
    private CoreManager _coreManager;
    private CardEffectEngine _effectEngine;
    private EnergySystem _energy;
    private HandManager _hand;
    private EnemyAIController _enemyAI;
    private IntentDisplayer _intentDisplay;

    // --- 你需要实现的方法 ---
    public void Initialize(/* 全部 7 个依赖 */);

    // 注册 5 个状态 + 转换条件（参考 CardView.RegisterTransitions 的模式）
    protected override void RegisterTransitions();

    // 入口
    public void StartBattle();
    public void EndBattle(bool playerWin);
}

public enum TurnPhase
{
    Draw,       // 抽牌
    Intent,     // 展示敌方意图
    Play,       // 玩家出牌
    Resolve,    // 结算
    Decay       // 信息衰减 → 下一回合
}
```

### 5 个状态类

```csharp
// DrawState.cs
// OnEnter: HandManager.DrawToFull(), EnergySystem.ResetForTurn()
// 自动转入 IntentState

// IntentState.cs
// OnEnter: EnemyAIController.DecideActions(), IntentDisplayer.FormatIntent()
// OnUpdate: 等待玩家确认（按任意键 / 点击"继续"按钮）
// 转入 PlayState

// PlayState.cs
// OnEnter: 等待玩家选择卡牌 + 目标节点
// OnUpdate: 玩家可以出多张牌，直到能量耗尽或主动结束
//   每出一张牌 → CardEffectEngine.ExecuteCard()
//   盲打击中 → EnergySystem.ApplyAdrenaline()
// 转入 ResolveState（玩家点击"结束出牌"或能量耗尽）

// ResolveState.cs
// OnEnter: 执行敌方行动（EnemyAction 列表逐一执行）
//   判定胜负：CoreManager.AreAllEnemyCoresDestroyed()
// 转入 DecayState 或 EndBattle

// DecayState.cs
// OnEnter: BattlefieldManager.DecayAllInfo()
//   清除过期效果（假核心到期等）
// 转入 DrawState（下一回合）
```

---

## 5. BattleManager.cs（入口）

```csharp
// 挂在场景 GameObject 上，组装所有系统
public class BattleManager : MonoBehaviour
{
    // --- 你需要实现的字段 ---
    [SerializeField] private List<CardData> _startingDeck;  // 初始12张牌

    private TurnFSM _turnFSM;
    private BattlefieldManager _battlefield;
    private CoreManager _coreManager;
    private CardEffectEngine _effectEngine;
    private EnergySystem _energy;
    private HandManager _hand;
    private EnemyAIController _enemyAI;
    private IntentDisplayer _intentDisplay;

    // --- 你需要实现的方法 ---
    void Awake()
    {
        // 1. 创建所有系统实例
        // 2. 依赖注入（构造函数或属性注入）
        // 3. 初始化 TurnFSM
        // 4. 调用 _turnFSM.StartBattle()
    }

    void Update()
    {
        _turnFSM.OnUpdate(Time.deltaTime);  // 驱动状态机
    }
}
```

---

## 6. 数据流图

```
玩家点击卡牌 + 选择目标节点
        │
        ▼
  CardEffectEngine.ExecuteCard(card, target)
        │
        ├──→ BattlefieldManager.SetInfoState()     (侦察效果)
        ├──→ CoreManager.DestroyCore()             (攻击命中)
        ├──→ CoreManager.MoveCore()                (位移效果)
        ├──→ EnergySystem.Spend()                  (消耗能量)
        ├──→ HandManager.PlayCard()                (消耗手牌)
        └──→ 返回 EffectResult                     (反馈文本)
                │
                ▼
          BattleManager 更新 UI / 日志
```

---

## 7. 关键技术决策（供你参考）

| 决定 | 选择 | 理由 |
|------|------|------|
| 系统间通信 | 直接方法调用（MVP） / EventBus（后续） | MVP 系统少，直接调用足够。后续解耦时引入 EventBus |
| CardData 存储 | ScriptableObject | 项目已有此模式，Unity 标准做法，方便在 Editor 中创建/修改卡牌 |
| 节点数据结构 | 纯 C# class（非 MonoBehaviour） | 16 个节点不需要 GameObject，逻辑层不依赖 Unity |
| 回合状态机 | 继承 BaseStateMachine | 复用项目已有的 FSM 框架，模式与 CardView 一致 |
| 依赖注入 | 构造函数注入 | 手动注入，不使用 DI 框架。每个系统在构造函数中声明依赖 |

---

## 8. 与现有代码的关系

| 现有代码 | 原型中的复用方式 |
|---------|----------------|
| `BaseStateMachine` | TurnFSM 直接继承，复用 `At()` / `Any()` 转换注册 |
| `IState` | DrawState 等 5 个状态实现此接口 |
| `FuncPredicate` | 转换条件使用（如 `_energy.GetCurrentEnergy() == 0` → 结束出牌） |
| `CardView` / `CardHandler` | **不复用**。原型阶段不需要 UI 交互，用命令行日志即可 |
| `BezierArrows` | **不复用**。选择目标节点通过命令行输入节点ID |
