---
title: BattleField 架构设计文档
status: draft
last_updated: 2026-09-27
last_published: null
related:
  - Docs/gdd/systems/03-battlefield-node-system.md
  - Docs/architecture/card/card-view-architecture.md
  - Docs/architecture/infrastructure/event-bus-system.md
---

# BattleField 架构设计文档

**项目：** Cognitive Shot
**版本：** v3.4
**状态：** Draft
**最后更新：** 2026-08-15

---

## 1. 概述

本文档定义 BattleField（5×5 棋盘）的完整代码架构。设计目标：

- **NodeModel（纯 C#）** 只含节点自身数据（核心、摧毁状态、侦测状态），不接触叠层
- **NodeView（Mono）** 3 层渲染：底色 Image + 核心图标 Image + 叠层 Image（仅用于 Badge hover 高亮）。叠层区域视觉由独立的 `ScanAreaOverlay` Prefab 实例化实现
- **BattleFieldModel（纯 C#）** 集中管理 ScanAreaData、NodeModel[]、扫描区域计算、核心操作
- **BattleFieldView（Mono）** 纯被动视觉层：网格创建、叠层绘制（通过 `ScanAreaOverlay` 逐节点实例化 + 对象池）、Badge 实例化与对象池、Badge hover 高亮
- **BattleFieldConfig（ScriptableObject）** 集中管理所有可配置参数：Grid 尺寸、Cell 大小/间距、GridOrigin、Overlay Sprite/Color
- **ScanAreaOverlay（Mono）** 单个节点叠层的视觉组件：持有 Image + CanvasGroup，由 BattleFieldView 对象池管理。Image raycastTarget 恒关（纯视觉层，点击穿透至节点）
- **BattleFieldController（Mono）** 事件驱动协调层：创建 Model、订阅 Model 变更事件、驱动 View 刷新（Model 写操作由 BattleManager / ActionQueue 完成）
- **BoardGeometry（静态类）** 棋盘几何计算（GetNeighborhood、GetCross 等），独立于 Model 和 View

### Public API 速查

| 类 | 公共方法 / 属性 | 说明 |
|----|----------------|------|
| **BattleFieldModel** | `NodeModels` | NodeModel 数组（只读） |
| | `GetNode(id)` / `GetNodes(ids)` | 按 ID 获取节点 |
| | `GetNodesByScanGroup(gid)` | 获取扫描组覆盖的节点 |
| | `GetScanArea(gid)` / `GetEffectiveOverlay(nodeId)` | 扫描区域查询 / 叠层优先级解析 |
| | `CountCoresInNodes(nodes)` / `GetCentroid(nodes)` | 核心统计 / 几何重心 |
| | `PlaceCore(nodeId, core)` / `MoveCore(...)` / `RemoveCore(nodeId, coreId)` / `DestroyNode(nodeId)` | 核心 / 节点操作（内部广播 NodesChanged） |
| | `AddScanArea(nodes, type, coreCount)` | 添加扫描区域（返回 scanGroupId + affectedNodeIds，内部广播 ScanAreaAdded） |
| | `ClearEphemeralAreas()` / `ClearAreas(type)` | 清除扫描区域（返回 affectedNodeIds，内部广播 ScanAreasCleared） |
| | `ResetAll()` | 重置全部数据 |
| | `ScanAreaAdded` / `ScanAreasCleared` / `NodesChanged` / `ScanAreaCountsChanged` | 变更事件（§10.4） |
| **BattleFieldController** | `Model` | 创建的 Model（BattleManager.Start 从此获取） |
| **BattleFieldView** | `Model` / `NodeViews` | 数据模型（只读）/ 所有 NodeView 引用 |
| | `AddScanOverlayVisual(scanGroupId, type, coreCount, nodes)` | 添加扫描叠层视觉（纯视觉，由 Controller 调用） |
| | `Initialize(model, localPlayerId)` | 由 Controller 注入 Model 并建网格（§9.3） |
| | `ClearOverlayVisuals(type, groupIds, nodeIds)` | 清除叠层视觉（纯视觉，由 Controller 调用） |
| | `RefreshBadgeCounts(groupIds)` | 刷新徽章数字（纯视觉，由 Controller 调用） |
| | `SetNodeOverlay(nodeId, type)` / `ClearNodeOverlay(nodeId)` / `RefreshNodeOverlay(nodeId)` | 单节点叠层管理（Badge hover 用） |
| | `SetIntentTint(nodeId, tint)` | 敌人意图着色（null 恢复，由 EnemyIntentDisplay 驱动） |
| **NodeModel** | `NodeId` / `Row` / `Col` | 位置标识 |
| | `InfoState` / `IsDestroyed` | 状态 |
| | `Cores` / `HasRealCore` / `TotalCoreCount` / `HasAnyCore` | 核心查询 |
| | `AddCore(...)` / `RemoveCore(coreId)` / `FindCore(coreId)` | 核心修改（由 BattleFieldModel 调用） |
| | `SetDetected(bool)` / `Destroy()` | 状态修改（由 BattleFieldModel 调用） |
| | `NodeCoreChange` | 核心数量变化事件（nodeId + 当前核心总数，§5.5） |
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
| | `PencilStrokeSprite` / `SolidOverlaySprite` | 叠层 Sprite |
| | `EphemeralOverlayColor` / `PersistentOverlayColor` | 叠层颜色 |

### 核心设计决策

**叠层是面积概念，不是节点属性。** GDD 中的"铅笔划痕"是画在扫描覆盖区域上的。叠层数据（ScanAreaData）集中存于 BattleFieldModel，不散落在 NodeModel。叠层视觉通过独立的 `ScanAreaOverlay` Prefab 逐节点实例化，由 BattleFieldView 对象池管理。

**几何计算独立为 BoardGeometry 静态类。** 棋盘坐标转换、邻域/十字/扇区/行列/路径查询是纯数学计算，与 Model 的数据状态无关。

**配置集中为 ScriptableObject。** 所有布局参数（GridRows/Cols、CellSize/Spacing、GridOrigin、Overlay Sprite/Color）集中到 `BattleFieldConfig`，BattleFieldView 和 BoardGeometry 从 Config 读取。

