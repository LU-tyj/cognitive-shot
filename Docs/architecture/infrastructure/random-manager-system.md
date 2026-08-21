---
title: "RandomManager 随机数管理器架构"
status: implemented
last_updated: 2026-08-20
last_published: null
related:
  - event-bus-system.md
  - object-pool-system.md
  - ../card/card-manager-architecture.md
---

# RandomManager 随机数管理器架构

**项目：** Cognitive Shot
**版本：** v1.0
**状态：** Implemented
**最后更新：** 2026-08-20

---

## 1. 概述

RandomManager（`Assets/Scripts/Managers/RandomManager.cs`）是基础设施层的随机数服务，为每个随机消费方（子系统）维护一条**独立的伪随机序列**，实现"有限随机性"——与杀戮尖塔相同的 SL 重放模型：**同一主种子 + 同一操作序列 ⇒ 同一随机结果**，读档后可完整复现本局。

三个核心概念：

- **主种子 `MasterSeed`**：一次 Run 一个种子字符串，所有子系统序列均由它派生。
- **子系统序列（`RngSystem`）**：牌库洗牌、随机抽牌等各自独立成序列，互不串扰——某个子系统多消耗一次随机数，不影响其他子系统的结果。
- **消耗计数 `Count`**：每个子系统累计"已消耗随机数的次数"，随存档保存；读档时快进到相同位置，后续操作续接原序列。

**未设置种子时降级为纯随机**（`UnityEngine.Random`）：开发期无种子也能正常游玩，只是不可重放。

---

## 2. 实现思路

### 2.1 序列派生与惰性创建

```
MasterSeed ──┐
             ├─ GetDeterministicHashCode(MasterSeed + 枚举名) ──→ System.Random ──→ NextDouble() 序列
枚举名 ──────┘        （每子系统一个，首次使用时惰性创建并缓存）
```

- `SetSeed(string)` 设置 `MasterSeed` 并清空全部子系统缓存（开始新跑团时调用）。
- 子系统第一次消费随机数时（任意 `GetNext*`），以 `GetDeterministicHashCode(MasterSeed + 枚举名)` 作为 `System.Random` 构造种子，惰性创建并缓存（`_rngCache` 以枚举 int 值为数组 index）。
- ⚠️ **枚举名是派生键的一部分**：重命名枚举成员或调整成员顺序会改变历史序列（存档中的旧计数仍能快进，但序列内容已不同）。枚举成员只增不改。

### 2.2 计数与单次采样约定

- `Count` 语义 = 该子系统调用 `GetNext*` 的**总次数**。
- **所有 `GetNext*` 每次调用恰好消耗 1 个内部采样**（内部统一走 `System.Random.NextDouble()`）：
  - 整数由 `min + (int)(NextDouble() * (max - min))` 计算，**不使用** `Random.Next(min, max)`。
  - 原因：Unity 6 的 CoreCLR 实现中 `Random.Next(min,max)` 带拒绝采样（rejection sampling），单次调用消耗 1~2 个采样、次数不定；而读档快进按 `NextDouble()` 逐次对齐。两者混用会导致「存档 → 读档 → 快进」后序列与存档前不一致，SL 重放失效。统一单次采样后，快进即可精确对齐。

### 2.3 存档协议

存档只需两个数据（均由 RandomManager 提供）：

| 数据 | 存档时 | 恢复时 |
|---|---|---|
| 主种子 | `MasterSeed`（字符串） | `SetSeed(seed)` |
| 各子系统计数 | `GetAllCounts()`（int[]，以枚举 int 值为 index） | `SetAllCounts(counts)`（须先 SetSeed） |

`SetAllCounts` 对每个 `count > 0` 的子系统重建 `System.Random` 并 `NextDouble()` 快进 count 次，恢复后的序列位置与存档时逐位一致。

---

## 3. 算法

| 算法 | 说明 |
|---|---|
| 字符串哈希 | `GetDeterministicHashCode`：双路滚动哈希，两个 32 位累加器交替吸收相邻字符对（`num = ((num << 5) + num) ^ ch`），最终 `num + num2 * 1566083941`。同输入恒同输出、跨平台稳定，仅用于派生 `System.Random` 种子 |
| 序列生成 | `System.Random(hash)`，所有可重放消费统一经 `NextDouble()`（单次采样） |
| 整数映射 | `min + (int)(NextDouble() * (max - min))`，结果 [min, max)；对洗牌索引、卡池掷点等小范围场景均匀性足够 |
| 读档快进 | `NextDouble()` × count（依赖 §2.2 单次采样约定） |
| 洗牌 | Fisher-Yates（见 DeckManager），每次交换消费 1 次 `GetNextInt(CardShuffle, 0, i+1)` |

