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
**版本：** v3.0
**状态：** Draft
**最后更新：** 2026-08-06

---

## 1. 概述

本文档定义 BattleField（5×5 棋盘）的完整代码架构。设计目标：

- **NodeModel（纯 C#）** 只含节点自身数据（核心、摧毁状态、侦测状态），不接触叠层
- **NodeView（Mono）** 3 层渲染：底色 Image + 核心图标 Image + 叠层 Image（仅用于 Badge hover 高亮）。叠层区域视觉由独立的 `ScanAreaOverlay` Prefab 实例化实现
- **BattleFieldModel（纯 C#）** 集中管理 ScanAreaData、NodeModel[]、扫描区域计算、核心操作
- **BattleFieldView（Mono）** 纯被动视觉层：网格创建、叠层绘制（通过 `ScanAreaOverlay` 逐节点实例化 + 对象池）、Badge 实例化与对象池、Badge hover 高亮
- **BattleFieldConfig（ScriptableObject）** 集中管理所有可配置参数：Grid 尺寸、Cell 大小/间距、GridOrigin、Overlay Sprite/Color
- **ScanAreaOverlay（Mono）** 单个节点叠层的视觉组件：持有 Image + CanvasGroup，由 BattleFieldView 对象池管理
- **BattleFieldController（Mono，计划中）** 事件驱动协调层：监听游戏事件、解析覆盖区域、驱动 Model 更新 + View 刷新
- **BoardGeometry（静态类）** 棋盘几何计算（GetNeighborhood、GetCross 等），独立于 Model 和 View

### Public API 速查

| 类 | 公共方法 / 属性 | 说明 |
|----|----------------|------|
| **BattleFieldModel** | `NodeModels` | NodeModel 数组（只读） |
| | `GetNode(id)` / `GetNodes(ids)` | 按 ID 获取节点 |
| | `GetNodesByScanGroup(gid)` | 获取扫描组覆盖的节点 |
| | `GetScanArea(gid)` / `GetEffectiveOverlay(nodeId)` | 扫描区域查询 / 叠层优先级解析 |
| | `CountCoresInNodes(nodes)` / `GetCentroid(nodes)` | 核心统计 / 几何重心 |
| | `PlaceCore(nodeId, core)` / `MoveCore(...)` / `RemoveCore(nodeId, coreId)` | 核心操作 |
| | `AddScanArea(nodes, type, coreCount)` | 添加扫描区域（返回 scanGroupId + affectedNodeIds） |
| | `ClearEphemeralAreas()` / `ClearAreas(type)` | 清除扫描区域（返回 affectedNodeIds） |
| | `ResetAll()` | 重置全部数据 |
| **BattleFieldView** | `Model` / `NodeViews` | 数据模型 / 所有 NodeView 引用 |
| | `AddScanOverlay(type, nodes)` | 添加扫描叠层（视觉 + 数据，当前兼任） |
| | `SetNodeOverlay(nodeId, type)` / `ClearNodeOverlay(nodeId)` / `RefreshNodeOverlay(nodeId)` | 单节点叠层管理（Badge hover 用） |
| **NodeModel** | `NodeId` / `Row` / `Col` | 位置标识 |
| | `InfoState` / `IsDestroyed` | 状态 |
| | `Cores` / `HasRealCore` / `TotalCoreCount` / `HasAnyCore` | 核心查询 |
| | `AddCore(...)` / `RemoveCore(coreId)` / `FindCore(coreId)` | 核心修改（由 BattleFieldModel 调用） |
| | `SetDetected(bool)` / `SetDestroyed(bool)` | 状态修改（由 BattleFieldModel 调用） |
| **NodeView** | `Model` / `SetViewingPlayerId(id)` | 数据绑定 |
| | `SetOverlayImage(sprite, color)` | 叠层 Image setter（Badge hover 用） |
| | `SetHighlight(state)` / `ShowGroupOutline(bool)` | 高亮控制 |
| | `RefreshVisuals()` | 根据 Model 刷新底色 + 核心图标 |
| | `SetInteractable(bool)` | 启用/禁用点击 |
| **BoardGeometry** | `GridRows` / `GridCols` / `CellCount` | 静态可注入属性（默认 5/5/25） |
| | `RowColToId(r,c)` / `IdToRowCol(id)` | 坐标转换 |
| | `GetNeighborhood` / `GetCross` / `GetSector` / `GetRow` / `GetColumn` / `GetPath` | 区域查询 |
| **BattleFieldConfig** | `GridRows` / `GridCols` | 棋盘尺寸（默认 5） |
| | `CellSize` / `CellSpacing` / `GridOrigin` | 布局参数 |
| | `PencilStrokeSprite` / `SolidOverlaySprite` / `DestroyedSprite` | 叠层 Sprite |
| | `EphemeralOverlayColor` / `PersistentOverlayColor` / `DestroyedOverlayColor` | 叠层颜色 |

