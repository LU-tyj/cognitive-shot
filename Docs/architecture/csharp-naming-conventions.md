---
title: C# 命名与代码组织规范
status: draft
last_updated: 2026-08-19
related: [Assets/Scripts/README.md]
---

# C# 命名与代码组织规范

> 提炼自 Unity 官方《Write Cleaner Code That Scales》电子书（v6），
> 仅收录命名与代码组织类规则。团队协作、代码评审、TDD 等内容不在此列。

## 1. 标识符大小写规则

| 大小写 | 适用场景 | 示例 |
|--------|---------|------|
| **PascalCase**（首字母大写） | 类名、方法名、公共字段、枚举类型/值、命名空间、接口、属性 | `ExamplePlayerController`, `MaxHealthPoints` |
| **camelCase**（首字母小写） | 局部变量、方法参数 | `examplePlayerController`, `maxHealthPoints` |
| **snake_case** | C# 中不使用 | — |
| **kebab-case** | C# 中不使用（`-` 与减号冲突） | — |
| **匈牙利命名法** | Unity 开发中不推荐（`iCounter`, `strPlayerName`） | — |

```csharp
// 正例：PascalCase 用于类/方法/公共字段
public class PlayerController : MonoBehaviour
{
    public float MoveSpeed = 5f;
    public void SetTarget(Vector3 target) { }
}

// 正例：camelCase 用于局部变量和参数
public void InflictDamage(float damage, bool isSpecialDamage)
{
    int totalDamage = damage;
    if (isSpecialDamage)
    {
        totalDamage *= DamageMultiplier;
    }
}
```

## 2. 字段与变量命名细则

### 2.1 基本规则

- **使用名词**命名变量（变量代表事物或状态），除非是 bool 类型。
- **bool 类型前缀动词**：`isDead`, `isWalking`, `hasDamageMultiplier` —— 让布尔值读起来像一个可回答"是/否"的问题。
- **使用有意义的名字，不要缩写**（数学/循环变量除外）：
  - 单字母变量允许用在 `for` 循环和数学表达式中。
  - 快速原型阶段可用临时名，后续重构为有意义的名称。
- **每行只声明一个变量**。
- **避免冗余命名**：类名已提供上下文。如类名为 `Player`，成员变量用 `Score` 而非 `PlayerScore`。
- **避免笑话或双关语**：`infiniteMonkeys` 第一次看有趣，第十次看就是噪音。

```csharp
// 反例 → 正例
int d;                          // → int elapsedTimeInDays;
int hp;                         // → int healthPoints;
int mvmtSpeed;                  // → int movementSpeed;
int getMovementSpeed;           // → int movementSpeed;（名词，动词留给方法）
bool dead;                      // → bool isDead;
```

### 2.2 var 关键字

`var` 仅在类型明显时使用。类型不明显或涉及基础类型（非循环中）时应显式声明。

```csharp
// 正例：类型明显
var powerUps = new List<PowerUps>();
var dictionary = new Dictionary<string, List<GameObject>>();

// 反例：类型模糊
var powerUps = PowerUpManager.GetPowerUps();  // 返回类型不明确
```

### 2.3 访问修饰符

`private` 是默认访问级别，省略时编译器自动视为 `private`。无论省略还是显式写出，**保持全项目一致**即可。

```csharp
// 两种风格均可，但全项目必须统一：
private bool _isDead;      // 显式写出 private
bool _isDead;              // 省略默认 private
```

## 3. 枚举命名规则

- 枚举类型名和值均使用 **PascalCase**。
- 枚举名使用 **单数名词**（如 `WeaponType`, `FireMode`）。
- 标记了 `[Flags]` 的**位运算枚举例外**，使用**复数名词**（如 `AttackModes`）。
- 公共枚举可放在类外部使其全局可访问。

```csharp
// 正例：普通枚举用单数名词
public enum WeaponType
{
    Knife,
    Gun,
    RocketLauncher,
    BFG
}

// 正例：[Flags] 位运算枚举用复数名词
[Flags]
public enum AttackModes
{
    None = 0,           // 000000
    Melee = 1,          // 000001
    Ranged = 2,         // 000010
    Special = 4,        // 000100
    MeleeAndSpecial = Melee | Special  // 000101
}
```

## 4. 类与接口命名

