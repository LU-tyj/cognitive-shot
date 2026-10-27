---
title: EventBus 事件总线
status: implemented
last_updated: 2026-10-26
last_published: null
related: [../card/card-cost-buff-design.md]
---

# S17 EventBus 事件总线

## 2026-10-26 实现同步

CardPlayedEvent 已扩充 PlayerId、CardId、CardType、只读 UsedModifierSourceIds，内部 ProcessedBy 标记同次提交已处理的 BuffManager。BuffEventHandler 保留实际载荷，不能只转发事件枚举或用空样例假装成功出牌。

发布仍使用订阅快照。每个 binding 的有参/无参回调分别捕获并记录异常，继续发送，避免单个视图监听者异常打断已提交出牌的后续效果。它是事后事实通知，不承担支付事务回滚；跨系统的只读查询、显式服务注入和同步提交直接调用按当前 CardPlayer/CostSystem 契约执行，原“所有通信禁止直接调用”不适用于这些领域边界。

已用抛异常 CardPlayed 监听者复现并验证：支付和区域完成后，本卡效果仍入队且提交门控释放。引擎内 Console/UI 回调仍需 Unity 验收；见 [实施记录](../../plan/2026-10-26-card-modifier-implementation.md)。


**项目：** Cognitive Shot
**版本：** v1.0
**状态：** Implemented
**最后更新：** 2026-06-09

---

## 1. 概述

EventBus 是项目的基础通信层（L1），为所有上层系统提供**类型安全、零配置的发布-订阅机制**。系统间通过事件（`IEvent` 实现）解耦，发送方不知道谁在监听，订阅方不依赖发送方。

核心约束：**跨系统事后通知经过 EventBus**；查询、服务依赖和统一提交采用显式直接调用。

---

## 2. 架构

```
Events.cs (IEvent 标记接口)
    │
    ├─ EventBus<T>.cs         ← 泛型静态总线，每个事件类型独立实例
    │     └─ EventBinding<T>  ← 封装订阅回调（支持有参/无参两种）
    │
    ├─ PredefinedAssemblyUtil ← 启动时扫描用户程序集，发现所有 IEvent 实现
    │
    └─ EventBusUtil           ← 编排初始化 + Editor 退出时清理
```

**路由策略：泛型类型参数 `T` 即路由键**，无需运行时 Dictionary 查找。`EventBus<DamageEvent>` 和 `EventBus<DrawCardEvent>` 在 CLR 层面就是两个不同的静态类，各自持有独立的订阅者集合。

---

## 3. 文件职责

### 3.1 Events.cs — 事件契约

```csharp
namespace Utils.EventBus
{
    public interface IEvent { }
}
```

- `IEvent` 为空标记接口，为 `EventBus<T>` 提供 `where T : IEvent` 编译期约束
- 所有事件类型必须实现此接口
- **推荐使用 `struct` 定义事件**：栈分配、零 GC、IL2CPP 特化无装箱

使用示例：
```csharp
public struct DamageEvent : IEvent {
    public int targetNodeId;
    public int amount;
}
```

### 3.2 EventBus.cs — 泛型静态总线

```csharp
public static class EventBus<T> where T : IEvent
{
    static readonly HashSet<IEventBinding<T>> bindings = new();

    public static void Subscribe(EventBinding<T> binding)   => bindings.Add(binding);
    public static void Unsubscribe(EventBinding<T> binding) => bindings.Remove(binding);

    public static void Publish(T @event) {
        var snapshot = new HashSet<IEventBinding<T>>(bindings);
        foreach (var binding in snapshot) {
            if (bindings.Contains(binding)) {
                binding.OnEvent.Invoke(@event);
                binding.OnEventNoArgs.Invoke();
            }
        }
    }
}
```

- **快照 + 存活校验**：`Publish()` 先复制集合再遍历，回调内增删订阅不会触发 `Collection was modified` 异常
- **`Contains` 二次校验**：跳过在本次 Publish 中已被移除的回调
- `Clear()` 为 private static，仅由 `EventBusUtil` 在 Editor 退出 Play 时通过反射调用

### 3.3 EventBinding.cs — 订阅封装