### 核心设计决策

**叠层是面积概念，不是节点属性。** GDD 中的"铅笔划痕"是画在扫描覆盖区域上的。叠层数据（ScanAreaData）集中存于 BattleFieldModel，不散落在 NodeModel。叠层视觉通过独立的 `ScanAreaOverlay` Prefab 逐节点实例化，由 BattleFieldView 对象池管理。

**几何计算独立为 BoardGeometry 静态类。** 棋盘坐标转换、邻域/十字/扇区/行列/路径查询是纯数学计算，与 Model 的数据状态无关。

**配置集中为 ScriptableObject。** 所有布局参数（GridRows/Cols、CellSize/Spacing、GridOrigin、Overlay Sprite/Color）集中到 `BattleFieldConfig`，BattleFieldView 和 BoardGeometry 从 Config 读取。

**事件驱动解耦（计划中）。** 外部系统不直接调用 BattleFieldView，而是发布事件。BattleFieldController 监听事件、解析区域、驱动 View。

### 架构总览（当前实现）

```
                       ┌─────────────────────┐
                       │    EventBus (L1)     │
                       │  TurnPhaseEvent      │
                       │  NodeClickedEvent    │
                       └──────┬──────────────┘
                              │ 订阅
                       ┌──────▼─────────────────────────────┐
                       │  BattleFieldView (Mono)             │ ← 协调层（临时兼任逻辑+视觉）
                       │  ┌───────────────────────────────┐ │
                       │  │ 网格布局 / NodeView[]          │ │
                       │  │ ScanAreaOverlay 逐节点实例化    │ │
                       │  │   + 对象池                     │ │
                       │  │ Badge Prefab + 对象池          │ │
                       │  │ Badge hover → overlay alpha    │ │
                       │  │   + ShowGroupOutline           │ │
                       │  │ EventBus 桥接                  │ │
                       │  └───────────────────────────────┘ │
                       └──┬──────────────┬──────────────────┘
                          │ 查询/操作    │ 持有 + 管理
             ┌────────────▼──┐    ┌──────▼──────────────────────┐
             │BattleFieldModel│    │  BattleFieldConfig (SO)     │
             │ (纯 C#)        │    │  GridRows/Cols, CellSize,   │
             │ ┌────────────┐ │    │  CellSpacing, GridOrigin,   │
             │ │NodeModel[] │ │    │  Overlay Sprites/Colors     │
             │ │ScanAreaData│ │    └─────────────────────────────┘
             │ │  Dict      │ │
             │ │核心放置/移动│ │    ┌──────────────────────────┐
             │ └────────────┘ │    │  NodeView[25]             │
             └────────────────┘    │  (Mono，3 层)             │
                                   │  底色 / 核心图标           │
              ┌──────────────────┐ │  叠层 Image (hover 用)    │
              │  BoardGeometry   │ │  实现 ITargetView         │
              │  (静态工具类)     │ │  注册 TargetSelector      │
              │  GridRows/Cols   │ └──────────────────────────┘
              │  GetNeighborhood │
              │  GetCross / Row  │ ┌──────────────────────────┐
              │  Col / Sector    │ │  ScanAreaOverlay[] (池)   │
              │  GetPath         │ │  Image + CanvasGroup      │
              └──────────────────┘ │  逐节点叠层视觉            │
                                   └──────────────────────────┘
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
public NodeModel(int nodeId, int gridCols)
{
    NodeId = nodeId;
    Row = nodeId / gridCols;
    Col = nodeId % gridCols;
}
```

行/列由 nodeId 和 gridCols 自动推导，不再硬编码 `/5 %5`。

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

### 7.1 静态属性

```csharp
public static int GridRows { get; set; } = 5;
public static int GridCols { get; set; } = 5;
public static int CellCount => GridRows * GridCols;
```

