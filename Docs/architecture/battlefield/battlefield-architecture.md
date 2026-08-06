---
title: BattleField 架构设计文档
status: draft
last_updated: 2026-08-06
last_published: null
related:
  - Docs/gdd/systems/03-battlefield-node-system.md
  - Docs/architecture/card/card-view-architecture.md
  - Docs/architecture/infrastructure/event-bus-system.md
---

# BattleField 架构设计文档

**项目：** Cognitive Shot
**版本：** v2.2
**状态：** Draft
**最后更新：** 2026-08-06

---

## 1. 概述

本文档定义 BattleField（5×5 棋盘）的完整代码架构。设计目标：

- **NodeModel（纯 C#）** 只含节点自身数据（核心、摧毁状态、侦测状态），不接触叠层
- **NodeView（Mono）** 3 层渲染：底色 Image + 核心图标 Image + 叠层 Image。叠层由 BattleFieldView 下发 sprite/color，NodeView 只做简单 setter
- **BattleFieldModel（纯 C#）** 集中管理 ScanAreaData、NodeModel[25]、扫描区域计算、核心操作
- **BattleFieldView（Mono）** 纯被动视觉层：网格创建、叠层绘制（通过 NodeView.SetOverlayImage）、Badge 实例化与对象池、Badge hover 高亮
- **BattleFieldController（Mono，计划中）** 事件驱动协调层：监听游戏事件、解析覆盖区域、驱动 Model 更新 + View 刷新。与 `CardViewController` 命名一致
- **BoardGeometry（静态类）** 棋盘几何计算（GetNeighborhood、GetCross 等），独立于 Model 和 View

### 核心设计决策

**叠层是面积概念，不是节点属性。** GDD 中的"铅笔划痕"是画在扫描覆盖区域上的。叠层数据（ScanAreaData）集中存于 BattleFieldModel，不散落在 NodeModel。叠层视觉通过 `NodeView.SetOverlayImage()` 在节点层级逐节点绘制。

**几何计算独立为 BoardGeometry 静态类。** 棋盘坐标转换、邻域/十字/扇区/行列/路径查询是纯数学计算，与 Model 的数据状态无关。提取为静态工具类，供 Model、View、卡牌系统等多方使用。

**事件驱动解耦（计划中）。** 外部系统不直接调用 BattleFieldView，而是发布事件。BattleFieldController 监听事件、解析区域、驱动 View。调用方不需要持有 BattleField 任何引用。

### 架构总览（当前实现）

```
                       ┌─────────────────────┐
                       │    EventBus (L1)     │
                       │  TurnPhaseEvent      │
                       │  NodeClickedEvent    │
                       └──────┬──────────────┘
                              │ 订阅
                       ┌──────▼──────────────────────┐
                       │  BattleFieldView (Mono)      │ ← 协调层（临时兼任逻辑+视觉）
                       │  ┌────────────────────────┐ │
                       │  │ 网格布局 / NodeView[]    │ │
                       │  │ 叠层决策（逐节点下发）    │ │
                       │  │ Badge Prefab + 对象池    │ │
                       │  │ Badge hover 高亮         │ │
                       │  │ EventBus 桥接            │ │
                       │  └────────────────────────┘ │
                       └──┬──────────────┬───────────┘
                          │ 查询/操作    │ 持有 + 逐节点设置叠层
             ┌────────────▼──┐    ┌──────▼───────────┐
             │BattleFieldModel│    │  NodeView[25]    │
             │ (纯 C#)        │    │  (Mono，3 层)    │
             │ ┌────────────┐ │    │  底色 / 核心图标  │
             │ │NodeModel[] │ │    │  叠层 Image       │
             │ │ScanAreaData│ │    │  实现 ITargetView │
             │ │  Dict      │ │    │  注册 TargetSel.  │
             │ │核心放置/移动│ │    └──────────────────┘
             │ └────────────┘ │
             └────────────────┘      ┌──────────────────┐
                                     │  BoardGeometry   │
                                     │  (静态工具类)     │
                                     │  GetNeighborhood │
                                     │  GetCross / Row  │
                                     │  Col / Sector    │
                                     │  GetPath         │
                                     └──────────────────┘
```

### 架构总览（计划目标 — 引入 BattleFieldController）

```
   CardSystem / TurnSystem / ...
       │ 发布事件
       ▼
  ┌─────────────────────────────────────────────┐
  │              EventBus (L1)                   │
  │  ScanEffectEvent  TurnPhaseEvent  ...        │
  └────────────────────┬────────────────────────┘
                       │ 监听
  ┌────────────────────▼──────────────────────────────┐
  │         BattleFieldController (Mono)  ← 计划中    │
  │  ┌──────────────────────────────────────────────┐ │
  │  │ 监听游戏事件 → 解析覆盖区域                    │ │
  │  │ → Model.AddScanArea() → View.AddScanOverlay()│ │
  │  │ → Model.ClearEphemeralAreas() → View 清除    │ │
  │  └──────────────────────────────────────────────┘ │
  └──┬──────────────────────────┬────────────────────┘
     │ 写数据                   │ 调视觉 API
     ▼                          ▼
  ┌──────────────────┐    ┌──────────────────────────┐
  │ BattleFieldModel │    │   BattleFieldView (Mono)  │
  │ (纯 C#)          │    │   纯被动视觉层             │
  │ NodeModel[25]    │    │   网格 / 叠层 / Badge     │
  │ ScanAreaData     │    │   不再订阅 EventBus       │
  └──────────────────┘    └──────┬───────────────────┘
                                 │ 持有
                          ┌──────▼───────────┐
                          │  NodeView[25]    │
                          │  (Mono，3 层)    │
                          └──────────────────┘
```

---

## 2. 核心原则：Model 单实例，View 只读引用

`NodeModel` 在整个系统中**只有一份实例**，存储在 `BattleFieldModel.NodeModels[25]` 中。`NodeView.Model` 是只读引用。

```
BattleFieldModel.NodeModels[7]  ──────┐
                                       ├──→  同一个 NodeModel 对象 (nodeId=7)
NodeViews[7].Model             ──────┘
```

- **BattleFieldModel** 是 NodeModel 的唯一所有者。创建、修改、销毁都通过它。
- **NodeView** 持有只读引用。读取属性驱动自身渲染，从不调用修改方法。
- 数据修改路径（当前）：`外部 → BattleFieldModel 操作数据 → BattleFieldView 驱动视觉更新`
- 数据修改路径（计划）：`外部 → EventBus 发布事件 → BattleFieldController → Model + View`

