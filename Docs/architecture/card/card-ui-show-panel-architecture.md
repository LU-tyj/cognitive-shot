---
title: "卡牌展示面板（CardUIShowPanel）架构设计"
status: implemented
last_updated: 2026-09-22
last_published: null
related:
  - card-ugui-view-design.md
  - card-manager-architecture.md
  - card-view-architecture.md
  - ../infrastructure/object-pool-system.md
  - ../infrastructure/event-bus-system.md
  - ../../gdd/systems/04-card-system.md
---

# 卡牌展示面板（CardUIShowPanel）架构设计

**项目：** Cognitive Shot

---

## 1. 概述

覆盖在游戏画面上的全屏弹层，用于浏览卡牌列表：

1. 背景暗化遮罩，且**吃点击**（不允许与游戏中内容交互）
2. 按传入的 `List<CardModel>`（动态数据）展示，列数固定、行数随内容增长，滚轮浏览
3. 只做卡牌展示：不含战斗时加成、不含战斗时加入的瞬态卡；Run 中新增的卡牌自然包含在传入列表中

面板**不关心数据来源**：打开入口传入什么就展示什么。局内入口展示玩家 Run 拥有的全部卡牌；局外图鉴入口接入 CardDatabase（见 §5.2）。

### 1.1 设计决策

| # | 决策 | 依据 |
|---|------|------|
| 1 | 面板做成 **Prefab**（ShowCardPanel.prefab）而非 AdditiveScene | 弹层开关频繁，场景加载/卸载过重；结构自带 ScrollRect 可挂到任意 Canvas 下独立实例化；CardBagPanelScene 保留为隔离测试场景 |
| 2 | **数据源无关**：`Open(IReadOnlyList<CardModel>)` 由入口传入列表；局内 = CardManager.GetAllOwnedCards()，图鉴 = CardDatabase | 入口所在场景天然区分局内/局外；面板零数据源依赖、零分支，未来换数据源零改动 |
| 3 | 直接使用 CardModel，不包装结构体 | 展示绑定只读 model 属性；未来筛选直接读 BaseCost/Type；出现"每格数量聚合"需求时再引入 BagEntry |
| 4 | **CardModel 是唯一展示读取面**：UI 绑定只读 CardModel 属性，不绕过它直读 CardDataSo | 未来 Run 级变异效果（如商店改花色）只改 CardModel 实例字段，UI 零改动；与 Effects"每实例副本、资产只读"原则一致 |
| 5 | 关闭 = `CardUIShowPanelController.Close()` 公开方法，由外部按钮调用 | 面板内不设关闭按钮；遮罩吃点击但不承担关闭 |

---

## 2. 资产与场景结构

### 2.1 资产

- 面板 Prefab：`Assets/Prefabs/UI/ShowCardPanel.prefab`（面板整树：ScrollRect 滚动结构 + Controller/View）
- 卡牌格 Prefab：`Assets/Prefabs/UI/CardUI.prefab`（挂 CardUIView）
- 测试场景：`Assets/Scenes/CardBagPanelScene.unity`

### 2.2 场景层级

```
CardBagCanvas            Canvas(ScreenSpaceOverlay) + GraphicRaycaster + CanvasScaler
└── BagRoot              Image（全屏 1920×1080，黑 α≈0.39，raycastTarget=1）← 暗化遮罩，吃点击
    ├── HeaderPanel      Image（顶部条，遗物展示预留区，当前为空）
    └── ShowCardPanel    ShowCardPanel.prefab 实例：Image + ScrollRect（Vertical 滚动）
        ├── ViewPort     RectMask2D（滚动裁剪）
        │   └── Content  ContentSizeFitter + GridLayoutGroup（6 列，cell 124×182，spacing 50，padding 100）
        └── Scrollbar    Scrollbar → Sliding Area → Handle
```

场景中另有 Main Camera、CardManager、RandomManager、EventSystem 与 Tester（CardUIShowPanelTester，见 §5.1）。

- **遮罩吃点击**：BagRoot 是全屏 Image（raycastTarget=1），位于 ScreenSpaceOverlay Canvas 顶层，拦截全部指针事件，游戏内容不可交互
- **Controller / View 均在面板 Prefab 内部**（挂 ShowCardPanel 根节点），Open/Close 切换 `_visualRoot`（面板根节点）的激活状态

### 2.3 卡牌格结构（CardUI.prefab）

```
CardUI                    根（124×182，Image 底框 + CardUIView + GraphicRaycaster）
├── CardBack              底框 Image（120×180）
├── CardImageMask         RectMask2D（Mask 裁剪卡图）
│   └── CardImage         卡图 Image
├── CardName              名称 TMP_Text
├── CostPanel             费用区（HorizontalLayoutGroup）
│   └── Value_0~2 + Mana_0~2   费用宝石（无色槽 / 花色色槽）
├── DiscriptionPanel      描述区
│   └── DiscriptionText   描述 TMP_Text
├── TagPanel              类型标签区
│   └── TagText           类型 TMP_Text
└── ValuePanel            花色区（HorizontalLayoutGroup）
    └── Value_*           花色宝石
```