由 `BattleFieldView.Awake` 在初始化时从 Config 注入。默认值 5 保证测试环境下不注入也能工作。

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
public NodeModel[] NodeModels { get; }                   // 长度 = GridRows * GridCols
private readonly int _gridRows;
private readonly int _gridCols;
private Dictionary<int, ScanAreaData> _scanAreas;        // scanGroupId → ScanAreaData
private Dictionary<int, List<int>> _nodeToScanGroups;    // nodeId → scanGroupId 列表（反向索引）
private int _nextScanGroupId = 1;
```

### 8.2 构造函数

```csharp
public BattleFieldModel(BattleFieldConfig config)
{
    _gridRows = config.GridRows;
    _gridCols = config.GridCols;
    int count = _gridRows * _gridCols;
    NodeModels = new NodeModel[count];
    for (int i = 0; i < count; i++)
        NodeModels[i] = new NodeModel(i, _gridCols);
}
```

接收 Config 以确定棋盘尺寸，传递给 NodeModel 构造。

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

> **当前状态：** View 临时兼任了部分逻辑（§3.1）。计划中逻辑判断和 EventBus 订阅将移至 BattleFieldController。

### 9.1 SerializeField

```csharp
[SerializeField] private BattleFieldConfig _config;          // SO 配置（Grid/Layout/Overlay）
[SerializeField] private GameObject _nodePrefab;             // NodeView Prefab
[SerializeField] private GameObject _badgePrefab;            // Badge Prefab
[SerializeField] private GameObject _scanOverlayPrefab;      // ScanAreaOverlay Prefab
[SerializeField] private RectTransform _gridContainer;       // 网格容器
[SerializeField] private int _localPlayerId;
```

布局参数（CellSize、GridOrigin 等）、叠层 Sprite/Color 不再作为 SerializeField，改为从 `_config` 读取。

### 9.2 运行时数据

```csharp
public BattleFieldModel Model { get; private set; }
public NodeView[] NodeViews { get; private set; }

// Badge 对象池 + scanGroup 索引
private readonly Dictionary<int, GameObject> _scanGroupToBadge = new();
private readonly Queue<GameObject> _badgePool = new();

// ScanAreaOverlay 对象池 + scanGroup 索引
private readonly Dictionary<int, List<ScanAreaOverlay>> _scanGroupToOverlay = new();
private readonly Queue<ScanAreaOverlay> _overlayPool = new();

// Badge hover 高亮
private int _currentOutlinedGroupId = -1;