**事件驱动解耦（v3.2 已实现）。** 外部系统不直接调用 BattleFieldView，也不直接写 Model。BattleManager（或其 ActionQueue 中的 GameAction）是 Model 的唯一写入口；Model 变更通过自身 C# 事件通知 BattleFieldController 驱动 View。

### 架构总览（v3.0 旧版 — 已迁移）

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

### 架构总览（当前实现 — v3.2）

```
  CardSystem / TurnSystem / ...
       │ 经 BattleManager 门面 / ActionQueue 写 Model
       ▼
  ┌─────────────────────────────────────────────┐
  │        BattleFieldModel (纯 C#)              │
  │  NodeModel[25] / ScanAreaData                │
  │  写操作后广播 C# 变更事件：                    │
  │  ScanAreaAdded / ScanAreasCleared /          │
  │  NodesChanged                                │
  └────────────────────┬────────────────────────┘
                       │ 订阅 Model 事件
  ┌────────────────────▼──────────────────────────────┐
  │         BattleFieldController (Mono)              │
  │  ┌──────────────────────────────────────────────┐ │
  │  │ 创建 Model → 订阅 Model 变更事件               │ │
  │  │ → 调用 View 视觉 API（纯被动渲染）             │ │
  │  │ 不订阅 EventBus，不做数据写操作                │ │
  │  └──────────────────────────────────────────────┘ │
  └──┬────────────────────────────────────────────────┘
     │ 调视觉 API（View.Initialize / AddScanOverlayVisual / ...）
     ▼
  ┌──────────────────────────┐
  │   BattleFieldView (Mono)  │
  │   纯被动视觉层             │
  │   网格 / 叠层 / Badge     │
  │   不创建 Model，不订阅    │
  │   EventBus               │
  └──────┬───────────────────┘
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
- 数据修改路径（v3.2 起）：`外部 → BattleManager 门面 / ActionQueue → Model 写操作 → Model 变更事件 → BattleFieldController → View 刷新`

---

## 3. 骨架阶段的临时边界 — 及迁移路径

> **v3.2（2026-08-15）迁移已完成。** Controller 已实现并接管 Model 创建与事件绑定；View 已纯被动化；写入口已改经 ActionQueue / Model 写方法。下方为迁移前后对比记录。

### 3.1 迁移前状态（v3.1）

迁移前骨架阶段没有 BattleManager 和 BattleFieldController。`AddScanOverlay()` 放在 BattleFieldView 中，混合了两层操作：

| 层 | 做什么 | 迁移前 | 迁移后 |
|----|--------|------|--------|
| 游戏逻辑 | 计算核心数、调 Model.AddScanArea | BattleFieldView（临时） | **GameAction / BM 门面写 Model** |
| 视觉 | 设 NodeView 叠层、实例化 Badge | BattleFieldView | BattleFieldView |
| EventBus 订阅 | 监听 TurnPhaseEvent | BattleFieldView（临时） | **已移除**（回合结束清除改由 BM.EndPlayerTurn 写 Model） |

外部系统通过直接调用 `BattleFieldView.AddScanOverlay()` 触发效果，或直接写 `BattleFieldView.Model`（如 `Model.PlaceCore()`）后手动 `RefreshVisuals()`。TestInitiator 持有 BattleFieldView 引用。

### 3.2 迁移路径（三步，v3.2 全部完成）

引入 BattleFieldController 分三步：

**第 1 步：Model 增加变更事件。** `BattleFieldModel` 的写方法（`AddScanArea` / `ClearEphemeralAreas` / `PlaceCore` 等）在内部广播 C# 事件：`ScanAreaAdded` / `ScanAreasCleared` / `NodesChanged`。此步不改变现有调用方行为，事件暂无订阅者。

**第 2 步：新建 Controller，接管 Model 创建与 Model→View 绑定。** Controller 在 Awake 中创建 Model（从 Config）、订阅 Model 变更事件、调用 `View.Initialize(model, localPlayerId)`。View 中的 `OnTurnPhaseChanged` / `_turnPhaseBinding` 移除，View 不再订阅任何事件。

**第 3 步：迁移写入口。** 外部不再直接调 View 或写 Model。写操作统一经 BattleManager 门面 / ActionQueue（GameAction 写 Model），视觉同步由 Model 事件自动驱动。View 的 `AddScanOverlay` 拆分为纯视觉方法 `AddScanOverlayVisual`（数据层操作已由调用方完成）。

> **迁移后遗留（回合系统第 2 步，见 turn-system-architecture.md §8）：** `BM.EndPlayerTurn()` 尚未写 `Model.ClearEphemeralAreas()`——当前该方法为空，Ephemeral 清除链路（BM → Model → 事件 → Controller → View）已就绪，等待 BM 接入。测试面板可临时直接调 `Model.ClearEphemeralAreas()` 验证视觉链路。

---

## 4. 数据定义

### 4.1 枚举

```csharp
namespace Gameplay.BattleField
{
    /// 叠层类型。使用生命周期语义命名——颜色是视觉层的映射。仅扫描产生叠层。
    public enum OverlayType
    {
        Ephemeral,   // 回合结束时清除（GDD 视觉：黄色铅笔划痕）
        Persistent   // 跨回合保留（GDD 视觉：绿色半透明）
    }

    public enum InfoState
    {
        UnDetected,  // 从未被扫描或攻击
        Detected     // 曾被扫描覆盖或被攻击过
    }
}
```

`InteractionMode` 枚举已移除。节点点击由 NodeView 发布 `NodeClickedEvent`，会话内由 BattleFieldTargetingAdapter 转发至 `TargetSelector.OnTargetClicked`。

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
    public OverlayType Type;            // Ephemeral / Persistent
    public int CoreCount;               // 该区域核心总数
    public HashSet<int> CoveredNodeIds; // 覆盖的 NodeId 集合
}
```

**CoreInfo 位于 `OverlayType.cs`，不在 `Core/CoreInfo.cs`。** 编译单元内聚原则：CoreInfo 与 ScanAreaData 共处同一文件。

