# 实现顺序：回合流程原型

**项目：** Cognitive Shot
**目的：** 提供从零到可测试原型的逐步构建顺序。每一步只依赖前面已完成的内容。

---

## 实现总览

```
第1步  枚举 + 数据结构       (30min)    纯数据，无逻辑
第2步  BattlefieldManager    (30min)    创建16节点 + 邻接关系
第3步  CoreManager           (30min)    随机分配6核心
第4步  EnergySystem          (10min)    极简计数器
第5步  HandManager           (30min)    抽牌/弃牌/牌堆循环
第6步  CardEffectEngine      (90min)    9种效果执行逻辑 ★核心难点
第7步  EnemyAIController     (30min)    攻击型行为模式
第8步  IntentDisplayer        (10min)    格式化文本
第9步  TurnFSM + 5个状态      (60min)    回合驱动
第10步 BattleManager         (20min)    组装入口
第11步 命令行测试脚本          (30min)    模拟3-5回合
```

**总预估：约 6 小时**（取决于你对 Unity/C# 的熟悉程度）

---

## 第 1 步：枚举 + 数据结构

**目标：** 创建所有 `.cs` 文件的骨架，编译通过。

**文件列表：**
- `InfoState.cs`
- `CardEffectType.cs`
- `BehaviourPattern.cs`
- `CoreOwner.cs` / `CardSchool.cs` / `CardRarity.cs` / `TurnPhase.cs`
- `BattlefieldNode.cs`
- `Core.cs`
- `CardData.cs`（ScriptableObject）
- `CardEffectDef.cs`
- `EffectResult.cs`
- `EnemyAction.cs`

**验证：** Unity 编译无报错。在 Inspector 中能创建 CardData 资产。

---

## 第 2 步：BattlefieldManager

**目标：** 创建 4×4 = 16 个节点，建立邻接关系。

**关键逻辑：**
1. 生成 NodeId：行号+列号 → "Zone_01" ~ "Zone_16"
2. 建立连接：上/下/左/右（边界节点跳过不存在的方向）
3. 所有节点初始 InfoState = Unknown

**验证（F12 控制台或测试脚本）：**
```csharp
var bm = new BattlefieldManager();
bm.Initialize();
Debug.Log(bm.GetNode("Zone_06").ConnectedNodeIds);
// 应输出：["Zone_02", "Zone_05", "Zone_07", "Zone_10"]
// Zone_06 是第2行第2列（1-indexed），邻接4个方向
```

---

## 第 3 步：CoreManager

**目标：** 双方各 3 个核心，随机分配到不重复的 6 个节点。

**关键逻辑：**
1. 从 16 个节点中随机选 6 个（Fisher-Yates 洗牌取前 6 个）
2. 前 3 个给玩家，后 3 个给敌方
3. 每个核心 ID 格式：`"Player_1"`, `"Enemy_3"`
4. 将核心 ID 写入对应节点的 `OccupantCoreIds`

**验证：**
```csharp
cm.Initialize(bm);
foreach (var core in cm.GetPlayerCores())
    Debug.Log($"{core.CoreId} 在 {core.CurrentNodeId}");
// 3 个玩家的核心在 3 个不同节点
```

---

## 第 4 步：EnergySystem

**目标：** 每回合 3 点能量，用掉减，回合结束重置。

**验证：** 最简单——写几个 Assert 即可。
```csharp
es.ResetForTurn();              // → 3
es.Spend(2);                    // → 1
es.CanAfford(2);                // → false
es.CanAfford(1);                // → true
```

---

## 第 5 步：HandManager

**目标：** 12 张初始牌库，每回合抽至 5 张，用掉的牌进弃牌堆，牌库空时洗入。

**关键逻辑：**
1. `Initialize()`：创建 12 张牌的列表作为 `_drawPile`，洗牌
2. `DrawToFull()`：从 `_drawPile` 顶部抽牌，直到手牌 = 5 或牌库空
3. 牌库空时：`ShuffleDiscardIntoDraw()` 把弃牌堆洗入牌库
4. `PlayCard()`：从手牌移除，加入弃牌堆

**验证：**
```csharp
hm.Initialize(startingDeck);     // 12 张牌进牌库
hm.DrawToFull();                  // 手牌 = 5，牌库 = 7
hm.PlayCard(hand[0]);             // 手牌 = 4，弃牌堆 = 1
hm.DrawToFull();                  // 手牌 = 5，牌库 = 6
```

---

## 第 6 步：CardEffectEngine ★ 核心

**目标：** 接收一张卡牌 + 目标节点，执行所有效果，返回结果。

**这是整个原型最难的部分。建议按以下顺序逐个实现 9 种效果：**

| 顺序 | 效果 | 难度 | 说明 |
|------|------|------|------|
| 1 | `ScoutNode` | ★ | 改1个节点的 InfoState |
| 2 | `AttackNode` | ★★ | 命中判定 + 摧毁核心 + 肾上腺素/情报线索 |
| 3 | `HideCore` | ★ | 改 InfoState -1 |
| 4 | `MoveCore` | ★★ | 移动核心 + 挤出逻辑 |
| 5 | `ScoutArea` | ★★ | 获取邻接节点，逐一 ScountNode |
| 6 | `AttackArea` | ★★★ | 获取邻接节点，逐一 AttackNode |
| 7 | `DecoyNode` | ★★ | 添加 EffectMarker + 过期回合计数 |
| 8 | `SeverLink` | ★ | 操作连接列表 |
| 9 | `RevealIntent` | ★ | 设置标记位 |