// 当前：View 自己订阅（迁移至 Controller 后移除）
private EventBinding<TurnPhaseEvent> _turnPhaseBinding;
```

### 9.3 生命周期

```csharp
private void Awake()
{
    // 1. 注入 BoardGeometry 全局参数
    BoardGeometry.GridRows = _config.GridRows;
    BoardGeometry.GridCols = _config.GridCols;

    // 2. 创建 Model
    Model = new BattleFieldModel(_config);
    int cellCount = _config.GridRows * _config.GridCols;
    NodeViews = new NodeView[cellCount];

    // 3. 创建网格（位置从 Config 读取）
    for (int row = 0; row < _config.GridRows; row++)
        for (int col = 0; col < _config.GridCols; col++)
        {
            int nodeId = BoardGeometry.RowColToId(row, col);
            var go = Instantiate(_nodePrefab, _gridContainer);
            var view = go.GetComponent<NodeView>();

            float x = _config.GridOrigin.x + col * (_config.CellSize + _config.CellSpacing);
            float y = _config.GridOrigin.y - row * (_config.CellSize + _config.CellSpacing);
            (go.transform as RectTransform).anchoredPosition = new Vector2(x, y);

            view.Model = Model.GetNode(nodeId);
            view.SetViewingPlayerId(_localPlayerId);
            NodeViews[nodeId] = view;
        }

    // 4. 订阅事件（迁移至 Controller 后移除）
    _turnPhaseBinding = new EventBinding<TurnPhaseEvent>(OnTurnPhaseChanged);
    EventBus<TurnPhaseEvent>.Subscribe(_turnPhaseBinding);
}
```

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

### 9.5 叠层视觉管理

叠层视觉分为两个独立路径：

| 路径 | 使用场景 | 机制 |
|------|----------|------|
| Scan 叠层 | `AddScanOverlay` | 每个选中节点实例化一个 `ScanAreaOverlay`，以 `(CellSize, CellSize)` 精准覆盖该节点。同一 scanGroup 的 overlay 存为 List，统一管理 |
| Badge hover 高亮 | `OnBadgeHovered` / `ClearBadgeHighlight` | 不操作独立 overlay，而是调整该 scanGroup 的 overlay alpha + 调用 `NodeView.ShowGroupOutline` |

```csharp
// 单节点叠层管理（Badge hover 高亮用，不参与 Scan 流程）
public void SetNodeOverlay(int nodeId, OverlayType type)
public void ClearNodeOverlay(int nodeId)
public void RefreshNodeOverlay(int nodeId)
```

### 9.6 核心接口：添加扫描叠层

```csharp
public int AddScanOverlay(OverlayType type, NodeModel[] nodes)
{
    // 1. 数据层（当前在 View，计划移至 Controller）
    int coreCount = Model.CountCoresInNodes(nodes);
    var (scanGroupId, affectedNodeIds) = Model.AddScanArea(nodes, type, coreCount);

    // 2. 视觉层：每个选中节点实例化一个 ScanAreaOverlay
    Sprite sprite = GetOverlaySpriteByType(type);
    Color color = GetOverlayColorByType(type);
    float cellSize = _config.CellSize;

    var overlays = new List<ScanAreaOverlay>();
    foreach (var n in nodes)
    {
        var overlay = GetOverlayFromPool();
        overlay.Setup(sprite, color,
            GridToCanvasPos(n.Row, n.Col),
            new Vector2(cellSize, cellSize));
        overlays.Add(overlay);
    }
    _scanGroupToOverlay[scanGroupId] = overlays;

    // 3. Badge：放置在 centroid 位置
    var (centroidRow, centroidCol) = Model.GetCentroid(nodes);
    var badgeGo = GetBadgeFromPool();
    var badge = badgeGo.GetComponent<Badge>();
    badge.Initialize(scanGroupId, type, coreCount);
    badge.OnHovered += OnBadgeHovered;
    badge.OnExited += OnBadgeExited;
    (badgeGo.transform as RectTransform).anchoredPosition = GridToCanvasPos(centroidRow, centroidCol);
    _scanGroupToBadge[scanGroupId] = badgeGo;

    // 4. 弹性弹出 + 发布事件
    badgeGo.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);
    EventBus<OverlayAddedEvent>.Publish(new OverlayAddedEvent { ... });

    return scanGroupId;
}

public int AddScanOverlay(OverlayType type, int[] nodeIds);  // 重载
```

### 9.7 叠层视觉映射（从 Config 读取）

```csharp
private Sprite GetOverlaySpriteByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _config.PencilStrokeSprite,
    OverlayType.Persistent => _config.SolidOverlaySprite,
    OverlayType.Destroyed => _config.DestroyedSprite,
    _ => null
};

private Color GetOverlayColorByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _config.EphemeralOverlayColor,
    OverlayType.Persistent => _config.PersistentOverlayColor,
    OverlayType.Destroyed => _config.DestroyedOverlayColor,
    _ => Color.clear
};

private Vector2 GridToCanvasPos(float row, float col)
{
    return _config.GridOrigin + new Vector2(
        col * (_config.CellSize + _config.CellSpacing),
        -row * (_config.CellSize + _config.CellSpacing));
}
```

### 9.8 Badge 对象池

```csharp
private GameObject GetBadgeFromPool()
{
    if (_badgePool.Count > 0) { var go = _badgePool.Dequeue(); go.SetActive(true); return go; }
    return Instantiate(_badgePrefab, _gridContainer);
}

private void ReturnBadgeToPool(GameObject go)
{
    go.SetActive(false);
    _badgePool.Enqueue(go);
}
```

### 9.9 ScanAreaOverlay 对象池

```csharp
private ScanAreaOverlay GetOverlayFromPool()
{
    if (_overlayPool.Count > 0)
    {
        var o = _overlayPool.Dequeue();
        o.gameObject.SetActive(true);
        o.CanvasGroup.alpha = 1f;
        return o;
    }
    return Instantiate(_scanOverlayPrefab, _gridContainer).GetComponent<ScanAreaOverlay>();
}