**叠层优先级：** Persistent(2) > Ephemeral(1)。由 `BattleFieldModel.GetEffectiveOverlay(nodeId)` 解析。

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
public void Destroy();                      // 清空全部核心 + 标记摧毁（被摧毁节点永久退出战斗）
```

`AddCore` / `RemoveCore` / `Destroy` 会广播 `NodeCoreChange(nodeId, coreCount)`（nodeId、变更后的核心总数；`Destroy` 在无核心时不广播）。BattleFieldModel 订阅该事件重算扫描区域计数（§8.5）。核心清空与摧毁标记是同一个操作——`Destroy` 内部完成，调用方不拆开执行。

### 5.6 职责边界

**做：** 维护核心列表、InfoState、IsDestroyed；核心数量变化时广播 NodeCoreChange；提供派生查询；实现 ITarget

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
[SerializeField] private Color _selectedColor = new Color(1f, 0.65f, 0.2f);
[SerializeField] private Color _focusedHighlightColor = Color.yellow;
[SerializeField] private Color _groupOutlineColor = Color.yellow;
[SerializeField] private Color _dimmedColor = new Color(0.55f, 0.55f, 0.6f);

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

实现 `IPointerClickHandler`。点击一律发布 `NodeClickedEvent`（会话内外）——不直调 TargetSelector、无会话守卫：

```csharp
public void OnPointerClick(PointerEventData e)
{
    if (e.button != PointerEventData.InputButton.Left) return;
    // 抖动动画（DOTween.Shake）
    EventBus<NodeClickedEvent>.Publish(new NodeClickedEvent { NodeId = Model.NodeId });
}
```

会话内由 `BattleFieldTargetingAdapter` 订阅该事件并转发至 `TargetSelector.OnTargetClicked`，合法性经 ValidIds 校验（Dimmed 节点点击被丢弃）。

### 6.5 生命周期

```csharp
private void Start()
{
    _overlayImage.gameObject.SetActive(false);
    _coreIconImage.gameObject.SetActive(false);
    // 击杀残留抖动动画
}
```

无 OnEnable/OnDisable 的视图注册（RegisterView 机制已废除）。

### 6.6 ITargetView — 优先级高亮

高亮按优先级应用：**Dimmed > Selected > IntentTint > Focused > Highlighted > GroupOutline > 默认底色**。已选中节点的选中色优先级高于悬停色——悬浮不覆盖选中色；敌人意图着色让位于目标选择会话的交互态，高于 Focused 等瞬态预览。

```csharp
public void SetInteractState(InteractState state)      // ITargetView：adapter/容器分发，内部重绘
public void SetTargetingContext(TargetingSessionContext context)  // ITargetView：null = 退出会话
public void SetFocused(bool focused)                   // 悬停视觉（BattleFieldView 轮询驱动）
public void ShowGroupOutline(bool show)                // Badge hover 同组高亮
public void SetIntentTint(Color? tint)                 // 敌人意图着色（揭示时短暂变色 / 悬浮重显），null 恢复

private void ApplyHighlightColor()
{
    if (_interactState == InteractState.Dimmed)
        _baseImage.color = _dimmedColor;
    else if (_context != null && _context.SelectedIds.Contains(Model.NodeId))
        _baseImage.color = _selectedColor;             // 已选中：高于 Focused
    else if (_intentTint.HasValue)
        _baseImage.color = _intentTint.Value;          // 敌人意图着色：让位于选中态，高于 Focused
    else if (_focused)
        _baseImage.color = _focusedHighlightColor;
    else if (_interactState == InteractState.Highlighted)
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

**做：** 渲染 3 层 Image；点击发布 NodeClickedEvent（会话内由 BattleFieldTargetingAdapter 转发 TargetSelector）；实现 ITargetView（InteractState/会话上下文/悬停/选中自渲染）

**不做：** 不判断叠层含义（只接受 sprite/color）；不持有其他 NodeView 引用；不修改 NodeModel；不直调 TargetSelector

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
    SubscribeAllNodes();   // 订阅每个 NodeModel 的 NodeCoreChange
}
```

接收 Config 以确定棋盘尺寸，传递给 NodeModel 构造。`ResetAll` 重建 NodeModel 数组前先 `UnsubscribeAllNodes()`、重建后重新 `SubscribeAllNodes()`。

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
}

// 清除 Ephemeral 扫描区域。返回受影响的 NodeId 列表。
public int[] ClearEphemeralAreas();

// 按类型清除扫描区域（通用版本）。
public int[] ClearAreas(OverlayType type);

// 核心操作
public void PlaceCore(int nodeId, CoreInfo core);
public (NodeModel from, NodeModel to) MoveCore(int fromNodeId, int toNodeId, int coreId);
public NodeModel RemoveCore(int nodeId, int coreId);

// 节点摧毁（NodeModel.Destroy 清核心 + 置标志，广播 NodesChanged）
public void DestroyNode(int nodeId);

// 重置
public void ResetAll();
```

### 8.5 核心变动 → 扫描计数重算

`NodeModel.NodeCoreChange` 是扫描区域计数更新的唯一触发源：核心放置、移动（移除+添加）、单核心移除、摧毁清空都会广播，BattleFieldModel 统一响应：

```csharp
private void OnNodeCoresChanged(int nodeId, int coreCount)
{
    if (!_nodeToScanGroups.TryGetValue(nodeId, out var groups)) return;

    var changed = new List<int>();
    foreach (var gid in groups)
    {
        var area = _scanAreas[gid];
        int newCount = CountCoresInNodes(GetNodesByScanGroup(gid));
        if (newCount == area.CoreCount) continue;   // 计数未变不广播
        area.CoreCount = newCount;
        changed.Add(gid);
    }

    if (changed.Count > 0)
        ScanAreaCountsChanged?.Invoke(changed.ToArray());
}
```

- 用 `_nodeToScanGroups` 反查覆盖该节点的扫描组，逐组从头重算（幂等，无增量漂移）
- 只广播计数实际变化的组，避免未变化的徽章做无谓动画
- 摧毁节点核心已被 `Destroy()` 清空，`CountCoresInNodes` 无需过滤 `IsDestroyed`

### 8.6 职责边界

**做：** 持有 NodeModel[25] + ScanAreaData 字典；跨节点查询；Overlay/核心数据操作；订阅 NodeCoreChange 重算扫描计数；返回变更列表供 View 刷新