---

## 3. 骨架阶段的临时边界 — 及迁移路径

### 3.1 当前状态

当前骨架阶段没有 BattleManager 和 BattleFieldController。`AddScanOverlay()` 放在 BattleFieldView 中，混合了两层操作：

| 层 | 做什么 | 当前 | 迁移后 |
|----|--------|------|--------|
| 游戏逻辑 | 计算核心数、调 Model.AddScanArea | BattleFieldView（临时） | **BattleFieldController** |
| 视觉 | 设 NodeView 叠层、实例化 Badge | BattleFieldView | BattleFieldView |
| EventBus 订阅 | 监听 TurnPhaseEvent | BattleFieldView（临时） | **BattleFieldController** |

外部系统通过直接调用 `BattleFieldView.AddScanOverlay()` 触发效果。TestInitiator 持有 BattleFieldView 引用。

### 3.2 迁移路径

引入 BattleFieldController 分两步：

**第 1 步：新建 Controller，迁移 EventBus 订阅。** Controller 接管 `TurnPhaseEvent` 监听和 Ephemeral 清除逻辑。View 中的 `OnTurnPhaseChanged` 移除，`_turnPhaseBinding` 移到 Controller。

**第 2 步：迁移 AddScanOverlay 入口。** 外部不再直接调 View。改为发布 `ScanEffectEvent`，Controller 监听后解析区域 + 调 View。View 的 `AddScanOverlay` 方法保留但变为 internal（仅供 Controller 调用）。

迁移期间，View 的旧 API 路径保持可用（不破坏现有 TestInitiator），逐步切换。

---

## 4. 数据定义

### 4.1 枚举

```csharp
namespace Gameplay.BattleField
{
    /// 叠层类型。使用生命周期语义命名——颜色是视觉层的映射。
    public enum OverlayType
    {
        Ephemeral,   // 回合结束时清除（GDD 视觉：黄色铅笔划痕）
        Persistent,  // 跨回合保留（GDD 视觉：绿色半透明）
        Destroyed    // 永久摧毁（GDD 视觉：红色）
    }

    public enum InfoState
    {
        UnDetected,  // 从未被扫描或攻击
        Detected     // 曾被扫描覆盖或被攻击过
    }
}
```

`InteractionMode` 枚举已移除。当前阶段 NodeView 输入直接委托给 `TargetSelector.Instance`，无需模式切换。

### 4.2 结构体（定义在 `OverlayType.cs`）

```csharp
/// 核心身份
public struct CoreInfo
{
    public int OwnerPlayerId;
    public int CoreId;
    public bool IsReal;
}

/// 扫描区域数据（面积概念，存于 BattleFieldModel）
public class ScanAreaData
{
    public int ScanGroupId;             // 唯一 ID
    public OverlayType Type;            // Ephemeral / Persistent / Destroyed
    public int CoreCount;               // 该区域核心总数
    public HashSet<int> CoveredNodeIds; // 覆盖的 NodeId 集合
}
```

**CoreInfo 位于 `OverlayType.cs`，不在 `Core/CoreInfo.cs`。** 编译单元内聚原则：CoreInfo 与 ScanAreaData 共处同一文件。

**叠层优先级：** Destroyed(3) > Persistent(2) > Ephemeral(1)。由 `BattleFieldModel.GetEffectiveOverlay(nodeId)` 解析。

---

## 5. NodeModel（纯 C#）

**文件：** `Assets/Scripts/Gameplay/BattleField/Node/NodeModel.cs`

NodeModel 只含节点自身数据。**不包含任何叠层信息。**

### 5.1 数据字段

| 字段 | 类型 | 说明 |
|------|------|------|
| `NodeId` | `int` | 唯一标识，0-24，row-major |
| `Row` | `int` | 行坐标 0-4（由 `nodeId / 5` 推导） |
| `Col` | `int` | 列坐标 0-4（由 `nodeId % 5` 推导） |
| `InfoState` | `InfoState` | UnDetected / Detected |
| `IsDestroyed` | `bool` | 节点被摧毁，永久不可用 |
| `_cores` | `List<CoreInfo>`（内部） | 当前节点上的核心列表 |

### 5.2 构造函数

```csharp
public NodeModel(int nodeId)
{
    NodeId = nodeId;
    Row = nodeId / 5;
    Col = nodeId % 5;
}
```

行/列由 nodeId 自动推导，无需额外传入。

### 5.3 派生属性

```csharp
public IReadOnlyList<CoreInfo> Cores { get; }  // 只读暴露核心列表
public bool HasRealCore { get; }                // 是否有真核心
public int TotalCoreCount { get; }              // 核心总数（真+假）
public bool HasAnyCore { get; }                 // 是否有任何核心
```

### 5.4 ITarget 实现

```csharp
int ITarget.EntityId => NodeId;
int ITarget.OwnerPlayerId => -1;
bool ITarget.IsImmune => IsDestroyed;
bool ITarget.IsStealth => IsDestroyed;
```

### 5.5 内部方法（由 BattleFieldModel 调用）

```csharp
public void AddCore(CoreInfo core);
public bool RemoveCore(int coreId);
public bool FindCore(int coreId);           // 根据 coreId 查找核心是否存在
public void SetDetected(bool isDetected);   // 设置 InfoState
public void SetDestroyed(bool isDestroyed); // 设置 IsDestroyed + InfoState
```

`SetDetected` / `SetDestroyed` 接收 bool 参数，支持双向设置（当前仅使用 true 方向，但接口保留灵活性）。

### 5.6 职责边界

**做：** 维护核心列表、InfoState、IsDestroyed；提供派生查询；实现 ITarget

**不做：** 不持有叠层数据；不持有 GameObject/MonoBehaviour 引用；不处理输入；不订阅 EventBus

---

## 6. NodeView（MonoBehaviour）— 3 层渲染

**文件：** `Assets/Scripts/Gameplay/BattleField/Node/NodeView.cs`

NodeView 是单个节点格子的视觉表现。**不感知叠层含义**——只接受 BattleFieldView 下发的 sprite/color 并显示。UGUI Image 组件。

### 6.1 GameObject 结构

