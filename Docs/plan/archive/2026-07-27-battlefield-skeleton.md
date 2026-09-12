---
title: 战场骨架可视化 — 5×5 可点击棋盘 + 三色叠层生命周期
status: draft
last_updated: 2026-07-27
last_published: null
related:
  - Docs/gdd/systems/03-battlefield-node-system.md
  - Docs/architecture/code-module-architecture.html
---

# 战场骨架可视化实现计划

**目标：** 实现 5×5 可点击棋盘，以及三色扫描叠层（黄=临时/回合结束消失、绿=跨回合持续、红=永久摧毁）的完整生命周期。

**渲染方案：全 UGUI（Screen Space - Camera Canvas）。** GDD 确认：无 3D 空间交互需求、无 Z 轴旋转、光影用 Shader 模拟。纯 2D 平面棋盘的交互范式与 UGUI 完全匹配。

## 渲染架构

```
Screen Space - Camera Canvas 分层

Canvas "Battlefield" (Sorting Order: 0)
  └─ 5×5 网格背景 + 25 个 NodeView（Image + 叠层 + TMP 徽章）

Canvas "Hand" (Sorting Order: 1)
  └─ 手牌 CardView × N（Image + RectTransform + TMP 内容）

Canvas "Arrow" (Sorting Order: 2)
  └─ BezierArrowUI : MaskableGraphic（OnPopulateMesh 屏幕空间贝塞尔条带）

Canvas "Overlay" (Sorting Order: 3)
  └─ 扫描徽章（跨节点计数）、Intent 图标、Tooltip 浮层

Canvas "HUD" (Sorting Order: 10)
  └─ 结束回合按钮、余烬值、核心计数、阶段指示器

Canvas "Modal" (Sorting Order: 100)
  └─ 手动标记画板（5×5 笔记板，弹出式）
```

- 所有 Canvas 共享同一个 EventSystem + GraphicRaycaster
- Canvas 分层使动画在不同 Canvas 独立重建，避免手牌拖拽触发全棋盘重绘
- CanvasScaler（Scale With Screen Size，参考 1920×1080）免费分辨率适配

## 数据架构

```
BattlefieldManager : MonoBehaviour
  ├─ NodeModel[25]         纯 C#，实现 ITarget（EntityId / OwnerPlayerId / IsImmune / IsStealth）
  └─ NodeView[25]          继承 MonoBehaviour，实现 ITargetView（SetHighlight）
```

- **NodeModel** — 纯数据。实现 `ITarget` 接口，注册到 `TargetSelector._allTargets`，供 `TargetingFilter` 筛选合法目标
- **NodeView** — UGUI Image 组件。实现 `ITargetView`，注册到 `TargetSelector._views`，接收高亮指令。内部维护叠层列表，驱动自身视觉状态
- **BattlefieldManager** — 创建 25 个 NodeModel + 25 个 NodeView，管理网格布局，订阅 EventBus
- 当前阶段不设独立的 `BattlefieldModel` 纯 C# 容器类。待 AI/战斗逻辑需要脱离 Unity 读数据时再抽出，重构成本极低

## File Map

| Action | File | Responsibility |
|--------|------|----------------|
| **New** | `Assets/Scripts/Gameplay/Battlefield/OverlayType.cs` | `OverlayType` 枚举 (Yellow/Green/Red) + `NodeOverlay` 结构体 |
| **New** | `Assets/Scripts/Gameplay/Battlefield/NodeModel.cs` | 单节点数据模型，实现 `ITarget` |
| **New** | `Assets/Scripts/Gameplay/Battlefield/BattlefieldManager.cs` | MonoBehaviour：创建/管理 NodeModel[] + NodeView[]，EventBus 订阅 |
| **Rewrite** | `Assets/Scripts/Gameplay/Battlefield/NodeView.cs` | UGUI Image + 叠层管理 + DOTween 动画 + ITargetView |
| **Extend** | `Assets/Scripts/Utils/EventBus/Events.cs` | 添加 `NodeClickedEvent`、`OverlayChangedEvent`、`TurnPhaseEvent` |
| **New** | `Assets/Scripts/Gameplay/Battlefield/BattlefieldTestInitiator.cs` | 测试脚本：键盘快速验证三色叠层生命周期 |

### 目录调整

```
Assets/Scripts/Gameplay/Battlefield/   ← 统一战场代码
  ├── OverlayType.cs
  ├── NodeModel.cs
  ├── NodeView.cs         ← 从 Gameplay/Node/ 迁移
  ├── BattlefieldManager.cs
  └── BattlefieldTestInitiator.cs
```

### 不受影响的文件