**不做：** 不持有 MonoBehaviour/GameObject 引用；不操作 View；不处理输入；不订阅 EventBus

---

## 9. BattleFieldView（MonoBehaviour）— 纯被动视觉层

**文件：** `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs`

> **v3.2 起：** View 为纯被动视觉层。Model 由 Controller 注入（`Initialize`），不创建 Model、不订阅 EventBus、不写数据。

### 9.1 SerializeField

```csharp
[SerializeField] private BattleFieldConfig _config;          // SO 配置（Grid/Layout/Overlay）
[SerializeField] private GameObject _nodePrefab;             // NodeView Prefab
[SerializeField] private GameObject _badgePrefab;            // Badge Prefab
[SerializeField] private GameObject _scanOverlayPrefab;      // ScanAreaOverlay Prefab
[SerializeField] private RectTransform _gridContainer;       // 网格容器
```

布局参数（CellSize、GridOrigin 等）、叠层 Sprite/Color 不再作为 SerializeField，改为从 `_config` 读取。`localPlayerId` 也不再是 SerializeField，由 Controller 经 `Initialize` 传入。

### 9.2 运行时数据

```csharp
public BattleFieldModel Model { get; private set; }   // 只读引用，由 Initialize 注入
public NodeView[] NodeViews { get; private set; }

private int _localPlayerId;                            // 由 Initialize 传入

// Badge 对象池 + scanGroup 索引
private readonly Dictionary<int, GameObject> _scanGroupToBadge = new();
private readonly Queue<GameObject> _badgePool = new();

// ScanAreaOverlay 对象池 + scanGroup 索引
private readonly Dictionary<int, List<ScanAreaOverlay>> _scanGroupToOverlay = new();
private readonly Queue<ScanAreaOverlay> _overlayPool = new();

// Badge hover 高亮
private int _currentOutlinedGroupId = -1;
```

### 9.3 生命周期（v3.2 已实现）

View 自身没有 Awake / OnDestroy 逻辑。初始化由 Controller 在 Awake 时调用：

```csharp
/// 由 BattleFieldController 在 Awake 时调用。View 只创建视觉网格，
/// 不创建 Model、不订阅 EventBus。
public void Initialize(BattleFieldModel model, int localPlayerId)
{
    Model = model;
    _localPlayerId = localPlayerId;

    // 1. 注入 BoardGeometry 全局参数
    BoardGeometry.GridRows = _config.GridRows;
    BoardGeometry.GridCols = _config.GridCols;

    // 2. 创建网格（位置从 Config 读取）
    int cellCount = _config.GridRows * _config.GridCols;
    NodeViews = new NodeView[cellCount];
    for (int row = 0; row < _config.GridRows; row++)
        for (int col = 0; col < _config.GridCols; col++)
        {
            int nodeId = BoardGeometry.RowColToId(row, col);
            var go = Instantiate(_nodePrefab, _gridContainer);
            var view = go.GetComponent<NodeView>();

            float x = _config.GridOrigin.x + col * (_config.CellSize + _config.CellSpacing);
            float y = _config.GridOrigin.y - row * (_config.CellSize + _config.CellSpacing);
            (go.transform as RectTransform).anchoredPosition = new Vector2(x, y);

            view.SetSize(_config.CellSize);
            view.Model = Model.GetNode(nodeId);
            view.SetViewingPlayerId(_localPlayerId);

            NodeViews[nodeId] = view;
        }
}
```

### 9.5 叠层视觉管理

叠层视觉分为两个独立路径：

| 路径 | 使用场景 | 机制 |
|------|----------|------|
| Scan 叠层 | `AddScanOverlayVisual` | 每个选中节点实例化一个 `ScanAreaOverlay`，以 `(CellSize, CellSize)` 精准覆盖该节点。同一 scanGroup 的 overlay 存为 List，统一管理 |
| Badge hover 高亮 | `OnBadgeHovered` / `ClearBadgeHighlight` | 不操作独立 overlay，而是调整该 scanGroup 的 overlay alpha + 调用 `NodeView.ShowGroupOutline` |

```csharp
// 单节点叠层管理（Badge hover 高亮用，不参与 Scan 流程）
public void SetNodeOverlay(int nodeId, OverlayType type)
public void ClearNodeOverlay(int nodeId)
public void RefreshNodeOverlay(int nodeId)
```

### 9.6 核心接口：添加扫描叠层（v3.2 已实现）

```csharp
// 纯视觉方法，由 Controller 在收到 Model 的 ScanAreaAdded 事件后调用。
// 数据层（coreCount / scanGroupId）已由 Model.AddScanArea 完成，事件负载携带全部参数。
public void AddScanOverlayVisual(int scanGroupId, OverlayType type, int coreCount, NodeModel[] nodes)
{
    // 1. 视觉层：每个选中节点实例化一个 ScanAreaOverlay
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
        RefreshNodeOverlay(n.NodeId);   // 同步节点级叠层 Image
    }
    _scanGroupToOverlay[scanGroupId] = overlays;

    // 2. Badge：放置在 centroid 位置
    var (centroidRow, centroidCol) = Model.GetCentroid(nodes);
    var badgeGo = GetBadgeFromPool();
    var badge = badgeGo.GetComponent<Badge>();
    badge.Initialize(scanGroupId, type, coreCount);
    badge.OnHovered += OnBadgeHovered;
    badge.OnExited += OnBadgeExited;
    (badgeGo.transform as RectTransform).anchoredPosition = GridToCanvasPos(centroidRow, centroidCol);
    _scanGroupToBadge[scanGroupId] = badgeGo;

    // 3. 弹性弹出（不再发布 EventBus 事件）
    badgeGo.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);
}
```

### 9.7 叠层视觉映射（从 Config 读取）