private void ReturnOverlayToPool(ScanAreaOverlay overlay)
{
    overlay.gameObject.SetActive(false);
    _overlayPool.Enqueue(overlay);
}
```

### 9.10 Badge 悬停高亮

悬停时：该 scanGroup 的所有 overlay alpha → 0.85f + 节点 `ShowGroupOutline(true)`。离开时反向恢复。

```csharp
private void OnBadgeHovered(int scanGroupId)
{
    if (scanGroupId == _currentOutlinedGroupId) return;
    ClearBadgeHighlight();
    _currentOutlinedGroupId = scanGroupId;

    if (_scanGroupToOverlay.TryGetValue(scanGroupId, out var overlays))
        foreach (var o in overlays) o.CanvasGroup.alpha = 0.85f;

    foreach (var node in Model.GetNodesByScanGroup(scanGroupId))
        NodeViews[node.NodeId].ShowGroupOutline(true);
}

private void OnBadgeExited() => ClearBadgeHighlight();

private void ClearBadgeHighlight()
{
    if (_currentOutlinedGroupId >= 0 && _scanGroupToOverlay.TryGetValue(_currentOutlinedGroupId, out var overlays))
        foreach (var o in overlays) o.CanvasGroup.alpha = 1f;

    var groupNodes = _currentOutlinedGroupId >= 0
        ? Model.GetNodesByScanGroup(_currentOutlinedGroupId) : null;
    if (groupNodes != null)
        foreach (var node in groupNodes) NodeViews[node.NodeId].ShowGroupOutline(false);

    _currentOutlinedGroupId = -1;
}
```

### 9.11 EventBus 桥接：回合结束清除 Ephemeral

```csharp
private void OnTurnPhaseChanged(TurnPhaseEvent e)
{
    if (e.Phase != TurnPhase.End) return;

    // 收集 Ephemeral group（数据清除前）
    var ephemeralGroups = new List<int>();
    foreach (var (gid, _) in _scanGroupToBadge)
        if (Model.GetScanArea(gid)?.Type == OverlayType.Ephemeral)
            ephemeralGroups.Add(gid);

    ClearBadgeHighlight();
    var affectedNodeIds = Model.ClearEphemeralAreas();

    foreach (var gid in ephemeralGroups)
    {
        // Badge 淡出 + 回收
        if (_scanGroupToBadge.TryGetValue(gid, out var badgeGo)) { /* DOFade → ReturnBadgeToPool */ }
        // ScanAreaOverlay 淡出 + 回收
        if (_scanGroupToOverlay.TryGetValue(gid, out var overlays))
        {
            foreach (var o in overlays) o.CanvasGroup.DOFade(0f, 0.5f).OnComplete(() => ReturnOverlayToPool(o));
            _scanGroupToOverlay.Remove(gid);
        }
    }

    foreach (var nid in affectedNodeIds) NodeViews[nid].RefreshVisuals();
    EventBus<OverlayBatchClearedEvent>.Publish(new OverlayBatchClearedEvent { Type = OverlayType.Ephemeral });
}
```

### 9.12 职责边界

**做：** 网格创建；ScanAreaOverlay 逐节点实例化 + 对象池；Badge 对象池；Badge hover 高亮（overlay alpha + group outline）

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
        gameObject.SetActive(coreCount > 0);  // 核心数为 0 时隐藏 Badge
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
            ├─→ 遍历 nodes → GetOverlayFromPool()
            │     └─→ ScanAreaOverlay.Setup(sprite, color, GridToCanvasPos(row,col), cellSize)
            ├─→ GetBadgeFromPool() → Badge 初始化 (coreCount>0 才显示) + 弹性弹出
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
                    ├─→ 遍历 nodes → ScanAreaOverlay.Setup(pos, cellSize)
                    ├─→ Badge 初始化 + 弹性弹出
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
        └─→ 遍历 Ephemeral groups
                ├─→ ScanAreaOverlay.CanvasGroup.DOFade(0, 0.5s) → ReturnOverlayToPool
                ├─→ Badge Image.DOFade(0, 0.5s) → ReturnBadgeToPool
                └─→ EventBus<OverlayBatchClearedEvent>.Publish(Ephemeral)
            └─→ 遍历 affectedNodeIds → NodeView.RefreshVisuals()
```

### 13.4 Badge 悬停 → 同组高亮