```
NodeView (RectTransform + Image + NodeView脚本)
  ├─ _baseImage      (Image) ← 底色（根据状态变色：未侦测白 / 侦测灰 / 摧毁红）
  ├─ _coreIconImage  (Image) ← 己方真核心图标
  └─ _overlayImage   (Image) ← 叠层视觉效果（由 BattleFieldView 设置 sprite + color）
```

> **注意：没有独立的 DestroyedIcon 和 HighlightBorder。** 摧毁通过 `_baseImage.color` 变红体现，高亮通过 `_baseImage.color` 变色体现。

### 6.2 SerializeField

```csharp
[Header("3-Layer Images")]
[SerializeField] private Image _baseImage;
[SerializeField] private Image _coreIconImage;
[SerializeField] private Image _overlayImage;

[Header("Base Colors")]
[SerializeField] private Color _undetectedColor = Color.white;
[SerializeField] private Color _detectedColor = new Color(0.9f, 0.9f, 0.8f);
[SerializeField] private Color _destroyedColor = new Color(0.5f, 0.2f, 0.2f);

[Header("Highlight Colors")]
[SerializeField] private Color _validHighlightColor = Color.green;
[SerializeField] private Color _focusedHighlightColor = Color.yellow;
[SerializeField] private Color _groupOutlineColor = Color.yellow;

[Header("Icon Sprites")]
[SerializeField] private Sprite _coreSprite;
[SerializeField] private Sprite _destroyedSprite;
```

### 6.3 运行时引用

```csharp
// 由 BattleFieldView 在创建时绑定
public NodeModel Model { get; set; }

private int _viewingPlayerId;
public void SetViewingPlayerId(int id) => _viewingPlayerId = id;
```

### 6.4 输入处理

实现 `IPointerEnterHandler`, `IPointerExitHandler`, `IPointerClickHandler`。直接委托给 `TargetSelector.Instance`：

```csharp
public void OnPointerEnter(PointerEventData e)
{
    TargetSelector.Instance?.OnTargetHovered(Model.NodeId);
}

public void OnPointerExit(PointerEventData e)
{
    TargetSelector.Instance?.OnTargetExited(Model.NodeId);
}

public void OnPointerClick(PointerEventData e)
{
    if (e.button != PointerEventData.InputButton.Left) return;
    EventBus<NodeClickedEvent>.Publish(new NodeClickedEvent { NodeId = Model.NodeId });
    TargetSelector.Instance?.OnTargetClicked(Model.NodeId);
}

public void SetInteractable(bool interactable)
{
    GetComponent<Image>().raycastTarget = interactable;
}
```

### 6.5 生命周期

```csharp
private void Start()
{
    _overlayImage.gameObject.SetActive(false);
    _coreIconImage.gameObject.SetActive(false);
}

private void OnEnable()
{
    TargetSelector.Instance?.RegisterView(Model.NodeId, this);
}

private void OnDisable()
{
    TargetSelector.Instance?.UnregisterView(Model.NodeId);
}
```

### 6.6 ITargetView — 优先级高亮

高亮按优先级应用：Focused > Valid > GroupOutline > 默认底色。

```csharp
private HighlightState _currentHighlightState = HighlightState.None;
private bool _showGroupOutline;

public void SetHighlight(HighlightState state)
{
    _currentHighlightState = state;
    ApplyHighlightColor();
}

public void ShowGroupOutline(bool show)
{
    _showGroupOutline = show;
    ApplyHighlightColor();
}

private void ApplyHighlightColor()
{
    if (_currentHighlightState == HighlightState.Focused)
        _baseImage.color = _focusedHighlightColor;
    else if (_currentHighlightState == HighlightState.Valid)
        _baseImage.color = _validHighlightColor;
    else if (_showGroupOutline)
        _baseImage.color = _groupOutlineColor;
    else
        ApplyBaseColor();  // 根据 Model.IsDestroyed / InfoState 决定底色
}
```

### 6.7 叠层 Image — 简单 setter

```csharp
/// 设置第 3 层叠层 Image。传入 null sprite 隐藏。叠层优先级逻辑由 BattleFieldView 处理。
public void SetOverlayImage(Sprite sprite, Color color)
{
    if (sprite == null)
    {
        _overlayImage.gameObject.SetActive(false);
        return;
    }
    _overlayImage.sprite = sprite;
    _overlayImage.color = color;
    _overlayImage.gameObject.SetActive(true);
}
```

### 6.8 视觉刷新

```csharp
public void RefreshVisuals()
{
    if (Model.IsDestroyed)
    {
        _coreIconImage.gameObject.SetActive(false);
    }
    else
    {
        bool showCore = Model.Cores 中存在属于 _viewingPlayerId 的真核心;
        _coreIconImage.gameObject.SetActive(showCore);
    }
    ApplyHighlightColor();
}
```

### 6.9 职责边界

**做：** 渲染 3 层 Image；处理 IPointer* 输入并委托 TargetSelector；实现 ITargetView；注册到 TargetSelector

**不做：** 不判断叠层含义（只接受 sprite/color）；不持有其他 NodeView 引用；不修改 NodeModel

---

## 7. BoardGeometry（静态工具类）

**文件：** `Assets/Scripts/Gameplay/BattleField/BoardGeometry.cs`

纯数学计算，无状态。所有方法均为静态，接收 `NodeModel[] grid` 参数。

### 7.1 常量

```csharp
public const int GridSize = 5;
```

### 7.2 坐标转换

```csharp
public static int RowColToId(int row, int col);        // row * 5 + col
public static (int row, int col) IdToRowCol(int nodeId); // (nodeId / 5, nodeId % 5)
```

### 7.3 区域查询

```csharp
public static NodeModel[] GetNeighborhood(NodeModel[] grid, int row, int col, int radius = 1);
public static NodeModel[] GetCross(NodeModel[] grid, int row, int col);
public static NodeModel[] GetSector(NodeModel[] grid, int rStart, int cStart, int rEnd, int cEnd);
public static NodeModel[] GetRow(NodeModel[] grid, int row);
public static NodeModel[] GetColumn(NodeModel[] grid, int col);
public static NodeModel[] GetPath(NodeModel[] grid, int r1, int c1, int r2, int c2);
```

`GetNeighborhood` 会跳过 `IsDestroyed` 的节点，其他方法返回所有节点（含已摧毁）。

### 7.4 职责边界