```csharp
private Sprite GetOverlaySpriteByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _config.PencilStrokeSprite,
    OverlayType.Persistent => _config.SolidOverlaySprite,
    _ => null
};

private Color GetOverlayColorByType(OverlayType type) => type switch
{
    OverlayType.Ephemeral => _config.EphemeralOverlayColor,
    OverlayType.Persistent => _config.PersistentOverlayColor,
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

### 9.11 清除叠层视觉（v3.2 已实现）

```csharp
// 纯视觉方法，由 Controller 在收到 Model 的 ScanAreasCleared 事件后调用。
// 数据清除已由 Model.ClearEphemeralAreas() / ClearAreas() 完成，事件负载携带
// clearedGroupIds（用于淡出回收对应的 Badge/Overlay）与 affectedNodeIds（用于刷新 NodeView）。
public void ClearOverlayVisuals(OverlayType type, int[] clearedGroupIds, int[] affectedNodeIds)
{
    ClearBadgeHighlight();

    foreach (var gid in clearedGroupIds)
    {
        // Badge 淡出 + 回收（DOFade → ReturnBadgeToPool，退订 OnHovered/OnExited）
        // ScanAreaOverlay 淡出 + 回收（DOFade → ReturnOverlayToPool）
    }

    foreach (var nid in affectedNodeIds)
    {
        RefreshNodeOverlay(nid);
        NodeViews[nid].RefreshVisuals();
    }
    // 不发布 EventBus 事件（OverlayBatchClearedEvent 已被 Model 的 ScanAreasCleared 事件取代并移除）
}
```

> **触发方（回合系统第 2 步，未接入）：** 回合结束的清除由 `BM.EndPlayerTurn() → Model.ClearEphemeralAreas()` 触发（见 turn-system-architecture.md §8）。当前 `BM.EndPlayerTurn()` 为空；测试面板可临时直接调 `Model.ClearEphemeralAreas()` 验证链路。

### 9.12 职责边界

**做：** 网格创建；ScanAreaOverlay 逐节点实例化 + 对象池；Badge 对象池；Badge hover 高亮（overlay alpha + group outline）；Badge 数字刷新（RefreshBadgeCounts）

**不做：** 不创建 Model（由 Controller 注入）；不订阅 EventBus；不写数据；不处理"何时画"的决策

---

## 10. BattleFieldController（MonoBehaviour）— 已实现（v3.2）

**文件：** `Assets/Scripts/Gameplay/BattleField/BattleFieldController.cs`
**状态：** 已实现（v3.2，2026-08-15）
**命名参照：** `CardViewController`

BattleFieldController 是 BattleField 的事件驱动协调层，职责是「Model 变更 → View 同步」的绑定：创建 Model、订阅 Model 变更事件、调用 View 视觉 API。Model 的写操作由 BattleManager 门面 / ActionQueue 完成，Controller 不写数据、不订阅 EventBus。

### 10.1 设计动机

当前问题：

| 问题 | 说明 |
|------|------|
| **View 混合逻辑和视觉** | `AddScanOverlay` 既算核心数又画叠层，违反"View 纯被动"的设计目标 |
| **外部直接写 Model + 手动刷新** | TestInitiator 每次 `PlaceCore` / `RemoveCore` 后手动调 `RefreshVisuals()`，漏刷即数据/视觉不同步 |
| **外部直接依赖 View** | 调用方需持有 BattleFieldView 引用、知道 API 签名、自己算覆盖节点 |
| **View 同时是调用方和订阅方** | View 的 API 被外部调用，自身又订阅 TurnPhaseEvent，出入方向混乱 |
| **副作用难扩展** | 探查触发时想加音效/粒子，需改 View 代码或让调用方承担 |

Controller 解决方式：

| 改进 | 说明 |
|------|------|
| **事件驱动同步** | 写操作（BM 门面 / ActionQueue 中的 GameAction）改完 Model，View 经 Model 事件自动同步，消灭手动刷新 |
| **职责单向** | Controller 只做 Model 事件 → View 调用的绑定；不解析游戏规则、不订阅 EventBus、不写数据 |
| **View 纯被动** | View 只暴露视觉 API，不接触 EventBus，不做逻辑判断 |
| **副作用可插拔** | 音效/粒子/VFX 可订阅 Model 变更事件或 EventBus 命令事件，互不耦合 |

### 10.2 架构位置

```
外部系统（CardSystem / TurnSystem / AI）
    │ 经 BattleManager 门面 / ActionQueue 写 Model
    ▼
BattleFieldModel（纯 C# 数据）──(变更事件)──▶ BattleFieldController ──▶ BattleFieldView
        ScanAreaAdded                          (事件 → 视觉调度)          (纯视觉 API)
        ScanAreasCleared
        NodesChanged
        ScanAreaCountsChanged
```

NodeModel 的 `NodeCoreChange` 由 BattleFieldModel 订阅（内部事件，不越过 Controller），重算后以 `ScanAreaCountsChanged` 对外广播。

Controller **不**被外部直接调用——它是纯 Model 事件消费者。它持有的引用方向：

- `BattleFieldModel` — 持有（创建它 + 订阅其变更事件）
- `BattleFieldView` — 持有（通过 SerializeField 绑定），调用视觉 API
- 不持有：EventBus 订阅；不调用 BoardGeometry（覆盖区域解析由 CardManager / EnemyAI Resolver 生成 GameAction 时完成）

### 10.3 代码设计

```csharp
namespace Gameplay.BattleField
{
    public class BattleFieldController : MonoBehaviour
    {
        [SerializeField] private BattleFieldConfig _config;
        [SerializeField] private BattleFieldView _view;
        [SerializeField] private int _localPlayerId;

        /// BattleManager.Start 从此处获取 Model 引用（胜负判定、注入 GameAction）。
        public BattleFieldModel Model { get; private set; }

        private void Awake()
        {
            // 1. 创建 Model——BattleField 模块自包含，不依赖 BattleManager 的初始化顺序
            Model = new BattleFieldModel(_config);

            // 2. 订阅 Model 变更事件（纯 C# 事件，非 EventBus）
            Model.ScanAreaAdded += OnScanAreaAdded;
            Model.ScanAreasCleared += OnScanAreasCleared;
            Model.NodesChanged += OnNodesChanged;
            Model.ScanAreaCountsChanged += OnScanAreaCountsChanged;

            // 3. 初始化 View（View 不再创建 Model、不再订阅 EventBus）
            _view.Initialize(Model, _localPlayerId);
        }

        private void OnDestroy()
        {
            if (Model == null) return;
            Model.ScanAreaAdded -= OnScanAreaAdded;
            Model.ScanAreasCleared -= OnScanAreasCleared;
            Model.NodesChanged -= OnNodesChanged;
            Model.ScanAreaCountsChanged -= OnScanAreaCountsChanged;
        }