---

## 4. 公开接口

### 4.1 种子管理

| 成员 | 说明 |
|---|---|
| `MasterSeed` | 当前跑团主种子；空字符串 = 未初始化 |
| `HasSeed` | 是否已设种子（即是否处于可重放模式） |
| `SetSeed(string)` | 设置主种子并重置所有子系统缓存（新跑团时调用） |
| `GenerateSeed(length = 10)` | 生成随机种子字符串，字符集 0-9 + A-Z（排除易混淆的 I/O） |
| `GetDeterministicHashCode(string)` | 字符串 → 确定性 int 哈希（派生子系统序列种子用） |

### 4.2 可重放随机（绑定子系统序列）

未设种子时全部降级为 `UnityEngine.Random` 对应方法。

| 成员 | 说明 |
|---|---|
| `GetNextFloat(RngSystem)` | [0, 1) |
| `GetNextFloat(RngSystem, min, max)` | [min, max) |
| `GetNextInt(RngSystem, min, max)` | [min, max)，内部单次采样（§2.2） |

### 4.3 纯随机（不绑定种子，不可重放）

`GetPureFloat()` / `GetPureFloat(min, max)` / `GetPureInt(min, max)` — 直接转发 `UnityEngine.Random`，用于装饰性随机（特效抖动等）。

### 4.4 计数与存档

| 成员 | 说明 |
|---|---|
| `ResetAllCounts()` | 重置所有子系统计数为 0（保留种子） |
| `GetCount(RngSystem)` | 指定子系统当前消耗计数，未使用过返回 0 |
| `GetAllCounts()` | 所有子系统计数快照（int[]，enum int 值为 key，用于存档） |
| `SetAllCounts(int[])` | 从存档恢复计数（调用前需先 SetSeed），见 §2.3 |

---

## 5. 种子命名表（RngSystem）

| 枚举 | 说明 | 状态 |
|---|---|---|
| `CardShuffle` | 卡牌系统：牌库洗牌（InitBattle 回洗后 Fisher-Yates） | **使用中** |
| `CardDraw` | 卡牌系统：随机抽牌（当前抽牌为抽顶、无随机消耗；为未来"随机抽/随机弃"类卡牌效果预留） | 预留 |
| `_Count` | 哨兵值：枚举成员数量，**新成员必须加在它之前** | — |

命名规则：`系统域 + 随机操作`（Card 前缀 = 卡牌系统）。新增随机需求时，在 `_Count` 之前追加枚举成员并同步登记本文档。

---

## 6. 接入方式（CardManager 示例）

- **DeckManager 零依赖**：`Shuffle(Func<int,int> nextInt)`，随机源由 CardManager 以委托注入——纯 C# 牌库不依赖基础设施层。
- **CardManager 洗牌**：

  ```csharp
  _deck.Shuffle(max => RandomManager.Instance.GetNextInt(RngSystem.CardShuffle, 0, max));
  ```

  抽牌的随机性完全来自洗牌后的牌序（抽顶牌），`DrawCard` 本身不消耗随机数。
- **调试种子**：`CardManagerConfig.RngSeed` 非 0 且 Run 尚未设种子时，CardManager.Awake 注入 `SetSeed`；0 = 不设种子（降级纯随机）。正式种子由未来 Run 建立流程 `GenerateSeed()` + `SetSeed()` 并随存档保存。
- **场景放置**：RandomManager 为 `Singleton<RandomManager>`（DontDestroyOnLoad），须预放置于 Run 持久场景。

---

## 7. 使用约定

1. 需要"可重放"的随机（战斗机制、牌序、AI 决策）→ `GetNext*` + 专属 `RngSystem` 枚举。
2. 纯装饰、不可重放也无所谓的随机（特效抖动等）→ `GetPure*`。
3. 读档恢复顺序必须为 **`SetSeed` → `SetAllCounts`**（先设种子再快进）。
4. 一个随机需求只归属一个子系统序列，跨系统不共享枚举值。
5. 存档边界：Run 建立时保存 seed；任意存档点保存 `GetAllCounts()` 快照。

---

## 变更记录

| 日期 | 内容 |
|---|---|
| 2026-08-20 | 初稿：实现思路、算法、公开接口、存档协议；`GetNextInt` 统一单次采样（读档快进对齐，§2.2）；RngSystem 增加 `CardShuffle`/`CardDraw`；CardManager/DeckManager 接入 |