**做：** 棋盘坐标转换、形状区域节点查询

**不做：** 不持有状态；不知晓叠层或核心数据；不返回 View 对象

---

## 8. BattleFieldModel（纯 C#）

**文件：** `Assets/Scripts/Gameplay/BattleField/BattleFieldModel.cs`

### 8.1 数据

```csharp
public NodeModel[] NodeModels { get; }                   // 长度 25
private Dictionary<int, ScanAreaData> _scanAreas;        // scanGroupId → ScanAreaData
private Dictionary<int, List<int>> _nodeToScanGroups;    // nodeId → scanGroupId 列表（反向索引）
private int _nextScanGroupId = 1;
```

### 8.2 构造函数

```csharp
public BattleFieldModel()
{
    NodeModels = new NodeModel[25];
    for (int i = 0; i < 25; i++)
        NodeModels[i] = new NodeModel(i);
}
```

### 8.3 查询方法

```csharp
// 坐标转换（委托给 BoardGeometry）
public static int RowColToId(int row, int col);
public static (int row, int col) IdToRowCol(int nodeId);

// 节点获取
public NodeModel GetNode(int nodeId);
public NodeModel[] GetNodes(List<int> nodeIds);

// 聚合
public int CountCoresInNodes(IEnumerable<NodeModel> nodes);
public (float row, float col) GetCentroid(IEnumerable<NodeModel> nodes);

// 叠层查询
public NodeModel[] GetNodesByScanGroup(int scanGroupId);
public ScanAreaData GetScanArea(int scanGroupId);

/// 获取某节点当前生效的叠层（按优先级解析）。
public (OverlayType type, int coreCount)? GetEffectiveOverlay(int nodeId);
```

几何查询方法（GetNeighborhood、GetCross 等）已移至 `BoardGeometry` 静态类。BattleFieldModel 仅保留需要访问 ScanAreaData / 核心数据的聚合查询。

### 8.4 操作方法

```csharp
// 添加扫描区域。返回 scanGroupId + 受影响的 NodeId 列表。
public (int scanGroupId, int[] affectedNodeIds) AddScanArea(
    IEnumerable<NodeModel> nodes, OverlayType type, int coreCount)
{
    // 内部：创建 ScanAreaData，更新 _scanAreas 和 _nodeToScanGroups
    // 对每个节点调 SetDetected(true)
    // 若 type == Destroyed，额外调 SetDestroyed(true)
}

// 清除 Ephemeral 扫描区域。返回受影响的 NodeId 列表。
public int[] ClearEphemeralAreas();

// 按类型清除扫描区域（通用版本）。
public int[] ClearAreas(OverlayType type);

// 核心操作
public void PlaceCore(int nodeId, CoreInfo core);
public (NodeModel from, NodeModel to) MoveCore(int fromNodeId, int toNodeId, int coreId);
public NodeModel RemoveCore(int nodeId, int coreId);

// 重置
public void ResetAll();
```

### 8.5 职责边界

**做：** 持有 NodeModel[25] + ScanAreaData 字典；跨节点查询；Overlay/核心数据操作；返回变更列表供 View 刷新

**不做：** 不持有 MonoBehaviour/GameObject 引用；不操作 View；不处理输入；不订阅 EventBus

---

## 9. BattleFieldView（MonoBehaviour）— 纯被动视觉层

**文件：** `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs`

> **当前状态：** View 临时兼任了部分逻辑（§3.1）。下面的 API 描述区分了"当前实现"和"计划状态"。计划中 View 将变为纯被动组件，EventBus 订阅和逻辑判断移至 BattleFieldController。

### 9.1 SerializeField

```csharp
[SerializeField] private GameObject _nodePrefab;        // NodeView Prefab
[SerializeField] private GameObject _badgePrefab;       // Badge Prefab
[SerializeField] private RectTransform _gridContainer;   // 网格容器
[SerializeField] private float _cellSize = 120f;
[SerializeField] private Vector2 _gridOrigin = new Vector2(-240f, 180f);
[SerializeField] private int _localPlayerId;

[Header("Overlay Sprites")]
[SerializeField] private Sprite _pencilStrokeSprite;     // Ephemeral 用
[SerializeField] private Sprite _solidOverlaySprite;      // Persistent 用
[SerializeField] private Sprite _destroyedSprite;         // Destroyed 用

[Header("Overlay Colors")]
[SerializeField] private Color _ephemeralOverlayColor;
[SerializeField] private Color _persistentOverlayColor;
[SerializeField] private Color _destroyedOverlayColor;
```

### 9.2 运行时数据

```csharp
public BattleFieldModel Model { get; private set; }
public NodeView[] NodeViews { get; private set; }

// Badge 对象池 + 运行时追踪
private readonly Dictionary<int, GameObject> _scanGroupToBadge = new();
private readonly Queue<GameObject> _badgePool = new();

// Badge hover 高亮用
private int _currentOutlinedGroupId = -1;
private readonly HashSet<int> _hoverHighlightedNodeIds = new();

// 当前：View 自己订阅（迁移至 Controller 后移除）
private EventBinding<TurnPhaseEvent> _turnPhaseBinding;
```

### 9.3 生命周期

```csharp
private void Awake()
{
    Model = new BattleFieldModel();
    NodeViews = new NodeView[25];

    // 创建 25 个 NodeView
    for (int row = 0; row < 5; row++)
        for (int col = 0; col < 5; col++)
        {
            int nodeId = row * 5 + col;
            var go = Instantiate(_nodePrefab, _gridContainer);
            var view = go.GetComponent<NodeView>();
            (go.transform as RectTransform).anchoredPosition =
                _gridOrigin + new Vector2(col * _cellSize, -row * _cellSize);
            view.Model = Model.GetNode(nodeId);
            view.SetViewingPlayerId(_localPlayerId);
            NodeViews[nodeId] = view;
        }

    // 当前：View 自己订阅事件（迁移至 Controller 后，以下两行移除）
    _turnPhaseBinding = new EventBinding<TurnPhaseEvent>(OnTurnPhaseChanged);
    EventBus<TurnPhaseEvent>.Subscribe(_turnPhaseBinding);
}

private void OnDestroy()
{
    // 当前：View 自己取消订阅（迁移至 Controller 后移除）
    EventBus<TurnPhaseEvent>.Unsubscribe(_turnPhaseBinding);
}
```