        #region Model 事件 → View 调用

        private void OnScanAreaAdded(int scanGroupId, OverlayType type, int coreCount, NodeModel[] nodes)
        {
            _view.AddScanOverlayVisual(scanGroupId, type, coreCount, nodes);
        }

        private void OnScanAreasCleared(OverlayType type, int[] clearedGroupIds, int[] affectedNodeIds)
        {
            _view.ClearOverlayVisuals(type, clearedGroupIds, affectedNodeIds);
        }

        private void OnNodesChanged(int[] nodeIds)
        {
            foreach (var nid in nodeIds)
                _view.NodeViews[nid].RefreshVisuals();
        }

        private void OnScanAreaCountsChanged(int[] groupIds)
        {
            _view.RefreshBadgeCounts(groupIds);
        }

        #endregion
    }
}
```

### 10.4 Model 变更事件

```csharp
// BattleFieldModel 的 C# 变更事件（非 EventBus）。写方法内部广播，
// Controller 订阅后驱动 View。事件负载携带 View 渲染所需的全部参数。

/// 扫描区域添加。AddScanArea() 成功后广播。
public event Action<int, OverlayType, int, NodeModel[]> ScanAreaAdded;
// scanGroupId, type, coreCount, nodes

/// 扫描区域清除。ClearEphemeralAreas() / ClearAreas() 广播。
/// clearedGroupIds 供 View 淡出回收对应的 Badge/Overlay。
public event Action<OverlayType, int[], int[]> ScanAreasCleared;
// type, clearedGroupIds, affectedNodeIds

/// 节点状态变化（核心放置/移动/移除/摧毁）。PlaceCore/MoveCore/RemoveCore/DestroyNode 广播。
public event Action<int[]> NodesChanged;

/// 扫描区域核心计数变化。OnNodeCoresChanged 重算后仅广播计数实际变化的组。
public event Action<int[]> ScanAreaCountsChanged;
// scanGroupIds
```

实现注意：

- `ClearEphemeralAreas()` / `ClearAreas()` 同时返回 `clearedGroupIds` 与 `affectedNodeIds`，由事件负载携带。
- 节点摧毁经 Model 层方法 `BattleFieldModel.DestroyNode(nodeId)`，内部调 `NodeModel.Destroy()` 统一清核心并置摧毁标志；外部不直接调 NodeModel 写方法。
- 核心变动经 `NodeModel.NodeCoreChange` 上报 Model 重算（§8.5），`ScanAreaCountsChanged` 是重算后的对外事件。
- 卡牌效果经 ActionQueue 中的 GameAction 直接写 Model，Model 事件驱动视觉；核心部署由部署系统走 BM 门面写 Model。

### 10.5 View 的纯视觉方法

```csharp
// 以下方法在 BattleFieldView 中，供 Controller 调用

/// 添加扫描叠层视觉。数据层（coreCount / scanGroupId）已由 Model 操作完成。
public void AddScanOverlayVisual(int scanGroupId, OverlayType type, int coreCount, NodeModel[] nodes)
{
    // 实例化 ScanAreaOverlay × N + Badge + 弹性弹出
    // 不调 Model、不发布 EventBus 事件
}

/// 清除叠层视觉：Badge/Overlay 淡出回收 + 节点刷新。仅视觉操作，不接触 Model。
public void ClearOverlayVisuals(OverlayType type, int[] clearedGroupIds, int[] affectedNodeIds)
{
    // 遍历 clearedGroupIds → Badge/Overlay DOFade → 回收池
    // 遍历 affectedNodeIds → RefreshNodeOverlay + RefreshVisuals
}

/// 刷新徽章数字。计数以 Model 的 ScanAreaData.CoreCount 为准，仅视觉操作。
public void RefreshBadgeCounts(int[] groupIds)
{
    // 遍历 groupIds → badge.UpdateCount(Model.GetScanArea(gid).CoreCount)
}
```

### 10.6 调用流程对比

```
当前（直接调用 + 手动刷新）：
  TestInitiator → _battleFieldView.AddScanOverlay(type, nodes)
                  → View 内部既操作 Model 又更新视觉
  TestInitiator → _battleFieldView.Model.PlaceCore(...)
                  → 手动 NodeViews[nid].RefreshVisuals()

计划（BM 写 Model + Model 事件驱动）：
  CardSystem → BM.ActionQueue.Enqueue(new ScanAction(model, nodeIds, type))
                  → ScanAction.Execute() → Model.AddScanArea(nodes, type, count)
                      → Model.ScanAreaAdded 事件
                          → Controller.OnScanAreaAdded()
                              → View.AddScanOverlayVisual(...)     // 纯视觉

  玩家点「回合结束」→ BM.EndPlayerTurn() → Model.ClearEphemeralAreas()
                      → Model.ScanAreasCleared 事件
                          → Controller.OnScanAreasCleared()
                              → View.ClearOverlayVisuals(...)      // 淡出回收
```

### 10.7 迁移完成（v3.2）

迁移四步均已落地：

1. `BattleFieldModel` 增加变更事件（ScanAreaAdded / ScanAreasCleared / NodesChanged）+ `DestroyNode`
2. 新建 `BattleFieldController.cs`：创建 Model、订阅 Model 事件、调 `View.Initialize`
3. View 移除 EventBus 订阅（`OnTurnPhaseChanged`）与数据层操作（`AddScanOverlay`）；`BattleManager.Start` 改为从 Controller 获取 Model
4. TestInitiator 等外部写入口改经 ActionQueue / Model 写方法，手动 `RefreshVisuals` 已删除

> **场景接线（需在 Unity Editor 中手动完成）：** BattleFieldScene 中需在 BattleField GameObject 上新增 `BattleFieldController` 组件，绑定 `_config`（BattleFieldConfig.asset）、`_view`（同物体上的 BattleFieldView）、`_localPlayerId`；View 组件上的 `_localPlayerId` 字段已删除（该值移入 Controller）；TestInitiator 需新增 `_battleFieldController` 引用。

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
        if (coreCount <= 0) { gameObject.SetActive(false); return; }
        gameObject.SetActive(true);
        _countText.text = $"x{coreCount}";
        transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);   // 数字更新弹跳
    }

    private static Color GetBadgeColor(OverlayType type) => type switch
    {
        OverlayType.Ephemeral => new Color(1f, 0.9f, 0.3f),
        OverlayType.Persistent => new Color(0.3f, 0.9f, 0.3f),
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

public struct TurnPhaseEvent : IEvent { public TurnPhase Phase; }
```