```
鼠标悬停 Badge
    │  Badge.OnPointerEnter() → OnHovered?.Invoke(scanGroupId)
    │
    └─→ BattleFieldView.OnBadgeHovered(scanGroupId)   // 纯视觉，保留在 View
            ├─→ 该 scanGroup 的 overlay alpha → 0.85f
            └─→ 遍历 groupNodes → NodeView.ShowGroupOutline(true)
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
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldConfig.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldModel.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/ScanAreaOverlay.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Badge.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Node/NodeModel.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Node/NodeView.cs` |
| **New** | `Assets/Settings/BattleFieldConfig.asset` |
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
  ├── BattleFieldConfig.cs        （SO 配置：Grid / Layout / Overlay Visuals）
  ├── BattleFieldModel.cs         （纯 C# 数据模型）
  ├── BattleFieldView.cs          （Mono 视觉层 + 对象池）
  ├── ScanAreaOverlay.cs          （Mono 单节点叠层视觉组件）
  ├── BattleFieldController.cs    （Mono 事件驱动协调层 — 计划中）
  ├── Badge.cs                    （徽章 Prefab 脚本）
  └── Node/
      ├── NodeModel.cs            （纯 C# 节点数据）
      └── NodeView.cs             （Mono 3 层渲染 + 输入）

Assets/Settings/
  └── BattleFieldConfig.asset     （默认配置资源）
```

---

## 16. BattleFieldConfig（ScriptableObject）— 已实现

**文件：** `Assets/Scripts/Gameplay/BattleField/BattleFieldConfig.cs`
**状态：** 已实现

### 16.1 设计动机

当前 BattleFieldView 的布局参数分散在 SerializeField 中：

| 参数 | 当前位置 | 问题 |
|------|----------|------|
| `_cellSize = 120f` | BattleFieldView | 硬编码默认值，调整需改 Prefab |
| `_gridOrigin = (-240, 180)` | BattleFieldView | 与 cellSize 隐含耦合（origin 恰好 = `-(cellSize * 2), cellSize * 1.5`），改一个不改另一个会错位 |
| `GridSize = 5` | BoardGeometry（const） | 写死在静态类中，BattleFieldModel 也写死 `new NodeModel[25]` |
| Overlay sprites × 3 | BattleFieldView | 视觉资源配置与布局参数混在同一组件 |

**目标：** 将所有可配置的布局参数集中到一个 `BattleFieldConfig : ScriptableObject` 中。BattleFieldView 和 BoardGeometry 改为从 Config 读取，而非各自持有 hardcoded 值。

### 16.2 Config 字段设计

```csharp
// Assets/Scripts/Gameplay/BattleField/BattleFieldConfig.cs
using UnityEngine;

namespace Gameplay.BattleField
{
    [CreateAssetMenu(menuName = "Cognitive Shot/BattleField Config", fileName = "BattleFieldConfig")]
    public class BattleFieldConfig : ScriptableObject
    {
        [Header("Grid")]
        [Tooltip("棋盘行数")]
        public int GridRows = 5;

        [Tooltip("棋盘列数")]
        public int GridCols = 5;

        [Header("Layout")]
        [Tooltip("每个格子的边长（Canvas 像素）")]
        public float CellSize = 120f;

        [Tooltip("格子之间的间距（Canvas 像素）")]
        public float CellSpacing = 0f;

        [Tooltip("原点 (0,0) 格子的 anchoredPosition（Canvas 像素）")]
        public Vector2 GridOrigin = new Vector2(-240f, 180f);

        [Header("Overlay Visuals")]
        public Sprite PencilStrokeSprite;
        public Sprite SolidOverlaySprite;
        public Sprite DestroyedSprite;