```csharp
public class EventBinding<T> : IEventBinding<T> where T : IEvent
{
    public EventBinding(Action<T> onEvent) => this.onEvent = onEvent;
    public EventBinding(Action onEventNoArgs) => this.onEventNoArgs = onEventNoArgs;

    public void Add(Action<T> onEvent) => this.onEvent += onEvent;
    public void Remove(Action<T> onEvent) => this.onEvent -= onEvent;
    public void Add(Action onEvent) => onEventNoArgs += onEvent;
    public void Remove(Action onEvent) => onEventNoArgs -= onEvent;
}
```

- **显式接口实现**：`OnEvent` / `OnEventNoArgs` 属性仅通过 `IEventBinding<T>` 接口可见
- 外部代码只能 `Add`/`Remove`，无法用 `=` 覆盖整个委托链
- 支持有参（`Action<T>`）和无参（`Action`）两种回调，分别响应不同订阅需求

### 3.4 EventBusUtil.cs — 生命周期管理

```csharp
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
public static void Initialize()
{
    EventTypes = PredefinedAssemblyUtil.GetTypes(typeof(IEvent));
    EventBusTypes = InitializeAllBuses();  // MakeGenericType 闭合每个泛型
}
```

- **启动时**：扫描所有 `IEvent` 实现 → `MakeGenericType` 触发 CLR 泛型特化 → 总线就绪
- **Editor 退出 Play 时**：反射调用所有 `EventBus<T>.Clear()`，清空订阅防止残留

### 3.5 PredefinedAssemblyUtil.cs — 程序集扫描

仅扫描 4 个 Unity 用户程序集（`Assembly-CSharp` / `Assembly-CSharp-Editor` / 及其 firstpass 变体），过滤引擎与第三方包程序集。避免扫描 `AppDomain` 中数十个无关程序集的性能开销。

---

## 4. API 使用

### 定义事件
```csharp
public struct CardPlayedEvent : IEvent {
    public int cardId;
    public int targetNodeId;
}
```

### 订阅
```csharp
var binding = new EventBinding<CardPlayedEvent>(OnCardPlayed);
EventBus<CardPlayedEvent>.Subscribe(binding);

void OnCardPlayed(CardPlayedEvent e) {
    Debug.Log($"Card {e.cardId} → Node {e.targetNodeId}");
}
```

### 发布
```csharp
EventBus<CardPlayedEvent>.Publish(new CardPlayedEvent {
    cardId = 5,
    targetNodeId = 12
});
```

### 取消订阅
```csharp
EventBus<CardPlayedEvent>.Unsubscribe(binding);
```

---

## 5. 依赖关系

| 方向 | 系统 | 说明 |
|------|------|------|
| 被依赖 ← | S1-S16 全部系统 | 跨系统通信的唯一通道 |
| 依赖 → | 无 | L1 基础层，零依赖 |

---

## 6. 边界条件

| 场景 | 行为 |
|------|------|
| 无订阅者时 Publish | 快照为空，foreach 不执行，无异常 |
| 回调内 Subscribe | 操作原始 bindings，不影响正在遍历的快照 |
| 回调内 Unsubscribe | `Contains` 校验失败，跳过该回调 |
| 回调内 Publish 同事件 | 递归调用各自独立快照，不互相干扰 |
| 运行时新增 `IEvent` 类型 | `MakeGenericType` 在启动时一次性完成，运行时新增需手动调用 |
| IL2CPP 构建 | struct 事件零装箱，泛型特化由 IL2CPP 生成独立代码路径 |

---

## 7. 验收标准

- [x] 5 个源文件位于 `Assets/Scripts/Utils/EventBus/`，命名空间 `Utils.EventBus`
- [x] `Subscribe` / `Unsubscribe` / `Publish` API 命名一致
- [x] 回调内增删订阅不导致集合修改异常
- [x] Editor 退出 Play Mode 时自动清空所有订阅
- [x] 启动时自动发现所有 `IEvent` 实现
- [x] 无 `UnityEngine.Object` 依赖（纯 C#），可脱离 Unity 测试
- [x] IL2CPP 兼容（无 JIT 反射，仅 AOT 安全的 `MakeGenericType`）

---

## 变更日志

| 日期 | 变更 | 原因 |
|------|------|------|
| 2026-06-09 | 初始实现，5 文件导入 + namespace + 命名规范化 | L1 基础通信层就绪 |