---

## 3. 组件划分

全部位于 `Gameplay.Card.CardUIShowPanel` 命名空间（`Assets/Scripts/Gameplay/Card/CardUIShowPanel/`）。

| 类 | 类型 | 挂载位置 | 职责 |
|---|------|---------|------|
| CardUIShowPanelModel | 纯 C# | — | 持有展示列表快照，广播 CardsChanged；零依赖 |
| CardUIShowPanelView | MonoBehaviour | ShowCardPanel 根节点 | 池化 + 网格展示原语；不读游戏状态、不订阅事件 |
| CardUIShowPanelController | MonoBehaviour | ShowCardPanel 根节点（与 View 同节点） | Open/Close 入口；订阅 Model 事件驱动 View；视觉根切换 |
| CardUIView | MonoBehaviour | CardUI.prefab 根节点 | 卡牌格视觉绑定（只读 CardModel）+ 悬停放大 |
| CardUIViewPool | 纯 C# | — | ObjectPool\<CardUIView\> 薄封装（CardViewPool 同款） |

### 3.1 CardUIShowPanelModel

```csharp
public class CardUIShowPanelModel
{
    /// <summary>当前展示列表（SetCards 时防御性拷贝的快照）。</summary>
    public IReadOnlyList<CardModel> Cards { get; private set; } = Array.Empty<CardModel>();

    /// <summary>展示列表变更（打开 / 未来筛选重算）。</summary>
    public event Action CardsChanged;

    public void SetCards(IReadOnlyList<CardModel> cards)
    {
        if (cards == null)
        {
            Debug.LogError("[CardUIShowPanelModel] SetCards 收到 null");
            return;
        }

        Cards = new List<CardModel>(cards);
        CardsChanged?.Invoke();
    }
}
```

- 零依赖：不引用 CardManager / CardDatabase，数据由入口传入
- 未来筛选/排序落地时，全量集合与筛选条件也保存在这里，重算后调 SetCards（见 §8）

### 3.2 CardUIShowPanelView

```csharp
public class CardUIShowPanelView : MonoBehaviour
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
- 不处理输入、不读任何游戏状态、不订阅任何事件——所有行为由 CardUIShowPanelController 驱动
- 网格参数（列数、CellSize、Spacing、Padding）在 Prefab 的 GridLayoutGroup 上配置，代码不干预

### 3.3 CardUIShowPanelController

```csharp
public class CardUIShowPanelController : MonoBehaviour
{
    [SerializeField] private CardUIShowPanelView _view;
    [SerializeField] private GameObject _visualRoot;   // 面板根节点（ShowCardPanel）

    private CardUIShowPanelModel _model;

    /// <summary>打开面板：激活视觉根 → 写入快照 → （CardsChanged）→ 视图重建。</summary>
    public void Open(IReadOnlyList<CardModel> cards)
    {
        _visualRoot.SetActive(true);
        _model.SetCards(cards);
    }

    /// <summary>关闭面板：回收卡牌格 → 隐藏视觉根。由外部按钮调用。</summary>
    public void Close()
    {
        _view.Clear();
        _visualRoot.SetActive(false);
    }
}
```

- Awake：创建 CardUIShowPanelModel 并订阅 `CardsChanged → _view.ShowCards(_model.Cards)`；OnDestroy 退订
- **不判断数据来源**：局内/局外的区分在调用方（入口所在场景天然决定），Controller 接收什么展示什么
- **面板自包含**：Controller/View 均挂在面板根节点，与外部控件互不干扰；Open/Close 是唯一外部入口。关闭后组件随根节点禁用，但外部持有引用直接调用方法仍然有效（Open 首行即重新激活根节点）；调用方不得在面板关闭后依赖运行时查找（FindFirstObjectByType 默认找不到非激活对象），应通过序列化引用持有 Controller

### 3.4 CardUIView / CardUIViewPool

```csharp
/// <summary>卡牌格视觉绑定（只读 CardModel）+ 悬停放大。无 FSM、无选中状态。</summary>
public class CardUIView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    // 元素引用：frame / artImage / nameText / costPanel / costGems / descText / tagText / suitGems
    public void ApplyCardData(CardModel model);

    // 指针进入：DOTween 缩放至 _scaleVector3（1.5×，0.1s）
    // 指针离开：缩放回 1
    // OnPointerClick：空实现，为详情查看预留
}
```

- 绑定逻辑与 CardView.ApplyCardData 一致，入口为 CardModel（见 §6）
- 不复制动态特效（glow 脉冲、选中描边）；稀有度/花色静态配色与战斗卡牌一致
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

### 3.5 关联类读取面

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

**CardModel**：透传展示属性，使 UI 绑定全程不触碰 CardDataSo：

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
  → CardUIShowPanelController.Open(list)
      → _visualRoot.SetActive(true)        （面板出现，遮罩吃点击）
      → CardUIShowPanelModel.SetCards(list)（防御性拷贝快照）
      → CardsChanged 事件
      → CardUIShowPanelView.ShowCards(model.Cards)
          → 回收多余格 / 复用或新取格 + ApplyCardData
          → ForceRebuildLayoutImmediate   （ContentSizeFitter 撑高 Content）
          → verticalNormalizedPosition = 1（滚动归顶）
```