- `CardView.cs` / `CardViewController.cs` / `CardViewFSM/` / `CardViewPool.cs` — 本次不动
- `HandView.cs` — 本次不动
- `TargetSelector.cs` / `ITarget.cs` / `ITargetView.cs` / `TargetingFilter.cs` — API 不动
- `EventBus/` — 只扩展 Events.cs，不改机制

## NodeView 设计

### 结构

```
NodeView (RectTransform, Image + BoxCollider2D 待后续改为 Image.raycastTarget)
  ├─ _overlayImage       Image（叠层显示，颜色/透明度由叠层状态驱动）
  ├─ _badgeText          TextMeshProUGUI（核心计数，默认隐藏）
  └─ _highlightBorder    Image（TargetSelector 高亮边框，Valid=绿 / Focused=黄）
```

- 单 `Image` 承载所有叠层视觉。叠层优先级在 C# 侧计算，`Image.color` 和 `Image.sprite` 切换到最高优先级叠层
- DOTween 动画目标始终是同一个 `Image`，无链式 Find 调用
- `_highlightBorder` 独立于叠层，确保瞄准高亮始终在最上层可见

### 叠层视觉

| 叠层 | Image.color | Image.sprite | DOTween |
|------|------------|-------------|---------|
| 无（底色） | 暗色棋盘格 | 默认格子 sprite | — |
| Yellow | 淡黄半透明 | 铅笔划痕 sprite | `DOColor` → 0.5s fade out |
| Green | 半透明绿 | 纯色方块 sprite（或 tint 底色） | `DOColor` 淡入 |
| Red | 红色 | 骷髅/红叉 sprite | `DOPunchScale` 弹入 |

### 叠层生命周期

```
添加 Yellow → _overlayImage.sprite = 铅笔划痕, _overlayImage.DOColor(淡黄, 0.2s)
收到 TurnPhaseEvent(End) → _overlayImage.DOColor(透明, 0.5s).OnComplete(() → 移除叠层)

添加 Green → _overlayImage.sprite = 纯色叠加, _overlayImage.DOColor(半透明绿, 0.3s)
core 状态变更 → 更新 sprite（如核心被摧毁时可能移除该扫描）

添加 Red → _overlayImage.sprite = 骷髅, _overlayImage.DOPunchScale(1.2f, 0.3s)
永久保留
```

## EventBus Events

```csharp
public struct NodeClickedEvent : IEvent { public int NodeId; }

public struct OverlayChangedEvent : IEvent {
    public int NodeId;
    public OverlayType Type;
    public bool IsAdded;
    public int CoreCount;
}

public struct TurnPhaseEvent : IEvent {
    public TurnPhase Phase;  // Start, Play, End
}
```

## 测试脚本 — 按键映射

| 按键 | 操作 |
|------|------|
| `1` | 随机 3 个节点加 Yellow overlay（模拟快速扫描） |
| `2` | 随机 2 个节点加 Green overlay（模拟精确侦察） |
| `3` | 随机 1 个节点加 Red overlay（模拟摧毁） |
| `T` | 发布 `TurnPhaseEvent(End)` — 清除所有黄色叠层（0.5s fade） |
| `R` | 重置所有叠层 |

## 网格布局

`BattlefieldManager` 在 `Awake()` 中计算 25 个 NodeView 的 `anchoredPosition`：

```csharp
float cellSize = 120f;  // Canvas 像素单位
Vector2 gridOrigin = new Vector2(-240f, 180f);  // 左下角
// row-major: index = row * 5 + col
// anchoredPosition = gridOrigin + new Vector2(col * cellSize, row * cellSize)
```

CanvasScaler 参考 1920×1080 自动缩放，网格在不同分辨率下等比适配。

## Implementation Order

1. `OverlayType.cs` + `NodeOverlay` 结构体
2. `NodeModel.cs` — 实现 ITarget
3. `Events.cs` — 扩展 NodeClicked / OverlayChanged / TurnPhase 事件
4. `NodeView.cs` — 重写为 UGUI Image + 叠层管理 + DOTween
5. `BattlefieldManager.cs` — 创建网格 + EventBus 订阅
6. `BattlefieldTestInitiator.cs` — 键盘验证
7. 场景配置 — Battlefield Canvas + BattlefieldManager + 25 个 NodeView

## Verification

1. Play → 5×5 网格均匀排列，25 个暗色格子可见
2. 点击任意格子 → `NodeClickedEvent` 发布（Console 可见）
3. 按 `1` → 3 个节点出现黄色叠层 + badge
4. 按 `T` → 黄色叠层 0.5s 渐隐消失（验证 ephemeral）
5. 按 `2` → 2 个节点出现绿色叠层，按 `T` 不消失（验证 persistent）
6. 按 `3` → 1 个节点出现红色叠层（验证 permanent）
7. 同一节点先 `1` 再 `3` → 红色覆盖黄色（验证优先级）
8. Badge 数字正确、DOPunchScale 弹入动画可见