**攻击命中的关键判定逻辑（你需要想清楚）：**
```
1. 获取目标节点
2. 如果节点是 Clear 且有敌方核心 → 100% 命中
3. 如果节点是 Fuzzy 且有敌方核心 → 70% 命中（Random.value < 0.7）
4. 如果节点有 Decoy → 摧毁 Decoy，未命中，情报污染+1
5. 如果节点是空节点 → 未命中，情报线索+1
6. 如果节点是 Unknown 且出牌方没有侦察过 → 盲打判定
```

**验证：** 逐效果测试，用一个固定战场状态来验证每种效果。
```csharp
// 测试 AttackNode
var result = engine.ExecuteCard(bombCard, "Zone_03");
Debug.Log(result.Message);  // "轰炸Zone_03！命中敌方核心 Enemy_2！肾上腺素爆发！"
```

---

## 第 7 步：EnemyAIController

**目标：** 每回合根据行为模式生成 N 个行动（N = 剩余核心数）。

**攻击型（MVP 只做这个）：**
```
3 个行动：
  60% 概率 → 攻击行动（AttackNode）
  20% 概率 → 侦察行动（ScoutNode）
  20% 概率 → 遮蔽行动（HideCore）

目标选择（简化版）：
  - 攻击/侦察：优先选 InfoState 最高的玩家核心节点
  - 如果所有节点都是 Unknown → 随机选
  - 遮蔽：选自己 InfoState 最低的非 Unknown 核心节点
```

**验证：** 调用 `DecideActions()` 10 次，统计行动类型分布是否接近 60/20/20。

---

## 第 8 步：IntentDisplayer

**目标：** 把 `List<EnemyAction>` 格式化为可读文本。

**验证：**
```csharp
var text = displayer.FormatIntent(actions);
// "敌方本回合将：攻击 Zone_07、侦察 Zone_03、隐藏核心"
```

---

## 第 9 步：TurnFSM + 5 个状态

**目标：** 驱动完整的回合循环。

**复用项目现有模式：**
```csharp
// 参考 CardView.RegisterTransitions() 的写法
protected override void RegisterTransitions()
{
    At(DrawState,    IntentState,  () => true);           // 抽完自动进意图
    At(IntentState,  PlayState,   () => _intentConfirmed); // 玩家确认
    At(PlayState,    ResolveState, () => _playerEndedTurn); // 玩家结束
    At(ResolveState, DecayState,  () => _resolveComplete);
    At(DecayState,   DrawState,   () => _decayComplete);   // 循环回抽牌
}
```

**每个状态的 OnEnter 做什么：** 见 `CODE_FRAMEWORK.md` 第4节。

---

## 第 10 步：BattleManager

**目标：** 组装所有系统，挂到场景 GameObject 上。

**关键：初始化顺序必须和依赖顺序一致：**
```
1. BattlefieldManager.Initialize()
2. CoreManager.Initialize(battlefield)
3. EnergySystem（无需初始化）
4. HandManager.Initialize(startingDeck)
5. CardEffectEngine.Initialize(battlefield, core, energy, hand)
6. EnemyAIController.Initialize(aggressive, battlefield, core)
7. IntentDisplayer（无需初始化）
8. TurnFSM.Initialize(以上全部)
9. TurnFSM.StartBattle()
```

---

## 第 11 步：命令行测试

**目标：** 不走 Unity UI，用 `Debug.Log` 模拟 3-5 回合。

**测试脚本思路：**
```csharp
// 挂在 BattleManager 所在 GameObject 上
void Start()
{
    // 初始化 BattleManager...
    
    // 模拟回合1：手动选择卡牌
    var hand = _hand.GetHand();
    _effectEngine.ExecuteCard(hand[0], "Zone_05");  // 侦察
    _effectEngine.ExecuteCard(hand[1], "Zone_07");  // 攻击
    // ... 能量耗尽
    
    // 推进到结算
    _turnFSM.TransitionTo(ResolveState);
    _turnFSM.TransitionTo(DecayState);
    
    // 打印战场状态
    PrintBattlefieldState();
    
    // 回合2：再测...
}
```

**验证清单：**
- [ ] 敌方能自动生成行动
- [ ] 玩家能打出侦察牌，节点 InfoState 变化
- [ ] 玩家能打出轰炸牌，命中/未命中逻辑正确
- [ ] 敌方行动结算正确（攻击玩家核心 / 侦察 / 遮蔽）
- [ ] 核心被摧毁后，数量正确减少
- [ ] 能量每回合重置
- [ ] 手牌每回合补至5张
- [ ] 信息衰减每回合执行
- [ ] 一方 3 核心全灭 → 战斗结束
- [ ] 5-10 回合内能分出胜负
