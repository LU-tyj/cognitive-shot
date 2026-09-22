---
title: "卡牌背包（CardBag）展示系统架构设计"
status: reviewing
last_updated: 2026-09-20
last_published: null
related:
  - card-ugui-view-design.md
  - card-manager-architecture.md
  - card-view-architecture.md
  - ../infrastructure/object-pool-system.md
  - ../infrastructure/event-bus-system.md
  - ../../gdd/systems/04-card-system.md
---

# 卡牌背包（CardBag）展示系统架构设计

**项目：** Cognitive Shot
**版本：** v1.0
**状态：** Reviewing（设计已确认，待实施）
**最后更新：** 2026-09-20

---

## 1. 概述

### 1.1 背景与目标

背包是覆盖在游戏画面上的全屏弹层，用于浏览卡牌：

1. 背景暗化遮罩，且**吃点击**（不允许与游戏中内容交互）
2. 按传入的 `List<CardModel>`（动态数据）展示，列数固定、行数随内容增长，滚轮浏览
3. 只做卡牌展示：不含战斗时加成、不含战斗时加入的瞬态卡；Run 中新增的卡牌自然包含在传入列表中

Bag 本身**不关心数据来源**：打开入口传入什么就展示什么。局内入口展示玩家 Run 拥有的全部卡牌；局外图鉴入口未来接入 CardDatabase（本次不实现）。

### 1.2 MVP 范围

**范围内：**

1. BagModel / BagView / BagController 三层（MVP 结构）
2. CardUIView（只读展示卡牌格）+ CardUIViewPool
3. CardManager 新增 `GetAllOwnedCards()` 查询；DeckManager 暴露牌库列表
4. CardModel 补充 `CardIcon` / `CardDescription` 透传属性
5. 外部按钮驱动的 `Open` / `Close`

**范围外（后续专项）：**

- 筛选 / 排序机制与筛选按钮
- 遗物（Run 级加成）展示（HeaderPanel 预留，见 §9）
- CardDatabase（图鉴数据源，见 §5.2）
- CardView.ApplyCardData 迁移到 CardModel 入口（见 §6.3）
- 卡牌格点击交互（详情查看）

### 1.3 设计决策记录

| # | 决策 | 依据 |
|---|------|------|
| 1 | MVP 三层：BagModel / BagView / BagController（Presenter 职责，命名与项目 MVC 惯例统一为 Controller） | 与 CardView+CardViewController、BattleFieldModel/View/Controller 先例一致 |
| 2 | Feature 内通信用直接 C# event（BagModel.CardsChanged），不新增 EventBus 事件 | BattleFieldModel.ScanAreaAdded 先例；EventBus 只承载跨系统终态事实 |
| 3 | 背包做成 **Prefab** 而非 AdditiveScene | 弹层开关频繁，场景加载/卸载过重；结构自带 Canvas 可在任意场景独立实例化；CardBagPanelScene 保留为隔离测试场景（CardUIScene 先例） |
| 4 | **数据源无关**：`Open(IReadOnlyList<CardModel>)` 由入口传入列表；局内 = CardManager.GetAllOwnedCards()，图鉴 = 未来 CardDatabase | 入口所在场景天然区分局内/局外；Bag 零数据源依赖、零分支，未来换数据源零改动 |
| 5 | 直接使用 CardModel，不包装结构体 | 展示绑定只读 model 属性；未来筛选直接读 BaseCost/Type；出现"每格数量聚合"需求时再引入 BagEntry |
| 6 | **CardModel 是唯一展示读取面**：UI 绑定只读 CardModel 属性，不绕过它直读 CardDataSo | 未来 Run 级变异效果（如商店改花色）只改 CardModel 实例字段，UI 零改动；与 Effects"每实例副本、资产只读"原则一致 |
| 7 | 全部卡牌查询放 CardManager（GetAllOwnedCards），BagModel 不订阅 CardZoneChangedEvent 自维护全集 | 区域状态所有权在 CardManager，Bag 只持有快照 |
| 8 | CardUIViewPool 复用泛型 ObjectPool\<CardUIView\> | Release 时 SetActive(false) 被 GridLayoutGroup 忽略，池化与网格布局天然兼容 |
| 9 | 关闭 = `BagController.Close()` 公开方法，由外部按钮调用 | 面板内不设关闭按钮；BagBackground 遮罩吃点击但不承担关闭 |