> **注意：** `OverlayAddedEvent` / `OverlayBatchClearedEvent` 已于 v3.2 移除——被 BattleFieldModel 的 C# 变更事件（§10.4）取代。`TurnPhase` 枚举已更新为 5 值（见 turn-system-architecture.md）。

### 12.2 Model 变更事件

```csharp
// BattleFieldModel 的 C# 变更事件（非 EventBus，定义见 §10.4）：
//   ScanAreaAdded / ScanAreasCleared / NodesChanged / ScanAreaCountsChanged

// NodeModel 的 C# 变更事件（BattleFieldModel 内部订阅，定义见 §5.5）：
//   NodeCoreChange(nodeId, coreCount)
```

### 12.3 计划新增（回合系统用）

```csharp
// EventBus 新增：外部驱动的请求事件（见 turn-system-architecture.md §2 规则 3）
public struct CoresDeployedEvent : IEvent { }
public struct PlayerTurnEndRequestedEvent : IEvent { }
```

原计划（v2.2）的 `ScanEffectEvent` / `CorePlacedEvent` / `ScanShape` 取消——卡牌效果经 ActionQueue 的 GameAction 直接写 Model，Model 事件驱动视觉，无需中间命令事件。

---

## 13. 核心流程时序

### 13.1 扫描效果触发（v3.0 旧版 — 直接调用，已废弃）

```
扫描效果触发（CardSystem / 测试脚本）
    │
    │  调 BoardGeometry.GetCross(grid, row, col) → 覆盖节点列表
    │
    └─→ BattleFieldView.AddScanOverlay(Ephemeral, nodes)   // 已移除
            ├─→ Model.CountCoresInNodes(nodes) → coreCount
            ├─→ Model.AddScanArea(nodes, type, coreCount)
            ├─→ 遍历 nodes → GetOverlayFromPool()
            │     └─→ ScanAreaOverlay.Setup(sprite, color, GridToCanvasPos(row,col), cellSize)
            ├─→ GetBadgeFromPool() → Badge 初始化 (coreCount>0 才显示) + 弹性弹出
            └─→ EventBus<OverlayAddedEvent>.Publish(...)   // 已移除
```

### 13.2 扫描效果触发（当前实现 — BM 写 Model + Model 事件驱动）

```
CardSystem
    │
    │  BM.ActionQueue.Enqueue(new ScanAction(model, nodeIds, type))
    │
    └─→ ScanAction.Execute() → Model.AddScanArea(nodes, type, coreCount)
            │
            └─→ Model.ScanAreaAdded(scanGroupId, type, coreCount, nodes) 事件
                    └─→ BattleFieldController.OnScanAreaAdded(...)
                            └─→ View.AddScanOverlayVisual(...)   // 纯视觉
                                    ├─→ 遍历 nodes → ScanAreaOverlay.Setup(pos, cellSize)
                                    └─→ Badge 初始化 + 弹性弹出（不发布 EventBus 事件）
```

### 13.3 回合结束 — Ephemeral 清除（视觉链路已实现，BM 接入待回合系统第 2 步）

```
玩家点击「回合结束」
    │
    │  BM.EndPlayerTurn()                       // 待实现（当前为空方法）
    │
    ├─→ Model.ClearEphemeralAreas() → (clearedGroupIds, affectedNodeIds)
    │       └─→ Model.ScanAreasCleared(Ephemeral, groupIds, nodeIds) 事件
    │               └─→ BattleFieldController.OnScanAreasCleared(...)   // 已实现
    │                       └─→ View.ClearOverlayVisuals(...)           // 已实现
    │                               ├─→ ScanAreaOverlay.CanvasGroup.DOFade(0, 0.5s) → 回收池
    │                               ├─→ Badge Image.DOFade(0, 0.5s) → 回收池
    │                               └─→ 遍历 affectedNodeIds → RefreshNodeOverlay + RefreshVisuals
    │
    └─→ EventBus.Publish(PlayerTurnEndRequestedEvent)   // 待实现 → PlayerTurnState 自完成 → FSM 流转

    淡出动画（0.5s）与 EnemyTurn（2s 占位）并行，无需状态机等待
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

### 13.5 核心变动 → 徽章数字更新

```
核心变动（PlaceCore / MoveCore / RemoveCore / DestroyNode）
    │  NodeModel.AddCore / RemoveCore / Destroy()
    │      └─→ NodeCoreChange(nodeId, coreCount) 事件
    │              └─→ BattleFieldModel.OnNodeCoresChanged(nodeId, coreCount)
    │                      ├─→ _nodeToScanGroups 反查覆盖该节点的扫描组
    │                      ├─→ 逐组重算 CoreCount（CountCoresInNodes）
    │                      └─→ ScanAreaCountsChanged(changedGroupIds) 事件（仅计数变化的组）
    │                              └─→ BattleFieldController.OnScanAreaCountsChanged(...)
    │                                      └─→ View.RefreshBadgeCounts(groupIds)
    │                                              └─→ Badge.UpdateCount(coreCount)
    │                                                      （DOTween 弹跳；0 时隐藏）
```

---

## 14. 接口契约

### 14.1 旧版（v3.0）：外部直接调用 BattleFieldView

```
CardSystem / TestScript
    → BoardGeometry.GetCross(grid, row, col)              // 计算覆盖节点
    → BattleFieldView.AddScanOverlay(type, nodes)          // 直接入口（已移除）
```

外部不直接调 BattleFieldModel.AddScanArea——由 BattleFieldView 在内部调用。

### 14.2 当前（v3.2）：BM 写 Model，Model 事件驱动 View

```
CardSystem
    → BM.ActionQueue.Enqueue(new ScanAction(model, nodeIds, type))   // 唯一出口
        → ScanAction.Execute() → Model.AddScanArea(...)
            → Model.ScanAreaAdded 事件 → Controller → View.AddScanOverlayVisual(...)