### 4.2 关闭

```
外部按钮 → CardUIShowPanelController.Close()
  → CardUIShowPanelView.Clear()   （全部格归还池）
  → _visualRoot.SetActive(false)
```

### 4.3 刷新

面板打开期间数据不变更，无刷新路径。未来若需打开期间刷新（如战斗中面板常驻），由数据源系统发事件，入口调用方重新拉列表再 `Open(list)` 或新增 `Refresh()`；面板架构不变。

---

## 5. 数据源

### 5.1 局内

入口 = 局内 UI 按钮；测试阶段由 CardUIShowPanelTester 驱动：

```csharp
panelController.Open(CardManager.Instance.GetAllOwnedCards());
```

- 展示内容 = Run 拥有全部非瞬态卡牌（Run 中新增卡牌自然包含），瞬态卡（子弹）过滤
- Tester（`Assets/Scripts/Test/CardUIShowPanelTester.cs`）挂在测试场景 Tester 节点：Start 自动打开面板；提供 OpenPanel / ClosePanel / InjectCards（按 `_injectCard` × `_injectCount` 注入牌库堆底）按钮方法

### 5.2 局外图鉴（未来接入）

入口 = 局外界面的图鉴按钮，数据源 = CardDatabase（卡池目录：全部 CardDataSo 模板注册表，见 card-manager-architecture.md §11）。落地时仅需在该入口写 CardDatabase 查询并 `Open(list)`，面板零改动。

图鉴实例的 `CardId` 为默认值 0（CardId 为 internal set，仅 CardManager 可赋值）：当前无点击交互、池以 model 引用为 key，无影响；点击详情落地前需确定图鉴实例的标识方案。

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
3. UI 层零改动（CardUIShowPanelView / CardUIView 已按读取面绑定）

**一致性待办**：战斗卡牌的 `CardView.ApplyCardData(CardDataSo)` 在变异效果落地时与 CardUIView 统一迁移到 CardModel 入口；此前保持不变（战斗卡牌尚无变异来源）。

---

## 7. 池化与网格

- `ObjectPool<T>`：Get 时 SetActive(true) 并自动扩容；Release 时 SetActive(false)，池满超限则 Destroy
- GridLayoutGroup 只排**活跃**子物体：池化归还的格（SetActive(false)）天然被布局忽略，无需额外处理
- Content 布局链：GridLayoutGroup（排列，参数在 Prefab 上配置）→ ContentSizeFitter VerticalFit=PreferredSize（按行数撑高 Content）→ ScrollRect（滚轮浏览）；ShowCards 末尾 ForceRebuildLayoutImmediate 保证同帧滚动范围正确

---

## 8. 未来扩展点

| 扩展 | 落地方式 | 面板改动 |
|------|---------|---------|
| 筛选 / 排序（费用、分类、正倒序） | CardUIShowPanelModel 增持"全量集合 + 筛选/排序条件"，重算展示列表后 SetCards；筛选按钮 UI 扩展 Controller | 零（ShowCards 接收任意序列表） |
| 遗物（Run 级加成）展示 | HeaderPanel 预留区接入遗物系统 | 局部 |
| 卡牌格点击（详情查看） | CardUIView.OnPointerClick 填充实现；同时确定图鉴实例标识方案（§5.2） | 局部 |
| CardDatabase（图鉴） | 图鉴入口写 CardDatabase 查询后 Open | 零 |
| 战斗中打开且需实时刷新 | 入口调用方订阅数据源事件重新 Open / 新增 Refresh | 零（新增一条驱动路径） |

---

## 9. 文件清单

**面板系统：**

- `Assets/Scripts/Gameplay/Card/CardUIShowPanel/CardUIShowPanelModel.cs`
- `Assets/Scripts/Gameplay/Card/CardUIShowPanel/CardUIShowPanelView.cs`
- `Assets/Scripts/Gameplay/Card/CardUIShowPanel/CardUIShowPanelController.cs`
- `Assets/Scripts/Gameplay/Card/CardUIShowPanel/CardUIView.cs`
- `Assets/Scripts/Gameplay/Card/CardUIShowPanel/CardUIViewPool.cs`
- `Assets/Scripts/Test/CardUIShowPanelTester.cs`

**关联读取面：**

- `Assets/Scripts/Managers/CardManager.cs` — GetAllOwnedCards()
- `Assets/Scripts/Gameplay/Card/Zones/DeckManager.cs` — Cards
- `Assets/Scripts/Gameplay/Card/CardModel.cs` — CardIcon / CardDescription 透传

**Prefab 与场景：**

- `Assets/Prefabs/UI/ShowCardPanel.prefab` — 面板（ScrollRect + Controller/View）
- `Assets/Prefabs/UI/CardUI.prefab` — 卡牌格（CardUIView）
- `Assets/Scenes/CardBagPanelScene.unity` — 隔离测试场景