---

## 2. 场景结构

`CardBagPanelScene` 现有 GO 层级（CardBagCanvas 整树即未来 Prefab 内容）：

```
CardBagCanvas            Canvas(ScreenSpaceOverlay) + GraphicRaycaster + CanvasScaler
└── BagBackground        Image（全屏 1920×1080，黑 α≈0.39，raycastTarget=1）← 暗化遮罩，吃点击
    ├── HeaderPanel      Image（顶部条，遗物展示预留区，当前为空）
    └── ShowCardPanel    Image + ScrollRect（Vertical 滚动）
        ├── ViewPort     RectMask2D（滚动裁剪）
        │   └── Content  ContentSizeFitter + GridLayoutGroup（2 列，cell 100×100）
        └── Scrollbar    Scrollbar → Sliding Area → Handle
```

- **遮罩吃点击**：BagBackground 是全屏 Image（raycastTarget=1），位于 ScreenSpaceOverlay Canvas 顶层，拦截全部指针事件，游戏内容不可交互
- **打开/关闭只切换视觉根**：BagController 挂在 CardBagCanvas（自身保持激活），Open/Close 只切换 BagBackground 子树（见 §3.4）

---

## 3. 组件划分

全部新增类位于 `Gameplay.Card.Bag` 命名空间（`Assets/Scripts/Gameplay/Card/Bag/`）。

### 3.1 类总览

| 类 | 类型 | 挂载位置 | 职责 |
|---|------|---------|------|
| BagModel | 纯 C# | — | 持有展示列表快照，广播 CardsChanged；零依赖 |
| BagView | MonoBehaviour | ShowCardPanel | 池化 + 网格展示原语；不读游戏状态、不订阅事件 |
| BagController | MonoBehaviour | CardBagCanvas | Open/Close 入口；订阅 Model 事件驱动 View；视觉根切换 |
| CardUIView | MonoBehaviour | 卡牌格 Prefab | 卡牌格视觉绑定（只读 CardModel）；无输入 |
| CardUIViewPool | 纯 C# | — | ObjectPool\<CardUIView\> 薄封装（CardViewPool 同款） |

### 3.2 BagModel

```csharp
public class BagModel
{
    /// <summary>当前展示列表（SetCards 时防御性拷贝的快照）。</summary>
    public IReadOnlyList<CardModel> Cards { get; private set; } = Array.Empty<CardModel>();

    /// <summary>展示列表变更（打开 / 未来筛选重算）。</summary>
    public event Action CardsChanged;

    public void SetCards(IReadOnlyList<CardModel> cards)
    {
        if (cards == null)
        {
            Debug.LogError("[BagModel] SetCards 收到 null");
            return;
        }

        Cards = new List<CardModel>(cards);
        CardsChanged?.Invoke();
    }
}
```

- 零依赖：不引用 CardManager / CardDatabase，数据由入口传入
- 未来筛选/排序落地时，全量集合与筛选条件也保存在这里，重算后调 SetCards（见 §9）

### 3.3 BagView