> **迁移计划：** `Awake` 中不再创建 Model（由 Controller 传入），不再订阅 EventBus。View 仅保留网格创建和 NodeView 初始化。

### 9.4 计划中的初始化签名

```csharp
/// 由 BattleFieldController 在 Awake 时调用，替代 View 自己创建 Model。
public void Initialize(BattleFieldModel model, int localPlayerId)
{
    Model = model;
    _localPlayerId = localPlayerId;
    // ... 创建网格、绑定 NodeView（同上）
    // 不再订阅 EventBus
}
```

### 9.5 叠层视觉管理（纯视觉，保留）

```csharp
/// 设置单个节点的叠层 sprite/color
public void SetNodeOverlay(int nodeId, OverlayType type)
{
    NodeViews[nodeId].SetOverlayImage(
        GetOverlaySpriteByType(type),
        GetOverlayColorByType(type));
}

/// 清除单个节点的叠层
public void ClearNodeOverlay(int nodeId)
{
    NodeViews[nodeId].SetOverlayImage(null, Color.clear);
}

/// 根据 Model 叠层优先级刷新单个节点的叠层显示
public void RefreshNodeOverlay(int nodeId)
{
    var effective = Model.GetEffectiveOverlay(nodeId);
    if (effective.HasValue)
        SetNodeOverlay(nodeId, effective.Value.type);
    else
        ClearNodeOverlay(nodeId);
}
```

### 9.6 核心接口：添加扫描叠层（保留，计划中改为 internal）

```csharp
/// 添加扫描叠层。计划中仅供 Controller 调用。
public int AddScanOverlay(OverlayType type, NodeModel[] nodes)
{
    // 1. 数据层（当前在 View，计划中此步移至 Controller）
    int coreCount = Model.CountCoresInNodes(nodes);
    var (scanGroupId, affectedNodeIds) = Model.AddScanArea(nodes, type, coreCount);

    // 2. 视觉层：逐节点设置叠层 Image（保留在 View）
    Sprite sprite = GetOverlaySpriteByType(type);
    Color color = GetOverlayColorByType(type);
    foreach (var nid in affectedNodeIds)
        NodeViews[nid].SetOverlayImage(sprite, color);

    // 3. Badge（保留在 View）
    var (centroidRow, centroidCol) = Model.GetCentroid(nodes);
    var badgeGo = GetBadgeFromPool();
    var badge = badgeGo.GetComponent<Badge>();
    badge.Initialize(scanGroupId, type, coreCount);
    badge.OnHovered += OnBadgeHovered;
    badge.OnExited += OnBadgeExited;
    (badgeGo.transform as RectTransform).anchoredPosition = GridToCanvasPos(centroidRow, centroidCol);
    _scanGroupToBadge[scanGroupId] = badgeGo;

    // 4. 弹性弹出
    badgeGo.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);

    // 5. 发布事件（保留在 View）
    EventBus<OverlayAddedEvent>.Publish(new OverlayAddedEvent
    {
        ScanGroupId = scanGroupId, Type = type,
        CoreCount = coreCount, NodeIds = affectedNodeIds
    });

    return scanGroupId;
}

/// 接受 int[] nodeIds 的重载
public int AddScanOverlay(OverlayType type, int[] nodeIds);
```

> **迁移计划：** 第 1 步（数据层）移至 Controller。Controller 调用 `Model.AddScanArea` 后，将结果传给 View 的视觉方法。View 的 `AddScanOverlay` 拆分为纯视觉方法，不再接触 Model 的写操作。

### 9.7 叠层视觉映射

```csharp
private Sprite GetOverlaySpriteByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _pencilStrokeSprite,
    OverlayType.Persistent => _solidOverlaySprite,
    OverlayType.Destroyed => _destroyedSprite,
    _ => null
};

private Color GetOverlayColorByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _ephemeralOverlayColor,
    OverlayType.Persistent => _persistentOverlayColor,
    OverlayType.Destroyed => _destroyedOverlayColor,
    _ => Color.clear
};
```

### 9.8 Badge 对象池

```csharp
private GameObject GetBadgeFromPool()
{
    if (_badgePool.Count > 0)
    {
        var go = _badgePool.Dequeue();
        go.SetActive(true);
        return go;
    }
    return Instantiate(_badgePrefab, _gridContainer);
}

private void ReturnBadgeToPool(GameObject go)
{
    go.SetActive(false);
    _badgePool.Enqueue(go);
}
```

### 9.9 Badge 悬停高亮

```csharp
private void OnBadgeHovered(int scanGroupId)
{
    if (scanGroupId == _currentOutlinedGroupId) return;
    ClearBadgeHighlight();

    var groupNodes = Model.GetNodesByScanGroup(scanGroupId);
    _currentOutlinedGroupId = scanGroupId;

    var area = Model.GetScanArea(scanGroupId);
    Sprite sprite = GetOverlaySpriteByType(area.Type);
    Color color = GetOverlayColorByType(area.Type);

    foreach (var node in groupNodes)
    {
        NodeViews[node.NodeId].SetOverlayImage(sprite, color);
        _hoverHighlightedNodeIds.Add(node.NodeId);
    }
}

private void OnBadgeExited() => ClearBadgeHighlight();

private void ClearBadgeHighlight()
{
    foreach (var nid in _hoverHighlightedNodeIds)
        RefreshNodeOverlay(nid);
    _hoverHighlightedNodeIds.Clear();
    _currentOutlinedGroupId = -1;
}
```

### 9.10 当前 EventBus 桥接（迁移至 Controller 后移除此小节）

```csharp
/// 当前在 View 中，计划移至 BattleFieldController。
private void OnTurnPhaseChanged(TurnPhaseEvent e)
{
    if (e.Phase != TurnPhase.End) return;

    var ephemeralGroups = _scanGroupToBadge.Keys
        .Where(gid => Model.GetScanArea(gid)?.Type == OverlayType.Ephemeral).ToList();

    var affectedNodeIds = Model.ClearEphemeralAreas();

    foreach (var gid in ephemeralGroups)
    {
        if (_scanGroupToBadge.TryGetValue(gid, out var badgeGo))
        {
            var badge = badgeGo.GetComponent<Badge>();
            badge.OnHovered -= OnBadgeHovered;
            badge.OnExited -= OnBadgeExited;

            var img = badgeGo.GetComponent<Image>();
            float startAlpha = img.color.a;
            img.DOFade(0f, 0.5f).OnComplete(() =>
            {
                img.color = new Color(img.color.r, img.color.g, img.color.b, startAlpha);
                ReturnBadgeToPool(badgeGo);
            });
            _scanGroupToBadge.Remove(gid);
        }
    }

    foreach (var nid in affectedNodeIds)
    {
        RefreshNodeOverlay(nid);
        NodeViews[nid].RefreshVisuals();
    }

    EventBus<OverlayBatchClearedEvent>.Publish(new OverlayBatchClearedEvent
    {
        Type = OverlayType.Ephemeral
    });
}
```