- 类名使用 **PascalCase 名词**。
- **一个文件仅包含一个 MonoBehaviour**（允许有其他内部类，但 MonoBehaviour 只能有一个）。
- **源文件名必须与该 MonoBehaviour 类名一致**。
- 接口名以 **大写 `I` 为前缀**，后接描述功能的形容词。
- 扩展方法放在静态类中，以 `[被扩展类型]Extensions` 命名（如 `TransformExtensions`, `Vector3Extensions`）。

```csharp
// 正例：类名 = 文件名
public class PlayerController : MonoBehaviour { }

// 正例：接口以 I 开头
public interface IKillable
{
    void Kill();
}
public interface IDamageable<T>
{
    void Damage(T damageTaken);
}

// 正例：扩展方法类命名
public static class TransformExtensions
{
    public static void ResetTransformation(this Transform transform)
    {
        transform.position = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;
    }
}
```

## 5. 方法命名规则

- 方法名以**动词开头**（必要时添加上下文）：`GetDirection`, `FindTarget`, `SetInitialPosition`。
- 返回 **bool 的方法采用疑问式命名**：`IsGameOver()`, `HasStartedTurn()`。
- **参数使用 camelCase**，与局部变量规则相同。
- 减少参数数量；避免无节制的重载；如必须重载，确保每个签名参数数量不同。
- 避免副作用：方法只做其名称所描述的事。
- **不要用 bool 标志切换行为**：拆成两个不同名称的方法。

```csharp
// 正例：动词开头
public void SetInitialPosition(float x, float y, float z)
{
    transform.position = new Vector3(x, y, z);
}

// 正例：返回 bool 时提问式命名
public bool IsNewPosition(Vector3 currentPosition)
{
    return (transform.position == currentPosition);
}

// 反例 → 正例：不要用 flag 切换行为
float GetAngle(Vector3 target, bool inRadians);    // 反例
float GetAngleInDegrees(Vector3 target);            // 正例
float GetAngleInRadians(Vector3 target);            // 正例
```

## 6. 事件与事件处理命名

- 事件名使用**动词短语**，用现在分词/过去分词区分触发前后：
  - `OpeningDoor`（门将开之前）
  - `DoorOpened`（门已开之后）
- 推荐使用 `System.Action` 委托（0-16 个参数，返回 void）。
- **事件触发方法（发布者端）以 "On" 为前缀**：`OnOpeningDoor()`, `OnDoorOpened()`。
- **事件处理方法（订阅者端）以 "主语_动词" 命名**：`GameEvents_OpeningDoor()`, `GameEvents_DoorOpened()`。
- 仅在必要时创建自定义 `EventArgs`（继承 `System.EventArgs` 或自定义 struct）。

```csharp
// 正例：事件的完整命名模式
public event Action OpeningDoor;          // 事件：门将开
public event Action DoorOpened;           // 事件：门已开
public event Action<int> PointsScored;

public void OnDoorOpened()               // 触发方法：On + 事件名
{
    DoorOpened?.Invoke();
}

// 订阅者端
void GameEvents_DoorOpened()             // 处理方法：主语_动词
{
    // 响应门已开
}
```

## 7. 命名空间组织

- 命名空间使用 **PascalCase**，不使用特殊符号或下划线。
- 用 `.` 运算符划分子命名空间层级，按功能组织：`MyApplication.GameFlow`, `MyApplication.AI`, `MyApplication.UI`。
- 文件顶部添加 `using` 指令避免重复书写命名空间前缀。
- 当不同命名空间存在同名类时，使用完整前缀消除歧义。

```csharp
namespace Enemy
{
    public class Controller1 : MonoBehaviour { }
    public class Controller2 : MonoBehaviour { }
}

using Enemy;  // 之后可直接用 Controller1 / Controller2

// 同名冲突时使用完整限定
Player.Controller1  // Player 命名空间的版本
Enemy.Controller1   // Enemy 命名空间的版本
```

## 8. 类内部成员排列顺序

按以下顺序自上而下组织：

1. **Fields**（字段）
2. **Properties**（属性）
3. **Events / Delegates**（事件 / 委托）
4. **MonoBehaviour 生命周期方法**（Awake → Start → OnEnable → OnDisable → OnDestroy 等）
5. **Public Methods**（公共方法）
6. **Private Methods**（私有方法）