```csharp
public class BagView : MonoBehaviour
{
    [SerializeField] private ScrollRect _scrollRect;
    [SerializeField] private RectTransform _content;
    [SerializeField] private GridLayoutGroup _grid;
    [SerializeField] private CardUIView _cardPrefab;

    private CardUIViewPool _pool;
    private readonly List<CardUIView> _activeViews = new();

    /// <summary>按传入列表重建网格：回收多余格 → 复用/新取逐格绑定 → 同帧重建布局 → 滚动归顶。</summary>
    public void ShowCards(IReadOnlyList<CardModel> cards)
    {
        // 1. 回收多余：超出 cards.Count 的 activeViews 归还池
        // 2. 逐格：已激活的复用，不足的 _pool.Get(cards[i])
        // 3. LayoutRebuilder.ForceRebuildLayoutImmediate(_content)
        //    —— GridLayoutGroup + ContentSizeFitter 同帧生效，ScrollRect 立即获得新滚动范围
        // 4. _scrollRect.verticalNormalizedPosition = 1（归位顶部）
    }

    /// <summary>全部卡牌格归还池。</summary>
    public void Clear();
}
```

- 池生命周期：`Clear()` 归还全部；下次 `ShowCards` 重新分配（快照已更新，不复用上次绑定）
- 不处理输入、不读任何游戏状态、不订阅任何事件——所有行为由 BagController 驱动

### 3.4 BagController

```csharp
public class BagController : MonoBehaviour
{
    [SerializeField] private BagView _view;
    [SerializeField] private GameObject _visualRoot;   // BagBackground

    private BagModel _model;

    /// <summary>打开背包：激活视觉根 → 写入快照 → （CardsChanged）→ 视图重建。</summary>
    public void Open(IReadOnlyList<CardModel> cards)
    {
        _visualRoot.SetActive(true);
        _model.SetCards(cards);
    }

    /// <summary>关闭背包：回收卡牌格 → 隐藏视觉根。由外部按钮调用。</summary>
    public void Close()
    {
        _view.Clear();
        _visualRoot.SetActive(false);
    }
}
```

- Awake：创建 BagModel 并订阅 `CardsChanged → _view.ShowCards(_model.Cards)`；OnDestroy 退订
- **视觉根拆分**：Controller 挂在 CardBagCanvas，该节点保持激活；Open/Close 只切换 `_visualRoot`（BagBackground 子树）。若直接 SetActive 挂载节点自身，关闭后 Controller 被禁用，外部按钮将无法再次调用 Open
- **不判断数据来源**：局内/局外的区分在调用方（入口所在场景天然决定），Controller 接收什么展示什么

### 3.5 CardUIView / CardUIViewPool

```csharp
/// <summary>卡牌格视觉绑定。无输入处理（不实现 IPointer*、无 FSM、无嵌套 Canvas）。</summary>
public class CardUIView : MonoBehaviour
{
    // 元素引用集合与 CardView 相同：frame / artImage / nameText / costPanel /
    // costGems / descText / tagText / suitGems
    public void ApplyCardData(CardModel model);
}
```

- 绑定逻辑拷贝 `CardView.ApplyCardData`，入口从 `CardDataSo` 改为 `CardModel`（见 §6）
- 不复制动态特效（glow 脉冲、选中描边、tween 动画）；稀有度/花色静态配色照抄
- 根 Image raycastTarget=1 即可：不影响 ScrollRect 拖拽（事件冒泡），且作为格的命中面

```csharp
public class CardUIViewPool
{
    // ObjectPool<CardUIView> 薄封装（CardViewPool 同款）
    public CardUIView Get(CardModel model);   // 取格 + ApplyCardData
    public void Release(CardUIView view);     // 归还（SetActive(false)）
}
```

- CardUIView 无交互状态，Get 时 ApplyCardData 全量覆盖，不需要 Reset

### 3.6 现有类增量

**CardManager**（`Assets/Scripts/Managers/CardManager.cs`）：

```csharp
/// <summary>玩家 Run 拥有的全部非瞬态卡牌：牌库（堆底→堆顶）+ 手牌 + 弃牌区 + 已打出区。</summary>
public List<CardModel> GetAllOwnedCards()
{
    var result = new List<CardModel>();
    // _deck.Cards + _hand + _discard + _played 顺序拼接，跳过 _transientCardIds（子弹等瞬态卡）
    return result;
}
```

**DeckManager**：暴露 `public IReadOnlyList<CardModel> Cards => _cards;`