### 9.11 职责边界

**做：** 网格创建；逐节点叠层管理（Set/Clear/Refresh）；Badge 对象池；Badge hover 高亮

**不做（计划）：** 不创建 Model（由 Controller 注入）；不订阅 EventBus；不处理"何时画"的决策

---

## 10. BattleFieldController（MonoBehaviour）— 计划中

**文件（计划）：** `Assets/Scripts/Gameplay/BattleField/BattleFieldController.cs`
**状态：** 暂定，待后续实现
**命名参照：** `CardViewController`

BattleFieldController 是 BattleField 的事件驱动协调层。它解决当前 BattleFieldView 职责混合的问题——外部通过事件触发操作，Controller 监听、解析、驱动 Model + View。

### 10.1 设计动机

当前问题：

| 问题 | 说明 |
|------|------|
| **View 混合逻辑和视觉** | `AddScanOverlay` 既算核心数又画叠层，违反"View 纯被动"的设计目标 |
| **外部直接依赖 View** | 调用方需持有 BattleFieldView 引用、知道 API 签名、自己算覆盖节点 |
| **View 同时是调用方和订阅方** | View 的 API 被外部调用，自身又订阅 TurnPhaseEvent，出入方向混乱 |
| **副作用难扩展** | 探查触发时想加音效/粒子，需改 View 代码或让调用方承担 |

Controller 解决方式：

| 改进 | 说明 |
|------|------|
| **事件驱动输入** | 外部只发事件（如 `ScanEffectEvent`），不依赖 BattleField 任何类型 |
| **逻辑集中在 Controller** | 解析覆盖区域、计算核心数 → Model 操作 → View 刷新 |
| **View 纯被动** | View 只暴露视觉 API，不接触 EventBus，不做逻辑判断 |
| **副作用可插拔** | 音效/粒子/VFX 各自订阅事件，互不耦合 |

### 10.2 架构位置

```
外部系统（CardSystem / TurnSystem / AI）
    │ 发布事件
    ▼
EventBus ──→ BattleFieldController ──→ BattleFieldModel (写数据)
              (事件→逻辑→调度)    │
                                 └─→ BattleFieldView (调视觉 API)
```

Controller **不**被外部直接调用——它是纯事件消费者。它持有的引用方向：

- `BattleFieldModel` — 持有，执行数据操作
- `BattleFieldView` — 持有（通过 SerializeField 绑定），调用视觉 API
- `BoardGeometry` — 静态调用，解析覆盖区域

### 10.3 代码设计

```csharp
namespace Gameplay.BattleField
{
    public class BattleFieldController : MonoBehaviour
    {
        [SerializeField] private BattleFieldView _view;
        [SerializeField] private int _localPlayerId;

        private BattleFieldModel _model;

        // EventBindings
        private EventBinding<ScanEffectEvent> _scanBinding;
        private EventBinding<TurnPhaseEvent> _turnBinding;
        private EventBinding<CorePlacedEvent> _coreBinding;

        #region Unity Lifecycle
        private void Awake()
        {
            _model = new BattleFieldModel();
            _view.Initialize(_model, _localPlayerId);

            _scanBinding = new EventBinding<ScanEffectEvent>(OnScanEffect);
            _turnBinding = new EventBinding<TurnPhaseEvent>(OnTurnPhase);
            _coreBinding = new EventBinding<CorePlacedEvent>(OnCorePlaced);

            EventBus<ScanEffectEvent>.Subscribe(_scanBinding);
            EventBus<TurnPhaseEvent>.Subscribe(_turnBinding);
            EventBus<CorePlacedEvent>.Subscribe(_coreBinding);
        }

        private void OnDestroy()
        {
            EventBus<ScanEffectEvent>.Unsubscribe(_scanBinding);
            EventBus<TurnPhaseEvent>.Unsubscribe(_turnBinding);
            EventBus<CorePlacedEvent>.Unsubscribe(_coreBinding);
        }
        #endregion

        #region Event Handlers
        private void OnScanEffect(ScanEffectEvent e)
        {
            // 1. 解析覆盖节点（Controller 负责"算哪里"）
            NodeModel[] nodes = e.ScanShape switch
            {
                ScanShape.Cross  => BoardGeometry.GetCross(_model.NodeModels, e.Row, e.Col),
                ScanShape.Sector => BoardGeometry.GetSector(_model.NodeModels,
                                        e.RStart, e.CStart, e.REnd, e.CEnd),
                ScanShape.Row    => BoardGeometry.GetRow(_model.NodeModels, e.Row),
                ScanShape.Col    => BoardGeometry.GetColumn(_model.NodeModels, e.Col),
                _                => Array.Empty<NodeModel>()
            };

            if (nodes.Length == 0) return;

            // 2. 数据层（Controller 负责操作 Model）
            int coreCount = _model.CountCoresInNodes(nodes);
            _model.AddScanArea(nodes, e.Type, coreCount);

            // 3. 视觉层（View 只负责"画出来"）
            _view.AddScanOverlay(e.Type, nodes);
        }

        private void OnTurnPhase(TurnPhaseEvent e)
        {
            if (e.Phase != TurnPhase.End) return;

            // 收集 Ephemeral group → Badge 淡出回收
            var affectedNodeIds = _model.ClearEphemeralAreas();
            _view.ClearEphemeralOverlays(affectedNodeIds);

            EventBus<OverlayBatchClearedEvent>.Publish(
                new OverlayBatchClearedEvent { Type = OverlayType.Ephemeral });
        }

        private void OnCorePlaced(CorePlacedEvent e)
        {
            _model.PlaceCore(e.NodeId, new CoreInfo
            {
                OwnerPlayerId = e.OwnerPlayerId,
                CoreId = e.CoreId,
                IsReal = e.IsReal
            });
            _view.NodeViews[e.NodeId].RefreshVisuals();
        }
        #endregion
    }
}
```

