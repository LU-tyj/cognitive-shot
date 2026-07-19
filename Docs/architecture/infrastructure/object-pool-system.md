# 泛型对象池系统规格文档

**项目：** Cognitive Shot
**版本：** v1.0
**状态：** Implemented
**最后更新：** 2026-06-15

---

## 1. 概述

`ObjectPool<T>` 是通用 Component 对象池，用于减少 `Instantiate` / `Destroy` 调用带来的 GC 分配和性能开销。与 EventBus、StateMachine 同级，放在 `Utils/` 下作为项目基础设施。

核心原则：
- 每 Prefab 一个池实例，构造函数注入配置
- 只管理 SetActive + 入队/出队，初始化与重置逻辑由调用者负责
- 纯 C# 类，不依赖 MonoBehaviour，不依赖场景挂载

---

## 2. API

### 2.1 构造函数

```csharp
public ObjectPool(T prefab, int defaultCapacity = 10, int maxSize = -1, Transform parent = null)
```

| 参数 | 说明 |
|------|------|
| `prefab` | 池化的 Prefab（T : Component） |
| `defaultCapacity` | 预实例化数量，构造函数中完成 |
| `maxSize` | 池最大容量，-1 = 无上限 |
| `parent` | 实例化的父节点，null = 场景根 |

### 2.2 方法

```csharp
public T Get()                    // 出池 + SetActive(true)；池空且未达上限时自动扩容；达上限返回 null
public void Release(T obj)        // SetActive(false) + 入池；池满则 Destroy；obj 为 null 时无操作
public int CountInactive { get; } // 池中未激活数量
public int CountActive { get; }   // 当前激活（在外）数量
```

### 2.3 使用示例

```csharp
// VFX 管理器
public class VfxManager : MonoBehaviour
{
    [SerializeField] private ParticleSystem _explosionPrefab;
    [SerializeField] private Transform _vfxParent;

    private ObjectPool<ParticleSystem> _pool;

    private void Awake()
    {
        _pool = new ObjectPool<ParticleSystem>(_explosionPrefab, defaultCapacity: 5, parent: _vfxParent);
    }

    public void PlayExplosionAt(Vector3 position)
    {
        var ps = _pool.Get();
        ps.transform.position = position;
        ps.Play();
        StartCoroutine(ReturnWhenDone(ps));
    }

    private IEnumerator ReturnWhenDone(ParticleSystem ps)
    {
        yield return new WaitForSeconds(ps.main.duration);
        _pool.Release(ps);
    }
}
```

---

## 3. 与 CardViewPool 的关系

`CardViewPool` 是 `ObjectPool<CardView>` 的薄封装，承担 CardView 专属的初始化/重置逻辑：

```csharp
public class CardViewPool
{
    private readonly ObjectPool<CardView> _pool;

    public CardView Get(CardModel model)
    {
        var view = _pool.Get();       // ObjectPool 只做 SetActive(true)
        view.Initialize(model);       // CardViewPool 做专属初始化
        return view;
    }

    public void Release(CardView view)
    {
        view.Reset();                 // CardViewPool 做专属重置
        _pool.Release(view);          // ObjectPool 只做 SetActive(false) + Enqueue
    }
}
```

**职责分离：**

| 层 | 职责 |
|----|------|
| `ObjectPool<T>` | SetActive 管理、入队/出队、扩容、上限控制 |
| `CardViewPool` | `Initialize(CardModel)` / `Reset()` 调用、持有 Pool 实例 |

---

## 4. 设计决策

| 决策 | 结论 | 理由 |
|------|------|------|
| 形态 | 纯 C# 实例类 | 每 Prefab 一个池，构造函数注入，持有者管理生命周期 |
| 约束 | `where T : Component` | 覆盖所有 Unity 对象用例，可安全调用 `gameObject.SetActive()`、`transform.SetParent()` |
| 接口 | 暂不需要 | 无多态需求，未来 Extract Interface 成本极低 |
| 扩容 | `Get()` 始终返回有效对象 | 池空时自动 Instantiate，不受 maxSize 限制 |
| 闲置上限 | `Release()` 池满则 Destroy | `maxSize` 只限制池中闲置对象数，不限制使用中的总数 |

---

## 5. 依赖关系

| 依赖方向 | 说明 |
|---------|------|
| 输入 <- | `UnityEngine.Object.Instantiate/Destroy` |
| 输出 -> | `CardViewPool`、未来的 `VfxPool`、`UIPool` 等 |
| 无依赖 | 不依赖任何项目脚本 |

---

## 6. 验收标准

- [ ] 构造函数预实例化 `min(defaultCapacity, maxSize)` 个对象，均为 SetActive(false)
- [ ] `Get()` 池空时自动 Instantiate 扩容，始终返回有效对象（不返回 null）
- [ ] `Release()` SetActive(false) 并入池；闲置数已达 maxSize 时直接 Destroy
- [ ] `Release(null)` 无操作（不抛异常）
- [ ] `maxSize = -1` 时无上限，永不 Destroy
- [ ] `CardViewPool` 原有 API 签名不变，内部组合 `ObjectPool<CardView>`