**CardModel**：补充两个透传属性，使 UI 绑定全程不触碰 CardDataSo（§6）：

```csharp
public Sprite CardIcon => _data.CardIcon;
public string CardDescription => _data.CardDescription;
```

---

## 4. 数据流

### 4.1 打开

```
外部入口（局内按钮，或未来图鉴入口）
  → 入口拉取列表：CardManager.GetAllOwnedCards() ／ 未来 CardDatabase 查询
  → BagController.Open(list)
      → _visualRoot.SetActive(true)        （遮罩 + 面板出现，遮罩吃点击）
      → BagModel.SetCards(list)            （防御性拷贝快照）
      → CardsChanged 事件
      → BagView.ShowCards(model.Cards)
          → 回收多余格 / 复用或新取格 + ApplyCardData
          → ForceRebuildLayoutImmediate   （ContentSizeFitter 撑高 Content）
          → verticalNormalizedPosition = 1（滚动归顶）
```

### 4.2 关闭

```
外部按钮 → BagController.Close()
  → BagView.Clear()          （全部格归还池）
  → _visualRoot.SetActive(false)
```

### 4.3 刷新

MVP 阶段背包打开期间数据不变更，无刷新路径。未来若需打开期间刷新（如战斗中背包常驻），由数据源系统发事件，入口调用方重新拉列表再 `Open(list)` 或新增 `Refresh()`；Bag 架构不变。

---

## 5. 数据源

### 5.1 局内（MVP 实现）

入口 = 局内 UI 按钮（测试阶段为 CardBagPanelScene 中的外部按钮）：

```csharp
bagController.Open(CardManager.Instance.GetAllOwnedCards());
```

展示内容 = Run 拥有全部非瞬态卡牌（Run 中新增卡牌自然包含），瞬态卡（子弹）过滤。

### 5.2 局外图鉴（本次不实现）

入口 = 未来局外界面的图鉴按钮，数据源 = 未来 **CardDatabase**（卡池目录：全部 CardDataSo 模板注册表，见 card-manager-architecture.md §11）。落地时仅需在该入口写 CardDatabase 查询并 `Open(list)`，Bag 零改动。

图鉴实例的 `CardId` 为默认值 0（CardId 为 internal set，仅 CardManager 可赋值）：MVP 无交互、池以 model 引用为 key，无影响；未来做点击交互前需确定图鉴实例的标识方案。

---

## 6. CardModel 展示读取面与变异效果

### 6.1 现状

CardModel 的展示属性（CardName / BaseCost / Type / Suits / Rarity / Cost / CostGemOrder）目前全部委托 `_data`。`CostData` 是引用类型但字段全私有只读（对外不可变），引用共享当前安全。

### 6.2 规则

**UI 绑定只读 CardModel 属性面，不绕过它直读 CardDataSo。** CardModel 内部是委托资产还是实例字段，UI 不关心。本规则与 Effects"每实例副本、资产只读"的既有原则一致（Run 升级不得改资产字段）。

### 6.3 变异效果迁移路径

Run 级变异效果（如商店商品改变卡牌花色）落地时：

1. 被变异属性（如 `Suits`）从 `=> _data.Suits` 改为**实例字段**，构造时从 `_data` 初始化
2. 引用类型字段（如 `CostData`）构造时 **Clone** 后再变异——防止写入共享资产，与 Effects 克隆同一先例
3. UI 层零改动（BagView / CardUIView 已按读取面绑定）

**一致性待办**：战斗卡牌的 `CardView.ApplyCardData(CardDataSo)` 在变异效果落地时与 CardUIView 统一迁移到 CardModel 入口；此前保持不变（战斗卡牌尚无变异来源）。

---

## 7. 池化与网格