### 10.4 需要新增的事件

```csharp
/// 探查/扫描效果触发事件。由卡牌系统发布。
public struct ScanEffectEvent : IEvent
{
    public OverlayType Type;       // Ephemeral / Persistent / Destroyed
    public ScanShape ScanShape;    // Cross / Sector / Row / Col / Neighborhood
    public int Row;                // 中心行（Cross/Row/Neighborhood 用）
    public int Col;                // 中心列（Cross/Col/Neighborhood 用）
    public int RStart, CStart;     // Sector 起止
    public int REnd, CEnd;
}

public enum ScanShape
{
    Cross,
    Sector,
    Row,
    Column,
    Neighborhood
}

/// 核心被放置到节点上。
public struct CorePlacedEvent : IEvent
{
    public int NodeId;
    public int OwnerPlayerId;
    public int CoreId;
    public bool IsReal;
}
```

### 10.5 View 需要新增的纯视觉方法

```csharp
// 以下方法在 BattleFieldView 中新增，供 Controller 调用

/// 清除 Ephemeral 叠层的视觉（Badge 淡出 + 节点叠层刷新）。
/// 仅视觉操作，不接触 Model。
public void ClearEphemeralOverlays(int[] affectedNodeIds)
{
    // 收集 Ephemeral group → Badge 淡出回收
    // 遍历 affectedNodeIds → RefreshNodeOverlay + RefreshVisuals
}
```

### 10.6 调用流程对比

```
当前（直接调用）：
  TestInitiator → _battleFieldView.AddScanOverlay(type, nodes)
                  → View 内部既操作 Model 又更新视觉

计划（事件驱动）：
  CardSystem → EventBus.Publish(ScanEffectEvent{Cross, row=3, col=2})
                  → BattleFieldController.OnScanEffect()
                      → BoardGeometry.GetCross(grid, 3, 2)  → nodes
                      → Model.AddScanArea(nodes, type, count)
                      → View.AddScanOverlay(type, nodes)     // 纯视觉
```

### 10.7 迁移兼容

Controller 实现期间，View 现有 Public API 保持可用。TestInitiator 可继续直接调 View。迁移顺序：

1. 新建 `BattleFieldController.cs`，实现事件订阅骨架
2. 新建 `ScanEffectEvent`，TestInitiator 改为发事件验证 Controller 通路
3. 将 View 中 `OnTurnPhaseChanged` 逻辑移至 Controller
4. 移除 View 中的 EventBus 订阅代码
5. View 的 `AddScanOverlay` 数据层操作移至 Controller（或 View 保留纯视觉版本）

---

## 11. Badge Prefab 规格

### 11.1 结构

```
Badge (RectTransform + Badge脚本)
  ├─ Background (Image, 圆形)
  └─ CountText (TextMeshProUGUI)
```

### 11.2 Badge 脚本

```csharp
public class Badge : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Image _background;
    [SerializeField] private TextMeshProUGUI _countText;

    public int ScanGroupId { get; private set; }
    public event Action<int> OnHovered;  // 传 scanGroupId
    public event Action OnExited;

    public void Initialize(int scanGroupId, OverlayType type, int coreCount)
    {
        ScanGroupId = scanGroupId;
        _background.color = GetBadgeColor(type);
        _countText.text = coreCount > 0 ? $"x{coreCount}" : "";
        gameObject.SetActive(coreCount > 0);
    }

    public void UpdateCount(int coreCount)
    {
        _countText.text = $"x{coreCount}";
        gameObject.SetActive(coreCount > 0);
    }

    private static Color GetBadgeColor(OverlayType type) => type switch
    {
        OverlayType.Ephemeral => new Color(1f, 0.9f, 0.3f),
        OverlayType.Persistent => new Color(0.3f, 0.9f, 0.3f),
        OverlayType.Destroyed => new Color(0.9f, 0.2f, 0.2f),
        _ => Color.gray
    };

    public void OnPointerEnter(PointerEventData e) => OnHovered?.Invoke(ScanGroupId);
    public void OnPointerExit(PointerEventData e) => OnExited?.Invoke();
}
```

### 11.3 视觉规格

| 属性 | 值 |
|------|-----|
| 尺寸 | 48×48 Canvas 像素 |
| 背景 | 圆形 Image，颜色 = OverlayType 映射色 |
| 文字 | TextMeshPro，居中，"×N" 格式 |
| 弹性弹出 | `DOPunchScale(1.3f, 0.3f)` — 由 BattleFieldView 在实例化后调用 |

---

## 12. EventBus 事件

所有事件定义在 `Assets/Scripts/Utils/EventBus/Events.cs`：

### 12.1 已实现

```csharp
public struct NodeClickedEvent : IEvent { public int NodeId; }

public struct NodeDestroyedEvent : IEvent
{
    public int NodeId;
    public bool HitCore;
}

public struct OverlayAddedEvent : IEvent
{
    public int ScanGroupId;
    public OverlayType Type;
    public int CoreCount;
    public int[] NodeIds;
}

public struct OverlayBatchClearedEvent : IEvent
{
    public OverlayType Type;
}

public struct TurnPhaseEvent : IEvent { public TurnPhase Phase; }

public enum TurnPhase { Intent, Draw, Play, EnemyTurn, End }
```

### 12.2 计划新增（配合 BattleFieldController）

```csharp
public struct ScanEffectEvent : IEvent
{
    public OverlayType Type;
    public ScanShape ScanShape;
    public int Row, Col;
    public int RStart, CStart, REnd, CEnd;
}

public enum ScanShape { Cross, Sector, Row, Column, Neighborhood }

public struct CorePlacedEvent : IEvent
{
    public int NodeId;
    public int OwnerPlayerId;
    public int CoreId;
    public bool IsReal;
}
```

---

## 13. 核心流程时序

### 13.1 扫描效果触发（当前实现 — 直接调用）