TurnSystem（玩家点回合结束）
    → BM.EndPlayerTurn()                                              // 待接入
        → Model.ClearEphemeralAreas()
            → Model.ScanAreasCleared 事件 → Controller → View.ClearOverlayVisuals(...)
        → EventBus.Publish(PlayerTurnEndRequestedEvent)               // 待接入

CorePlacement（部署系统，未实现）
    → BM 门面 → Model.PlaceCore(...)
        → Model.NodesChanged 事件 → Controller → View.NodeViews[nid].RefreshVisuals()
```

### 14.3 与 TargetSelector

```
NodeView.OnPointerClick → EventBus<NodeClickedEvent>（会话内外一律发布，无 TargetSelector 直调）
    → BattleFieldTargetingAdapter.OnNodeClicked → TargetSelector.OnTargetClicked(nodeId)
        （会话内转发；合法性经 ValidIds 校验，Dimmed 节点点击被丢弃）
```

此路径不受 Controller 影响——它是节点级别的输入处理，点击经事件上报，会话桥接由适配器承担。

---

## 15. File Map

### 15.1 已实现

| Action | File |
|--------|------|
| **New** | `Assets/Scripts/Gameplay/BattleField/OverlayType.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BoardGeometry.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldConfig.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldModel.cs`（v3.2 扩展：变更事件 + DestroyNode） |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldView.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/ScanAreaOverlay.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Badge.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Node/NodeModel.cs` |
| **New** | `Assets/Scripts/Gameplay/BattleField/Node/NodeView.cs` |
| **New** | `Assets/Settings/BattleFieldConfig.asset` |
| **New** | `Assets/Scripts/Gameplay/BattleField/BattleFieldController.cs`（v3.2） |
| **Extend** | `Assets/Scripts/Utils/EventBus/Events.cs`（v3.2：移除 OverlayAddedEvent / OverlayBatchClearedEvent） |

### 15.2 计划中

| Action | File | 状态 |
|--------|------|------|
| **Extend** | `Assets/Scripts/Utils/EventBus/Events.cs` | 新增 CoresDeployedEvent、PlayerTurnEndRequestedEvent（回合系统第 2 步） |
| **Extend** | `Assets/Scripts/Managers/BattleManager.cs` | `EndPlayerTurn()` 写 Model.ClearEphemeralAreas + 广播请求事件（回合系统第 2 步） |

### 15.3 目录结构

```
Assets/Scripts/Gameplay/BattleField/
  ├── OverlayType.cs              （枚举 + CoreInfo + ScanAreaData）
  ├── BoardGeometry.cs            （静态几何工具类）
  ├── BattleFieldConfig.cs        （SO 配置：Grid / Layout / Overlay Visuals）
  ├── BattleFieldModel.cs         （纯 C# 数据模型）
  ├── BattleFieldView.cs          （Mono 视觉层 + 对象池）
  ├── ScanAreaOverlay.cs          （Mono 单节点叠层视觉组件）
  ├── BattleFieldController.cs    （Mono 事件驱动协调层）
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
| Overlay sprites × 2 | BattleFieldView | 视觉资源配置与布局参数混在同一组件 |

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

        public Color EphemeralOverlayColor = new Color(1f, 1f, 0.6f, 0.4f);
        public Color PersistentOverlayColor = new Color(0.4f, 1f, 0.4f, 0.3f);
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
| Overlay sprites × 2 | 已有参数，从 View 迁移到 Config。这些是数据（哪个类型对应哪个 sprite），不是 View 状态 |
| Overlay colors × 2 | 已有参数，从 View 迁移到 Config |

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
| 2026-08-15 | v3.1：BattleFieldController 设计确认 MVP——订阅 Model C# 变更事件（ScanAreaAdded / ScanAreasCleared / NodesChanged），不订阅 EventBus、不写数据；Model 由 Controller 创建（模块自包含），BattleManager.Start 从中获取引用；View 移除 EventBus 订阅与数据层操作，新增 Initialize / AddScanOverlayVisual / ClearOverlayVisuals 纯视觉方法；ScanEffectEvent / CorePlacedEvent 计划取消；OverlayAddedEvent / OverlayBatchClearedEvent 由 Model 事件取代；回合结束清除改由 BM.EndPlayerTurn 写 Model 触发 |
| 2026-08-15 | v3.2：MVP 重构落地。Model 新增 ScanAreaAdded / ScanAreasCleared / NodesChanged 事件 + DestroyNode，所有写方法内部广播；新建 BattleFieldController（创建 Model、订阅事件、驱动 View）；View 纯被动化（Initialize / AddScanOverlayVisual / ClearOverlayVisuals，移除 Awake 创建 Model、EventBus 订阅与 Overlay 事件发布）；EventBus 移除 OverlayAddedEvent / OverlayBatchClearedEvent；DamageAction 改走 Model.DestroyNode；BattleManager.Start 改为从 Controller 获取 Model；TestInitiator 改走 ActionQueue / Model 写方法并删除手动 RefreshVisuals |
| 2026-09-22 | v3.3：NodeModel 增加 NodeCoreChange 事件（AddCore/RemoveCore/Destroy 广播 nodeId + 核心总数），新增 Destroy() 统一清核心并置摧毁（移除 SetDestroyed）；BattleFieldModel 构造/ResetAll 订阅退订节点事件，OnNodeCoresChanged 反查覆盖扫描组重算 CoreCount 并广播 ScanAreaCountsChanged（仅计数变化的组）；DestroyNode 改走 NodeModel.Destroy；Controller 转发 ScanAreaCountsChanged → View.RefreshBadgeCounts → Badge.UpdateCount（DOTween 弹跳 + 归零隐藏） |
| 2026-09-22 | v3.4：OverlayType 移除 Destroyed（摧毁不再作为扫描叠层类型——摧毁是节点状态，视觉由 NodeView 按 IsDestroyed 底色渲染，叠层仅扫描产生）；BattleFieldModel 删除 AddScanArea 摧毁分支与 Priority 红色档；BattleFieldConfig 移除 DestroyedSprite / DestroyedOverlayColor；测试面板移除红色扫描选项 |