- `ObjectPool<T>`：Get 时 SetActive(true) 并自动扩容；Release 时 SetActive(false)，池满超限则 Destroy
- GridLayoutGroup 只排**活跃**子物体：池化归还的格（SetActive(false)）天然被布局忽略，无需额外处理
- Content 布局链：GridLayoutGroup（排列）→ ContentSizeFitter VerticalFit=PreferredSize（按行数撑高 Content）→ ScrollRect（滚轮浏览）；ShowCards 末尾 ForceRebuildLayoutImmediate 保证同帧滚动范围正确

---

## 8. Editor 接线步骤

> 代码不直接编辑场景文件；以下步骤由人工在 Editor 完成。

1. **面板 Prefab**：把 CardBagCanvas 整棵结构做成 Prefab（如 `Assets/Prefabs/CardBagPanel.prefab`）；CardBagPanelScene 保留为隔离测试场景，放一个 Prefab 实例
2. **ScrollRect 接线**：ShowCardPanel 的 ScrollRect —— Viewport → ViewPort，Vertical Scrollbar → Scrollbar（场景中当前均未接线）
3. **Content 配置**：ContentSizeFitter VerticalFit = PreferredSize；anchor/pivot 改顶部对齐（anchorMin(0.5,1)、anchorMax(0.5,1)、pivot(0.5,1)），否则内容从中心向两侧撑且初始滚动位置不在顶部
4. **网格配置**：GridLayoutGroup Constraint = FixedColumnCount，ConstraintCount = 目标列数，CellSize/Spacing 按卡牌格尺寸
5. **卡牌格 Prefab**：拷贝战斗卡牌的视觉子结构（去掉交互组件：CardViewController、FSM、嵌套 Canvas），挂 CardUIView，赋给 BagView 的 _cardPrefab
6. **脚本挂载**：BagController → CardBagCanvas，BagView → ShowCardPanel；BagController 的 _view / _visualRoot（BagBackground）序列化引用
7. **测试数据**：CardBagPanelScene 放一个 CardManager 实例并配 CardManagerConfig（CardUIScene / BattleScene 已有先例）
8. **外部按钮**：测试场景加一个按钮，onClick 调 `Open(CardManager.Instance.GetAllOwnedCards())` 与 `Close()`

---

## 9. 未来扩展点

| 扩展 | 落地方式 | Bag 改动 |
|------|---------|---------|
| 筛选 / 排序（费用、分类、正倒序） | BagModel 增持"全量集合 + 筛选/排序条件"，重算展示列表后 SetCards；筛选按钮 UI 扩展 BagController | 零（ShowCards 接收任意序列表） |
| 遗物（Run 级加成）展示 | HeaderPanel 预留区接入遗物系统 | 局部 |
| 卡牌格点击（详情查看） | CardUIView 加 IPointerClickHandler；同时确定图鉴实例标识方案（§5.2） | 局部 |
| CardDatabase（图鉴） | 图鉴入口写 CardDatabase 查询后 Open | 零 |
| 战斗中打开且需实时刷新 | 入口调用方订阅数据源事件重新 Open / 新增 Refresh | 零（新增一条驱动路径） |

---

## 10. 文件清单

**新增：**

- `Assets/Scripts/Gameplay/Card/Bag/BagModel.cs`
- `Assets/Scripts/Gameplay/Card/Bag/BagView.cs`
- `Assets/Scripts/Gameplay/Card/Bag/BagController.cs`
- `Assets/Scripts/Gameplay/Card/Bag/CardUIView.cs`
- `Assets/Scripts/Gameplay/Card/Bag/CardUIViewPool.cs`

**修改：**

- `Assets/Scripts/Managers/CardManager.cs` — GetAllOwnedCards()
- `Assets/Scripts/Gameplay/Card/Zones/DeckManager.cs` — 暴露 Cards
- `Assets/Scripts/Gameplay/Card/CardModel.cs` — CardIcon / CardDescription 透传

**Editor 人工产物：**

- `Assets/Prefabs/CardBagPanel.prefab` — 面板（自 CardBagPanelScene 结构生成）
- 卡牌格 Prefab（名称自定）— 挂 CardUIView