```
扫描效果触发（CardSystem / 测试脚本）
    │
    │  调 BoardGeometry.GetCross(grid, row, col) → 覆盖节点列表
    │
    └─→ BattleFieldView.AddScanOverlay(Ephemeral, nodes)
            ├─→ Model.CountCoresInNodes(nodes) → coreCount
            ├─→ Model.AddScanArea(nodes, type, coreCount)
            ├─→ 遍历 → NodeView.SetOverlayImage(sprite, color)
            ├─→ GetBadgeFromPool() → Badge 初始化 + 弹性弹出
            └─→ EventBus<OverlayAddedEvent>.Publish(...)
```

### 13.2 扫描效果触发（计划实现 — 事件驱动）

```
CardSystem
    │
    │  EventBus.Publish(ScanEffectEvent{Cross, row=3, col=2})
    │
    └─→ BattleFieldController.OnScanEffect(e)
            ├─→ BoardGeometry.GetCross(grid, e.Row, e.Col) → nodes
            ├─→ Model.CountCoresInNodes(nodes) → coreCount
            ├─→ Model.AddScanArea(nodes, e.Type, coreCount)
            └─→ View.AddScanOverlay(e.Type, nodes)   // 纯视觉
                    ├─→ 遍历 → NodeView.SetOverlayImage(sprite, color)
                    ├─→ GetBadgeFromPool() → Badge 初始化 + 弹性弹出
                    └─→ EventBus<OverlayAddedEvent>.Publish(...)
```

### 13.3 回合结束 — Ephemeral 清除

```
TurnPhaseEvent(End)
    │
    │  当前：BattleFieldView 自己订阅处理
    │  计划：BattleFieldController.OnTurnPhase()
    │
    └─→ Model.ClearEphemeralAreas() → affectedNodeIds
        └─→ View.ClearEphemeralOverlays(affectedNodeIds)
                ├─→ Badge Image.DOFade(0, 0.5s) → ReturnBadgeToPool
                ├─→ 遍历 → RefreshNodeOverlay + RefreshVisuals
                └─→ EventBus<OverlayBatchClearedEvent>.Publish(Ephemeral)
```

### 13.4 Badge 悬停 → 同组高亮

```
鼠标悬停 Badge
    │  Badge.OnPointerEnter() → OnHovered?.Invoke(scanGroupId)
    │
    └─→ BattleFieldView.OnBadgeHovered(scanGroupId)   // 纯视觉，保留在 View
            ├─→ Model.GetNodesByScanGroup(scanGroupId)  // 只读查询
            ├─→ 遍历 → NodeView.SetOverlayImage(sprite, color)
            └─→ 记录到 _hoverHighlightedNodeIds
```

---

## 14. 接口契约

### 14.1 当前：外部直接调用 BattleFieldView

```
CardSystem / TestScript
    → BoardGeometry.GetCross(grid, row, col)              // 计算覆盖节点
    → BattleFieldView.AddScanOverlay(type, nodes)          // 直接入口
```

外部不直接调 BattleFieldModel.AddScanArea——由 BattleFieldView 在内部调用。

### 14.2 计划：事件驱动，外部不接触 BattleField

```
CardSystem
    → EventBus.Publish(ScanEffectEvent{...})               // 唯一出口
        → BattleFieldController 监听 → 解析 + Model + View

TurnSystem
    → EventBus.Publish(TurnPhaseEvent{End})                // 唯一出口
        → BattleFieldController 监听 → Model + View

CorePlacement
    → EventBus.Publish(CorePlacedEvent{...})               // 唯一出口
        → BattleFieldController 监听 → Model + View
```

### 14.3 与 TargetSelector

```
NodeView.OnEnable  → TargetSelector.Instance.RegisterView(nodeId, this)
NodeView.OnDisable → TargetSelector.Instance.UnregisterView(nodeId)
NodeView.OnPointerEnter/Click → TargetSelector.Instance.OnTargetHovered/Clicked(nodeId)
```

此路径不受 Controller 影响——它是节点级别的输入处理，NodeView 自行管理。

---

## 15. File Map

### 15.1 已实现

| Action | File |
|--------|------|
| **New** | `Assets/Scripts/Gameplay/BattleField/OverlayType.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BoardGeometry.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Node/NodeModel.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Node/NodeView.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldModel.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Badge.cs` |
| **Extend** | `Assets/Scripts/Utils/EventBus/Events.cs` |

### 15.2 计划中

| Action | File | 状态 |
|--------|------|------|
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldController.cs` | 暂定 |
| **Extend** | `Assets/Scripts/Utils/EventBus/Events.cs` | 新增 ScanEffectEvent、CorePlacedEvent、ScanShape |

### 15.3 目录结构

```
Assets/Scripts/Gameplay/BattleField/
  ├── OverlayType.cs              （枚举 + CoreInfo + ScanAreaData）
  ├── BoardGeometry.cs            （静态几何工具类）
  ├── BattleFieldModel.cs         （纯 C# 数据模型）
  ├── BattleFieldView.cs          （Mono 纯被动视觉层）
  ├── BattleFieldController.cs    （Mono 事件驱动协调层 — 计划中）
  ├── Badge.cs                    （徽章 Prefab 脚本）
  └── Node/
      ├── NodeModel.cs            （纯 C# 节点数据）
      └── NodeView.cs             （Mono 3 层渲染 + 输入）
```

---

## 变更日志

| 日期 | 变更 |
|------|------|
| 2026-07-27 | v1.0：两层四类，NodeModel 自管理叠层 |
| 2026-07-27 | v2.0：叠层上移。NodeView 极简化，OverlayVisual 集中到 BattleFieldView，Badge 独立 Prefab，ScanAreaData 集中在 BattleFieldModel |
| 2026-08-06 | v2.1：移除 InteractionMode（统一委托 TargetSelector）；新增 BoardGeometry 静态工具类（几何计算从 Model 分离）；NodeView 改为 3 层渲染（base + core icon + overlay），无独立 destroy icon / highlight border；叠层改为逐节点 SetOverlayImage 方式（移除独立 OverlayVisual GameObject）；Badge 引入对象池；CoreInfo 归入 OverlayType.cs；NodeModel 方法 MarkDetected/MarkDestroyed 改为 SetDetected/SetDestroyed(bool) |
| 2026-08-06 | v2.2：新增 §10 BattleFieldController 计划设计（事件驱动协调层，与 CardViewController 命名一致）；补充当前 → 计划的架构对比图；定义迁移路径（两步走）；新增 ScanEffectEvent / CorePlacedEvent 事件规划；View API 标注当前/计划差异；更新接口契约为事件驱动模式 |