        public Color EphemeralOverlayColor = new Color(1f, 1f, 0.6f, 0.4f);
        public Color PersistentOverlayColor = new Color(0.4f, 1f, 0.4f, 0.3f);
        public Color DestroyedOverlayColor = new Color(1f, 0.2f, 0.2f, 0.6f);
    }
}
```

**字段分类及理由：**

| 字段 | 理由 |
|------|------|
| `GridRows` / `GridCols` | 替代 `BoardGeometry.GridSize` 和 BattleFieldModel 中各处硬编码的 `5` / `25`。当前固定 5×5，但作为配置项可读性更好，且 BoardGeometry 可支持非正方形棋盘 |
| `CellSize` | 已有参数，从 View 迁移到 Config |
| `CellSpacing` | **新增。** 当前无间距——单元格紧贴排列（`col * cellSize`）。加入间距后位置计算变为 `col * (cellSize + spacing)`，便于未来调整格子密度 |
| `GridOrigin` | 已有参数，从 View 迁移到 Config |
| Overlay sprites × 3 | 已有参数，从 View 迁移到 Config。这些是数据（哪个类型对应哪个 sprite），不是 View 状态 |
| Overlay colors × 3 | 已有参数，从 View 迁移到 Config |

**不放入 Config 的内容：**

| 内容 | 留在何处 | 理由 |
|------|----------|------|
| `_nodePrefab` | BattleFieldView SerializeField | Prefab 引用是场景/组件绑定关系，不是配置数据 |
| `_badgePrefab` | BattleFieldView SerializeField | 同上 |
| `_gridContainer` | BattleFieldView SerializeField | 场景层级结构引用 |
| `_localPlayerId` | BattleFieldView（计划中由 Controller 传入） | 运行时状态，不是静态配置 |
| NodeView 的颜色常量（`_undetectedColor` 等） | NodeView SerializeField | 属于 NodeView 自身的视觉风格，不属于棋盘布局 |

### 16.3 消费方变更

**BoardGeometry — 从 const 改为实例方法（或接收参数）：**

当前 `BoardGeometry` 是静态类，`GridSize` 是 `const`。引入 Config 后有两种方案：

| 方案 | 描述 | 取舍 |
|------|------|------|
| **A: 静态属性注入** | `BoardGeometry.GridSize` 改为 `static int` 属性，由 BattleFieldView.Awake 在初始化时设置 | 最小改动，但隐式全局状态，多棋盘场景不安全 |
| **B: 参数化** | 所有 BoardGeometry 方法增加 `(int gridRows, int gridCols)` 参数 | 纯函数，无状态，但签名变长 |

**推荐方案 A**（当前项目只有单个 5×5 棋盘，多棋盘场景不在规划中）。注入点在 BattleFieldView.Awake（或未来的 Controller）：

```csharp
// BoardGeometry 改为：
public static int GridRows { get; set; } = 5;
public static int GridCols { get; set; } = 5;
public static int CellCount => GridRows * GridCols;
```

**BattleFieldModel — 读取 Config：**

```csharp
// 构造函数改为接收 Config：
public BattleFieldModel(BattleFieldConfig config)
{
    int count = config.GridRows * config.GridCols;
    NodeModels = new NodeModel[count];
    for (int i = 0; i < count; i++)
        NodeModels[i] = new NodeModel(i, config.GridCols);
}

// NodeModel 构造函数改为接收 gridCols（不再硬编码 /5 %5）：
public NodeModel(int nodeId, int gridCols)
{
    NodeId = nodeId;
    Row = nodeId / gridCols;
    Col = nodeId % gridCols;
}
```

**BattleFieldView — 读取 Config + 注入 BoardGeometry：**

```csharp
[SerializeField] private BattleFieldConfig _config;

private void Awake()
{
    // 注入全局几何参数
    BoardGeometry.GridRows = _config.GridRows;
    BoardGeometry.GridCols = _config.GridCols;

    Model = new BattleFieldModel(_config);
    NodeViews = new NodeView[_config.GridRows * _config.GridCols];

    for (int row = 0; row < _config.GridRows; row++)
        for (int col = 0; col < _config.GridCols; col++)
        {
            int nodeId = row * _config.GridCols + col;
            var go = Instantiate(_nodePrefab, _gridContainer);
            var view = go.GetComponent<NodeView>();

            float x = _config.GridOrigin.x + col * (_config.CellSize + _config.CellSpacing);
            float y = _config.GridOrigin.y - row * (_config.CellSize + _config.CellSpacing);
            (go.transform as RectTransform).anchoredPosition = new Vector2(x, y);

            view.Model = Model.GetNode(nodeId);
            view.SetViewingPlayerId(_localPlayerId);
            NodeViews[nodeId] = view;
        }
    // ...
}
```

**BattleFieldView 移除的 SerializeField：**

移除项：`_cellSize`、`_gridOrigin`、`_pencilStrokeSprite`、`_solidOverlaySprite`、`_destroyedSprite`、`_ephemeralOverlayColor`、`_persistentOverlayColor`、`_destroyedOverlayColor`

新增项：`_config`（BattleFieldConfig 引用）

### 16.4 Overlay 视觉映射变更

```csharp
// 之前：读取自身的 SerializeField
private Sprite GetOverlaySpriteByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _pencilStrokeSprite,     // 移除
    ...
};