遵循**报纸隐喻**：高层方法在前（描述"做什么"），实现细节的底层方法在后（描述"怎么做"）。
依赖/相似的方法应放在一起。

```csharp
public class ExampleClass : MonoBehaviour
{
    // 1. Fields
    public float Speed = 12f;
    private float _currentHealth;

    // 2. Properties
    public float MaxHealth => _maxHealth;

    // 3. Events
    public event Action DoorOpened;

    // 4. MonoBehaviour 生命周期
    void Awake() { }
    void Start() { }
    void Update() { }

    // 5. Public Methods
    public void TakeDamage(float damage) { }

    // 6. Private Methods
    private void CalculateDamage() { }
}
```

## 9. 单一职责原则在文件粒度的体现

每个类、每个方法只负责一件事。当一个类混杂了多种职责时，应拆分为多个小类。
典型拆分方向：**数据 / 输入 / 逻辑 / 表现** 分离。

以 Pong 的 Paddle 为例，一个承担所有职责的 MonoBehaviour：

```
Paddle（反例：一个类做所有事）
  ├── 存储速度数据
  ├── 检测键盘输入
  ├── 移动 paddle
  └── 播放碰撞音效
```

应拆分为：

```
PaddleData      — 仅存储数据（可用 ScriptableObject）
PaddleInput     — 仅处理输入
PaddleMovement  — 仅处理移动
PaddleAudio     — 仅播放音效
PaddleLogic     — 串联上述类，协调逻辑
```

**判断何时拆分**：
- 类超过一屏幕高度（约 200-300 行）→ 考虑拆分
- 类的名称无法用一句话描述其职责 → 已有拆分必要
- 修改一个功能需要改动多个不相关的代码块 → 职责已混淆
- 无法单独测试某个行为 → 耦合过紧

**注意**：拆分后总行数可能增加，但每个类的可读性和可测试性都会提升。

---

## 10. 数据 ID 命名规则（字符串键）

适用于 `CardDataSo._cardId` 等**模板级字符串 ID**（内容数据的稳定键，非运行时实例 ID）。

- **格式**：字母前缀 + 递增数字——卡牌 `c1`、`c2`、`c3`……怪物 `m1`、遗物 `r1`。不补零（`c1` 而非 `c01`）
- **冻结**：创建即冻结——改名、改效果、重平衡都不换 ID，不重号。ID 是存档 / 本地化 / 埋点的稳定键
- **不编码元数据**：类型、稀有度、花色等易变属性属于字段，不属于 ID。禁止 `atk_c1`、`rare_c2` 这类编码
- **ID 来源**：与 `Docs/design-tables/game-design-tables.xlsx` 的 ID 列一致，新内容先在设计表登记 ID，再进代码

反例：`card_attack_red_01`（编码元数据）、`a1`（无类型前缀，与怪物/遗物 ID 无法区分）

---

## 团队待定项

以下条目在原书中标注为"团队可自行决定"，需团队开会敲定后回填进正文对应位置：

| # | 待定项 | 可选方案 | 原书倾向 |
|---|--------|---------|---------|
| 1 | **大括号风格** | Allman（大括号独占一行） vs K&R（大括号与语句同行） | Allman（Microsoft 指南默认） |
| 2 | **私有字段前缀** | `_camelCase`（下划线前缀） / `m_` 匈牙利前缀 / 无前缀（用 `this.` 区分） | `_camelCase`（示例代码采用） |
| 3 | **`var` 关键字** | 何时允许：仅类型明显时 / 一律显式类型 / 始终用 var | 类型明显时可用 |
| 4 | **访问修饰符** | 始终显式写出 `private` / 省略默认 `private` | 示例代码显式写出 |
| 5 | **缩进** | Tab / 2 空格 / 4 空格 | 4 空格（Microsoft 指南默认） |
| 6 | **`#region` 指令** | 使用 region 折叠代码 / 避免使用（类够小就不需要） | 避免（多数开发者视为代码异味） |
| 7 | **列对齐** | 对齐变量名以提升可读性 / 不对齐（维护成本高，且自动格式化工具可能破坏） | 不对齐（除非位运算/大量数据的 struct） |
| 8 | **事件委托类型** | `System.Action<T>` / `EventHandler` / `EventHandler<TEventArgs>` | `Action<T>`（多数情况够用） |
