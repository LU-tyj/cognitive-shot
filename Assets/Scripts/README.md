# C# 命名规范 · 速查表

> 精简版速查。完整规范见 [`Docs/architecture/csharp-naming-conventions.md`](../../Docs/architecture/csharp-naming-conventions.md)。
> **不要在此文件直接补充详细内容**——所有新增规则应写入完整规范文档，本文件只保留最高频查阅对照表。

## 标识符大小写速查

| 标识符类型 | 大小写 | 示例 |
|-----------|--------|------|
| 类名 | PascalCase | `PlayerController` |
| 接口名 | PascalCase + `I` 前缀 | `IDamageable` |
| 方法名 | PascalCase | `GetDirection()` |
| 公共字段 / 属性 | PascalCase | `MoveSpeed`, `MaxHealth` |
| 私有字段 | `_camelCase`（待定） | `_currentHealth` |
| 局部变量 | camelCase | `totalDamage` |
| 方法参数 | camelCase | `damage`, `isSpecialDamage` |
| 枚举类型 / 值 | PascalCase | `WeaponType.Knife` |
| 命名空间 | PascalCase | `MyApp.GameFlow` |
| 事件名 | PascalCase（动词短语） | `DoorOpened` |
| bool 变量 | camelCase + 动词前缀 | `isDead`, `hasDamage` |
| bool 方法 | PascalCase + 疑问式 | `IsGameOver()`, `HasStartedTurn()` |

## 类成员排列顺序

```
1. Fields           // 字段
2. Properties       // 属性
3. Events/Delegates // 事件/委托
4. MonoBehaviour    // Awake → Start → OnEnable → OnDisable → OnDestroy → Update ...
5. Public Methods   // 公共方法（高层在前）
6. Private Methods  // 私有方法（实现细节在后）
```

## 常见反例 → 正例

```csharp
// 1. 缩写 → 完整单词
int hp;                          // → int healthPoints;
int mvmtSpeed;                   // → int movementSpeed;

// 2. bool 缺动词 → 前缀 is/has
bool dead;                       // → bool isDead;

// 3. 名词用动词 → 名词命名
int getMovementSpeed;            // → int movementSpeed;

// 4. 类名与文件名不一致
// Player.cs 中写 class Hero {}  // → 必须一致

// 5. 一个文件多个 MonoBehaviour
// Enemy.cs 含 Enemy + Boss      // → 拆分为两个文件
```

## 关键原则

- **一个文件一个 MonoBehaviour**，文件名 = 类名
- **方法用小参数列表**，bool flag 应拆成两个独立方法
- **事件触发方法** `On` 前缀（`OnDoorOpened`），**订阅方法** `主语_动词`（`GameEvents_DoorOpened`）
- **`[Flags]` 枚举用复数**名词，普通枚举用单数
- **`[SerializeField]`** 优于 `public` 字段，封装更好
- **`var`** 仅在类型明显时使用（如 `new List<T>()`）