// 之后：读取 Config
private Sprite GetOverlaySpriteByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _config.PencilStrokeSprite,
    OverlayType.Persistent => _config.SolidOverlaySprite,
    OverlayType.Destroyed => _config.DestroyedSprite,
    _ => null
};
```

颜色同理，改为 `_config.EphemeralOverlayColor` 等。

### 16.5 受影响文件清单

| Action | File | 变更说明 |
|--------|------|----------|
| **New** | `BattleFieldConfig.cs` | 新建 SO |
| **New** | `BattleFieldConfig.asset` | 在 `Assets/Settings/` 下创建默认配置资源 |
| **Modify** | `BoardGeometry.cs` | `const GridSize` → `static GridRows/GridCols` 属性；`RowColToId` 使用 `GridCols` |
| **Modify** | `BattleFieldModel.cs` | 构造函数接收 Config；`new NodeModel[25]` → `new NodeModel[config.GridRows * config.GridCols]` |
| **Modify** | `NodeModel.cs` | 构造函数接收 `gridCols` 参数；`Row`/`Col` 计算改为动态 |
| **Modify** | `BattleFieldView.cs` | 新增 `_config` SerializeField；移除 8 个被替代的 SerializeField；Awake 注入 BoardGeometry；位置计算使用 Config |
| **Modify** | `BattleFieldTestInitiator.cs` | 适应 API 变更（如有直接引用） |

### 16.6 GridOrigin 的半自动推导（未来可选）

当前 `GridOrigin = (-240, 180)` 恰好等于 `(-CellSize*2, CellSize*1.5)`，即居中于 5×5 棋盘。如果 Config 已经知道 GridRows/GridCols/CellSize/CellSpacing，可以自动计算居中 origin：

```csharp
public Vector2 GetCenteredOrigin()
{
    float totalWidth = (GridCols - 1) * (CellSize + CellSpacing);
    float totalHeight = (GridRows - 1) * (CellSize + CellSpacing);
    return new Vector2(-totalWidth / 2f, totalHeight / 2f);
}
```

**暂不实施。** 当前 GridOrigin 保持手动配置，因为 (a) 棋盘不一定总是居中于容器，(b) 需要支持偏移布局。此项作为未来可选增强记录于此。

---

## 变更日志

| 日期 | 变更 |
|------|------|
| 2026-07-27 | v1.0：两层四类，NodeModel 自管理叠层 |
| 2026-07-27 | v2.0：叠层上移。NodeView 极简化，OverlayVisual 集中到 BattleFieldView，Badge 独立 Prefab，ScanAreaData 集中在 BattleFieldModel |
| 2026-08-06 | v2.1：移除 InteractionMode（统一委托 TargetSelector）；新增 BoardGeometry 静态工具类（几何计算从 Model 分离）；NodeView 改为 3 层渲染（base + core icon + overlay），无独立 destroy icon / highlight border；叠层改为逐节点 SetOverlayImage 方式（移除独立 OverlayVisual GameObject）；Badge 引入对象池；CoreInfo 归入 OverlayType.cs；NodeModel 方法 MarkDetected/MarkDestroyed 改为 SetDetected/SetDestroyed(bool) |
| 2026-08-06 | v2.2：新增 §10 BattleFieldController 计划设计（事件驱动协调层，与 CardViewController 命名一致）；补充当前 → 计划的架构对比图；定义迁移路径（两步走）；新增 ScanEffectEvent / CorePlacedEvent 事件规划；View API 标注当前/计划差异；更新接口契约为事件驱动模式 |
| 2026-08-06 | v2.3：新增 §16 BattleFieldConfig SO 设计（布局参数集中管理）；BoardGeometry 从 const 改为静态可注入属性；BattleFieldModel/NodeModel 构造函数改为接收 Config/维度参数；GridOrigin 居中推导标记为未来可选 |
| 2026-08-06 | v3.0：实现 BattleFieldConfig SO（Grid/Layout/Overlay Visuals 集中管理）；BoardGeometry 改为静态可注入属性；NodeModel 接收 gridCols；BattleFieldModel 接收 Config；叠层视觉改为 ScanAreaOverlay 逐节点实例化 + 对象池（不再使用 NodeView.SetOverlayImage）；Badge hover 改用 overlay alpha + ShowGroupOutline；新增 Public API 速查表；新增 ScanAreaOverlay.cs；Config asset 位于 Assets/Settings/ |
