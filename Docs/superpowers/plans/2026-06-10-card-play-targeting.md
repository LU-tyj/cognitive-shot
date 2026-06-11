# Card Play & Targeting System Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implement the full card play flow — from hand to target selection to effect execution — as designed in `Docs/systems/card-play-targeting-design.md`.

**Architecture:** Extend the existing CardView MVC + FSM with new ChoosingState modes and DragState play logic. Add TargetController (L3) for valid target calculation and HandManager (L3) as the card lifecycle owner + play dispatcher. All cross-component communication via EventBus (S17, already done).

**Tech Stack:** Unity 6.x, C#, DOTween, Unity Splines, existing BaseStateMachine + EventBus.

---

## File Map

| File | Action | Responsibility |
|------|--------|----------------|
| `Assets/Scripts/Data/Card/TargetType.cs` | **Create** | `TargetType` enum + `TargetResult` struct |
| `Assets/Scripts/Data/Card/CardDataSo.cs` | Modify | Add `_targetType`, `_targetCount` fields |
| `Assets/Scripts/Gameplay/Card/CardModel.cs` | Modify | Delegate `TargetType`/`RequiresTarget` to `_data` |
| `Assets/Scripts/Utils/EventBus/Events.cs` | Modify | Add 8 new `IEvent` structs |
| `Assets/Scripts/Gameplay/Card/CardViewHandler.cs` | Modify | Add `SetPlayableBorder()` |
| `Assets/Scripts/Gameplay/Card/CardView.cs` | Modify | Add target fields, `SetChoosing()`/`ClearChoosing()`, `IsPointerInPlayZone()` |
| `Assets/Scripts/Gameplay/Card/CardViewFSM/CardViewFSM.cs` | Modify | New transitions: Hover→Choosing, Hover→Drag(conditional), Drag→打出 |
| `Assets/Scripts/Gameplay/Card/CardViewFSM/CardViewStates/ChoosingState.cs` | **Rewrite** | Full 3-mode implementation |
| `Assets/Scripts/Gameplay/Card/CardViewFSM/CardViewStates/DragState.cs` | Modify | Add PlayZone check on exit, emit CardPlayRequested |
| `Assets/Scripts/Gameplay/TargetController.cs` | **Create** | Valid target calculation (L3) |
| `Assets/Scripts/Gameplay/HandManager.cs` | **Create** | Hand lifecycle + PlayCard dispatch (L3) |
| `Assets/Scripts/Utils/Tools/BezierArrows.cs` | **Create** | Recreate Bezier arrow singleton (was removed in refactor) |
| `Assets/Scripts/UI/BattlefieldView.cs` | **Create** | Node rendering + dim/highlight response (L6) |

---

### Task 1: TargetType enum + TargetResult struct

**Files:**
- Create: `Assets/Scripts/Data/Card/TargetType.cs`

- [ ] **Step 1: Create the file**

```csharp
namespace Data.Card
{
    public enum TargetType
    {
        None,
        SingleNode,
        AreaNode,
        SelfCore,
        MultiNode
    }

    public struct TargetResult
    {
        public string[] NodeIds;
        public string[] CoreIds;

        public static TargetResult None => new TargetResult();

        public bool HasTarget => (NodeIds != null && NodeIds.Length > 0)
                              || (CoreIds != null && CoreIds.Length > 0);
    }
}
```

- [ ] **Step 2: Verify** — Open Unity, confirm no compilation errors.

---

### Task 2: Extend CardDataSO + CardModel

**Files:**
- Modify: `Assets/Scripts/Data/Card/CardDataSo.cs`
- Modify: `Assets/Scripts/Gameplay/Card/CardModel.cs`

- [ ] **Step 1: Add fields to CardDataSO**

In `CardDataSo.cs`, after `_baseDamage`:

```csharp
[SerializeField] private TargetType _targetType = TargetType.None;
[SerializeField] private int _targetCount = 1;

public TargetType TargetType => _targetType;
public int TargetCount => _targetCount;
public bool RequiresTarget => _targetType != TargetType.None;
```

- [ ] **Step 2: Add delegate properties to CardModel**

In `CardModel.cs`:

```csharp
public TargetType TargetType => _data.TargetType;
public int TargetCount => _data.TargetCount;
public bool RequiresTarget => _data.RequiresTarget;
```

---

### Task 3: Add new IEvent types

**Files:**
- Modify: `Assets/Scripts/Utils/EventBus/Events.cs`

- [ ] **Step 1: Add all events**

Append after existing structs in `Events.cs`:

```csharp
// ── 出牌流程 ────────────────────────────────────

public struct CardPlayRequested : IEvent
{
    public string CardId;
    public Data.Card.TargetResult Target;
}

public struct CardPlayed : IEvent
{
    public string CardId;
    public string Message;   // 给玩家的反馈文本
}

public struct CardPlayRejected : IEvent
{
    public string CardId;
    public string Reason;
}

// ── 可打出性 ────────────────────────────────────

public struct CardPlayabilityChanged : IEvent
{
    public string CardId;
    public bool IsPlayable;
    public string Reason;
}

// ── 目标选择 ────────────────────────────────────

public struct EnterTargetMode : IEvent
{
    public string CardId;
    public Data.Card.TargetType Type;
    public int RequiredCount;
}

public struct ExitTargetMode : IEvent { }

public struct HighlightNodes : IEvent
{
    public string[] NodeIds;
    public bool IsValid;
}

public struct BattlefieldDimRequest : IEvent
{
    public bool IsDimmed;
    public string[] HighlightedNodes;
}

// ── 手牌变化 ────────────────────────────────────

public struct HandChanged : IEvent
{
    public int CardCount;
}
```

- [ ] **Step 2: Verify** — EventBus auto-discovers via `PredefinedAssemblyUtil.GetTypes(typeof(IEvent))`, no manual registration needed. Open Unity, confirm no compilation errors.

---

### Task 4: CardViewHandler.SetPlayableBorder

**Files:**
- Modify: `Assets/Scripts/Gameplay/Card/CardViewHandler.cs`

- [ ] **Step 1: Add border method**

In `CardViewHandler.cs`, add inside `#region 卡牌视觉效果调控接口`:

```csharp
public void SetPlayableBorder(bool playable)
{
    if (_sr == null) return;

    if (playable)
    {
        // 绿色描边：通过 SpriteRenderer 的 color 叠加或 material property
        _sr.material.SetColor("_OutlineColor", Color.green);
        _sr.material.SetFloat("_OutlineWidth", 0.05f);
    }
    else
    {
        _sr.material.SetColor("_OutlineColor", Color.gray);
        _sr.material.SetFloat("_OutlineWidth", 0.02f);
    }
}
```

> **Note:** If the sprite material doesn't support outline shader yet, this step uses a placeholder. For MVP, use `_sr.color = playable ? Color.white : Color.gray` as fallback (grays the whole card when unplayable).

**Fallback implementation (MVP):**

```csharp
public void SetPlayableBorder(bool playable)
{
    if (_sr == null) return;
    // MVP 简化版：不可用卡牌整体变灰
    _sr.color = playable ? Color.white : new Color(0.5f, 0.5f, 0.5f);
}
```

---

### Task 5: CardView — add target fields + Choosing methods + PlayZone detection

**Files:**
- Modify: `Assets/Scripts/Gameplay/Card/CardView.cs`

- [ ] **Step 1: Add fields (after existing group ② flags)**

```csharp
// ── 数据快照（由外部绑定 CardModel 时写入）──
public TargetType TargetType { get; set; }
public int TargetCount { get; set; }
public bool RequiresTarget { get; set; }

// ── ChoosingState 专用标志位（③组）──
public bool ChooseCancelled { get; set; }
```

- [ ] **Step 2: Add SetChoosing / ClearChoosing methods**

In `#region 状态调用方法`, after `SetDrag()`:

```csharp
public void SetChoosing()
{
    _handler.KillAll();
    _handler.ScaleTo(Vector3.one * 1.15f, 0.15f);
    _handler.MoveTo(OriginalPosition + Vector3.up * 0.3f, 0.15f);
    _handler.SetSortingOrder(99);
    _handler.SetOperating(true);
}

public void ClearChoosing()
{
    _handler.SetOperating(false);
    _handler.KillAll();
    // 回到手牌原位
    _handler.ScaleTo(Vector3.one, 0.2f);
    _handler.MoveTo(OriginalPosition, 0.2f);
    _handler.RotateTo(OriginalRotation, 0.2f);
    _handler.SetSortingOrder(_baseSortingOrder);
}
```

- [ ] **Step 3: Add PlayZone detection**

In `CardView.cs`, add:

```csharp
private static int _playZoneLayer = -1;

public static bool IsPointerInPlayZone()
{
    if (_playZoneLayer < 0)
        _playZoneLayer = LayerMask.NameToLayer("PlayZone");

    var ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
    return Physics.Raycast(ray, out _, float.MaxValue, 1 << _playZoneLayer);
}
```

- [ ] **Step 4: Add OnPointerClick 右键处理**

Modify `OnPointerClick` to set `ChooseCancelled` on right-click:

```csharp
public void OnPointerClick(PointerEventData eventData)
{
    if (eventData.button == PointerEventData.InputButton.Left)
        IsSelected = !IsSelected;
    else if (eventData.button == PointerEventData.InputButton.Right)
    {
        IsSelected = false;
        ChooseCancelled = true;
    }
}
```

---

### Task 6: CardViewFSM — new transitions

**Files:**
- Modify: `Assets/Scripts/Gameplay/Card/CardViewFSM/CardViewFSM.cs`

- [ ] **Step 1: Add ChoosingState instance**

After `_disabledState` declaration:

```csharp
private readonly ChoosingState _choosingState;
```

In constructor, after `_disabledState` creation:

```csharp
_choosingState = Create<ChoosingState>(view);
```

- [ ] **Step 2: Replace RegisterTransitions**

```csharp
private void RegisterTransitions()
{
    // Idle ↔ Hover
    At(_idleState, _hoverState, () => _view.IsPointerOver && !_view.IsDragging && !_view.IsDisabled);
    At(_hoverState, _idleState, () => !_view.IsPointerOver && !_view.IsDragging && !_view.IsSelected);

    // Hover → Choosing（点击选中，所有卡牌都进）
    At(_hoverState, _choosingState, () => _view.IsSelected);

    // Hover → Drag（仅无目标牌可拖拽打出）
    At(_hoverState, _dragState, () => _view.IsDragging && !_view.RequiresTarget);

    // Drag → Idle：松手且不在 PlayZone
    At(_dragState, _idleState, () => !_view.IsDragging && !CardView.IsPointerInPlayZone());

    // Drag → [打出] → Idle：DragState 内部发事件后置 IsSelected=false 自然回落
    // （转换由 DragState.OnExit 中的 PlayZone 检测处理，见 DragState Task 8）

    // Choosing → Idle：右键取消 / 外部清理
    At(_choosingState, _idleState, () => _view.ChooseCancelled || !_view.IsSelected);

    // Disabled
    Any(_disabledState, () => _view.IsDisabled);
    At(_disabledState, _idleState, () => !_view.IsDisabled);
}
```

> **Drag → [打出] 路径说明：** DragState.OnExit 检测到鼠标在 PlayZone 内时，发 `CardPlayRequested` 并将 `IsSelected=false`。下一帧 `!IsDragging && !IsSelected` 满足 → Drag→Idle 转换，自然回落。不需要单独的"打出"状态。

---

### Task 7: ChoosingState — full implementation

**Files:**
- Rewrite: `Assets/Scripts/Gameplay/Card/CardViewFSM/CardViewStates/ChoosingState.cs`

- [ ] **Step 1: Write ChoosingState**

```csharp
using System.Collections.Generic;
using Data.Card;
using UnityEngine;
using UnityEngine.InputSystem;
using Utils.EventBus;

namespace Gameplay.Card.FSM
{
    public class ChoosingState : CardViewState
    {
        private enum Mode { NoTarget, SingleTarget, MultiTarget }
        private Mode _mode;
        private TargetResult _pendingTarget;
        private string _lastHoveredNodeId;
        private int _requiredCount;

        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetChoosing();
            _pendingTarget = new TargetResult();
            _lastHoveredNodeId = null;

            _mode = Owner.RequiresTarget
                ? (Owner.TargetCount > 1 ? Mode.MultiTarget : Mode.SingleTarget)
                : Mode.NoTarget;

            _requiredCount = Owner.TargetCount;

            switch (_mode)
            {
                case Mode.NoTarget:
                    break;

                case Mode.SingleTarget:
                    EventBus<EnterTargetMode>.Publish(new EnterTargetMode
                    {
                        CardId = "",       // 由接收方通过上下文获取
                        Type = Owner.TargetType,
                        RequiredCount = 1
                    });
                    BezierArrows.Instance.Show(Owner.transform.position);
                    break;

                case Mode.MultiTarget:
                    EventBus<EnterTargetMode>.Publish(new EnterTargetMode
                    {
                        Type = Owner.TargetType,
                        RequiredCount = _requiredCount
                    });
                    EventBus<BattlefieldDimRequest>.Publish(new BattlefieldDimRequest
                    {
                        IsDimmed = true,
                        HighlightedNodes = new string[0]  // TargetController 后续更新
                    });
                    break;
            }
        }

        public override void OnUpdate()
        {
            base.OnUpdate();

            switch (_mode)
            {
                case Mode.NoTarget:
                    UpdateNoTarget();
                    break;
                case Mode.SingleTarget:
                    UpdateSingleTarget();
                    break;
                case Mode.MultiTarget:
                    UpdateMultiTarget();
                    break;
            }
        }

        public override void OnExit()
        {
            base.OnExit();

            if (_mode == Mode.SingleTarget)
                BezierArrows.Instance.Hide();

            EventBus<ExitTargetMode>.Publish(new ExitTargetMode());

            if (_mode == Mode.MultiTarget)
            {
                EventBus<BattlefieldDimRequest>.Publish(new BattlefieldDimRequest
                {
                    IsDimmed = false,
                    HighlightedNodes = new string[0]
                });
            }

            Owner.ClearChoosing();
            Owner.ChooseCancelled = false;
            Owner.IsSelected = false;
        }

        private void UpdateNoTarget()
        {
            if (Mouse.current.leftButton.wasPressedThisFrame
                && CardView.IsPointerInPlayZone())
            {
                ConfirmPlay(TargetResult.None);
            }
        }

        private void UpdateSingleTarget()
        {
            BezierArrows.Instance.UpdateEndPoint(Mouse.current.position.ReadValue());

            var nodeId = RaycastToNodeId();
            if (nodeId != _lastHoveredNodeId)
            {
                _lastHoveredNodeId = nodeId;
                if (nodeId != null)
                {
                    EventBus<HighlightNodes>.Publish(new HighlightNodes
                    {
                        NodeIds = new[] { nodeId },
                        IsValid = true
                    });
                }
                else
                {
                    EventBus<HighlightNodes>.Publish(new HighlightNodes
                    {
                        NodeIds = new string[0],
                        IsValid = false
                    });
                }
            }

            if (Mouse.current.leftButton.wasPressedThisFrame && _lastHoveredNodeId != null)
            {
                ConfirmPlay(new TargetResult { NodeIds = new[] { _lastHoveredNodeId } });
            }
        }

        private void UpdateMultiTarget()
        {
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                var nodeId = RaycastToNodeId();
                if (nodeId == null) return;

                var list = _pendingTarget.NodeIds == null
                    ? new List<string>()
                    : new List<string>(_pendingTarget.NodeIds);

                if (list.Contains(nodeId))
                    list.Remove(nodeId);
                else
                    list.Add(nodeId);

                _pendingTarget.NodeIds = list.ToArray();

                // 更新高亮
                EventBus<BattlefieldDimRequest>.Publish(new BattlefieldDimRequest
                {
                    IsDimmed = true,
                    HighlightedNodes = _pendingTarget.NodeIds
                });

                if (list.Count >= _requiredCount)
                    ConfirmPlay(_pendingTarget);
            }
        }

        private void ConfirmPlay(TargetResult target)
        {
            EventBus<CardPlayRequested>.Publish(new CardPlayRequested
            {
                CardId = "", // HandManager 收到后通过上下文匹配
                Target = target
            });
            Owner.IsSelected = false;  // 触发 FSM 转回 Idle
        }

        private static string RaycastToNodeId()
        {
            var ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out var hit, float.MaxValue, LayerMask.GetMask("BattlefieldNode")))
            {
                var nodeTarget = hit.collider.GetComponent<INodeTarget>();
                return nodeTarget?.NodeId;
            }
            return null;
        }
    }
}
```

> **Note:** `INodeTarget` 接口需要在 BattlefieldNode 的 View 上实现（不在本任务范围）。MVP 可用 Tag 代替：`if (hit.collider.CompareTag("BattlefieldNode")) return hit.collider.name;`。

- [ ] **Step 2: Handle CardPlayRejected** — ChoosingState doesn't directly subscribe. CardView should subscribe in Awake and set `ChooseCancelled` if rejected (so ChoosingState exits). This will be added when CardView's subscription list grows. For now, the Rejected path is covered by Task 10 (HandManager).

---

### Task 8: DragState — add PlayZone check

**Files:**
- Modify: `Assets/Scripts/Gameplay/Card/CardViewFSM/CardViewStates/DragState.cs`

- [ ] **Step 1: Replace DragState**

```csharp
using UnityEngine.InputSystem;
using Utils.EventBus;

namespace Gameplay.Card.FSM
{
    public class DragState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetDrag();
        }

        public override void OnUpdate()
        {
            base.OnUpdate();
            Owner.FollowMouse();
        }

        public override void OnExit()
        {
            base.OnExit();

            // 松手时在 PlayZone 内 → 打出
            if (!Owner.IsDragging && CardView.IsPointerInPlayZone())
            {
                EventBus<CardPlayRequested>.Publish(new CardPlayRequested
                {
                    CardId = "",  // HandManager 通过上下文匹配
                    Target = Data.Card.TargetResult.None
                });
            }

            Owner.ClearDrag();
            Owner.IsSelected = false;
        }
    }
}
```

> **关键：** `!Owner.IsDragging` 是进入 OnExit 的前置条件（`IsDragging` 在 `OnEndDrag` 时已被 Unity 设为 false），但 OnExit 是由 `!IsDragging` 触发的 FSM 转换。这里的 `!Owner.IsDragging` 是防御性检查。

---

### Task 9: TargetController

**Files:**
- Create: `Assets/Scripts/Gameplay/TargetController.cs`

- [ ] **Step 1: Create TargetController**

```csharp
using System.Collections.Generic;
using Data.Card;

namespace Gameplay
{
    /// <summary>
    /// L3 — 根据卡牌的 TargetType 计算合法目标。
    /// 依赖 BattlefieldManager 和 CoreManager（通过构造函数注入）。
    /// MVP 阶段：若依赖系统未实现，返回空列表（无高亮但不报错）。
    /// </summary>
    public class TargetController
    {
        public List<string> GetValidTargets(TargetType type, int targetCount, int playerId)
        {
            // MVP 占位：返回空列表
            // 实现后根据 type 查询 BattlefieldManager / CoreManager
            return new List<string>();
        }

        public int CountValidTargets(TargetType type, int targetCount, int playerId)
        {
            return GetValidTargets(type, targetCount, playerId).Count;
        }

        public bool IsValidTarget(TargetType type, string nodeOrCoreId, int playerId)
        {
            return GetValidTargets(type, 1, playerId).Contains(nodeOrCoreId);
        }
    }
}
```

> **Note:** 完整实现需要 BattlefieldManager（S2）和 CoreManager（S3）先完成。MVP 阶段用占位即可，ChoosingState 的箭头/高亮仍能正常运行——只是所有节点都合法。当 S2/S3 完成后，在此处添加实际过滤逻辑。

---

### Task 10: HandManager

**Files:**
- Create: `Assets/Scripts/Gameplay/HandManager.cs`

- [ ] **Step 1: Create HandManager**

```csharp
using System.Collections.Generic;
using Data.Card;
using Gameplay.Card;
using UI;
using Utils.EventBus;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// L3 — 手牌生命周期管理 + 出牌验证与调度。
    /// 通过构造函数注入 HandView（L6）和 TargetController（L3）。
    /// CardEffectEngine 和 EnergySystem 在 MVP 完成后注入。
    /// </summary>
    public class HandManager
    {
        private readonly List<CardModel> _handModels = new();
        private readonly HandView _handView;
        private readonly TargetController _targetController;
        private int _playerId;

        public HandManager(HandView handView, TargetController targetController)
        {
            _handView = handView;
            _targetController = targetController;
        }

        public void Initialize(int playerId, List<CardDataSo> startingDeck)
        {
            _playerId = playerId;
            SubscribeEvents();
        }

        private void SubscribeEvents()
        {
            EventBus<CardPlayRequested>.Subscribe(new EventBinding<CardPlayRequested>(OnCardPlayRequested));
        }

        // ── 手牌管理 ──────────────────────────────

        public void AddCard(CardModel card)
        {
            _handModels.Add(card);
            // CardViewFactory.Create(card) → _handView.AddCard(cardView)
            // （CardViewFactory 在后续任务实现）
            PublishHandChanged();
        }

        public void RemoveCard(CardModel card)
        {
            _handModels.Remove(card);
            // _handView.RemoveCard(cardView)
            PublishHandChanged();
        }

        public IReadOnlyList<CardModel> GetHand() => _handModels;

        // ── 可打出性 ──────────────────────────────

        public bool CanPlay(CardModel card, out string reason)
        {
            reason = null;

            // 费用检查（MVP 占位：EnergySystem 未实现时跳过）
            // if (card.EffectiveCost > _energySystem.GetCurrentEnergy())
            // { reason = "费用不足"; return false; }

            // 目标检查
            if (card.RequiresTarget)
            {
                int validCount = _targetController.CountValidTargets(
                    card.TargetType, card.TargetCount, _playerId);
                if (validCount == 0)
                {
                    reason = "无可用目标";
                    return false;
                }
            }

            return true;
        }

        public void RefreshAllPlayability()
        {
            foreach (var model in _handModels)
            {
                bool playable = CanPlay(model, out var reason);
                EventBus<CardPlayabilityChanged>.Publish(new CardPlayabilityChanged
                {
                    CardId = model.CardId,
                    IsPlayable = playable,
                    Reason = reason
                });
            }
        }

        // ── 打出调度 ──────────────────────────────

        private void OnCardPlayRequested(CardPlayRequested e)
        {
            var model = _handModels.Find(m => m.CardId == e.CardId);
            if (model == null) return;

            if (!CanPlay(model, out var reason))
            {
                EventBus<CardPlayRejected>.Publish(new CardPlayRejected
                {
                    CardId = e.CardId,
                    Reason = reason
                });
                return;
            }

            // 从手牌移除
            RemoveCard(model);

            // 执行效果（MVP 占位：CardEffectEngine 未实现时记录日志）
            Debug.Log($"[HandManager] PlayCard: {model.CardId}, Target nodes: {string.Join(",", e.Target.NodeIds ?? new string[0])}");
            // var result = _effectEngine.ExecuteCard(model, e.Target);

            // 通知打出完成
            EventBus<CardPlayed>.Publish(new CardPlayed
            {
                CardId = e.CardId,
                Message = $"打出 {model.CardId}"
            });
        }

        private void PublishHandChanged()
        {
            EventBus<HandChanged>.Publish(new HandChanged
            {
                CardCount = _handModels.Count
            });
        }
    }
}
```

> **Note:** 此 Task 的 HandManager 是 MVP 骨架。能量检查（`EnergySystem`）和效果执行（`CardEffectEngine`）在对应系统完成后接入。`CardViewFactory` 在后续任务另行实现。

---

### Task 11: BezierArrows — recreate

**Files:**
- Create: `Assets/Scripts/Utils/Tools/BezierArrows.cs`

- [ ] **Step 1: Create BezierArrows singleton**

```csharp
using UnityEngine;
using UnityEngine.Splines;

namespace Utils.Tools
{
    /// <summary>
    /// 单目标选择时的贝塞尔曲线箭头。
    /// 从卡牌位置指向鼠标，使用 Unity Splines 的 BezierKnot。
    /// </summary>
    public class BezierArrows : MonoBehaviour
    {
        public static BezierArrows Instance { get; private set; }

        [SerializeField] private SplineContainer _splineContainer;
        [SerializeField] private GameObject _arrowNodePrefab;
        [SerializeField] private int _nodeCount = 12;
        [SerializeField] private float _arcHeight = 1.5f;

        private GameObject[] _arrowNodes;
        private Vector3 _startPoint;
        private bool _isShowing;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _arrowNodes = new GameObject[_nodeCount];
            for (int i = 0; i < _nodeCount; i++)
            {
                _arrowNodes[i] = Instantiate(_arrowNodePrefab, transform);
                _arrowNodes[i].SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Show(Vector3 startPoint)
        {
            _startPoint = startPoint;
            _isShowing = true;
            foreach (var node in _arrowNodes)
                node.SetActive(true);
        }

        public void UpdateEndPoint(Vector2 screenPos)
        {
            if (!_isShowing) return;

            var endPoint = Camera.main.ScreenPointToWorldPoint(
                new Vector3(screenPos.x, screenPos.y, -Camera.main.transform.position.z));

            var spline = _splineContainer.Spline;
            var knot0 = new BezierKnot(_startPoint);
            var midPoint = (_startPoint + endPoint) * 0.5f + Vector3.up * _arcHeight;
            var knot1 = new BezierKnot(endPoint);

            spline.Clear();
            spline.Add(knot0);
            spline.Add(knot1);
            spline.SetTangentMode(0, TangentMode.AutoSmooth);
            spline.SetTangentMode(1, TangentMode.AutoSmooth);

            PlaceNodesAlongSpline(spline, _arrowNodes.Length);
        }

        private void PlaceNodesAlongSpline(Spline spline, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                _arrowNodes[i].transform.position = _splineContainer.transform.TransformPoint(
                    spline.EvaluatePosition(t));
            }
        }

        public void Hide()
        {
            _isShowing = false;
            foreach (var node in _arrowNodes)
                node.SetActive(false);
        }
    }
}
```

> **Note:** 需要在场景中创建 `BezierArrows` GameObject，挂载此脚本，并在 SplineContainer 中配置初始 Spline。`_arrowNodePrefab` 需要包含 `SpriteRenderer` 的预制体。这些是 Unity Editor 操作，不在代码实现范围内。

---

### Task 12: BattlefieldView

**Files:**
- Create: `Assets/Scripts/UI/BattlefieldView.cs`

- [ ] **Step 1: Create BattlefieldView**

```csharp
using System.Collections.Generic;
using UnityEngine;
using Utils.EventBus;

namespace UI
{
    /// <summary>
    /// L6 — 战场节点视图管理。响应 HighlightNodes / BattlefieldDimRequest 事件。
    /// MVP：管理节点 SpriteRenderer 的颜色/alpha 切换。
    /// </summary>
    public class BattlefieldView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _dimOverlay;  // 全屏虚化遮罩

        private void Awake()
        {
            EventBus<HighlightNodes>.Subscribe(new EventBinding<HighlightNodes>(OnHighlightNodes));
            EventBus<BattlefieldDimRequest>.Subscribe(new EventBinding<BattlefieldDimRequest>(OnDimRequest));
        }

        private void OnHighlightNodes(HighlightNodes e)
        {
            // 遍历子节点，匹配 NodeId → 设置高亮颜色
            foreach (Transform child in transform)
            {
                var nodeView = child.GetComponent<INodeTarget>();
                if (nodeView == null) continue;

                bool highlight = System.Array.IndexOf(e.NodeIds, nodeView.NodeId) >= 0;
                var sr = child.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.color = highlight
                        ? (e.IsValid ? Color.green : Color.red)
                        : Color.white;
                }
            }
        }

        private void OnDimRequest(BattlefieldDimRequest e)
        {
            if (_dimOverlay != null)
            {
                _dimOverlay.alpha = e.IsDimmed ? 0.6f : 0f;
                _dimOverlay.blocksRaycasts = e.IsDimmed;  // 阻止点击穿透到被遮节点
            }

            // 高亮指定节点
            if (e.HighlightedNodes != null)
            {
                foreach (Transform child in transform)
                {
                    var nodeView = child.GetComponent<INodeTarget>();
                    if (nodeView == null) continue;

                    bool selected = System.Array.IndexOf(e.HighlightedNodes, nodeView.NodeId) >= 0;
                    var sr = child.GetComponent<SpriteRenderer>();
                    if (sr != null)
                        sr.color = selected ? Color.yellow : new Color(0.3f, 0.3f, 0.3f);
                }
            }
        }
    }
}
```

> **Note:** `INodeTarget` 接口需要定义。场景中需要有 BattlefieldView GameObject，其子节点为战场节点（带 Collider + SpriteRenderer + INodeTarget 实现）。这些是 Unity Editor 操作。

---

### Task 13: PlayZone setup (Unity Editor)

**Description:** 场景中创建 PlayZone 区域。

- [ ] **Step 1: Create PlayZone GameObject** in SampleScene:
  - Empty GameObject named "PlayZone"
  - Set Layer to "PlayZone" (create the layer if it doesn't exist)
  - Add `BoxCollider` with `IsTrigger = true`
  - Position: spans from HandView top to battlefield bottom
  - Size: wide enough to cover the full screen width at the appropriate depth

- [ ] **Step 2: Verify** — `CardView.IsPointerInPlayZone()` returns true when mouse is above the hand area.

---

### Task 14: Wire everything in BattleManager（待后续系统完成后）

This task is deferred until all systems (S2-S5) are implemented.

**Files:**
- Create or modify scene entry point to instantiate HandManager and wire dependencies.

```csharp
// In BattleManager.Awake():
var targetController = new TargetController(/* battlefield, coreManager */);
var handManager = new HandManager(handView, targetController);
handManager.Initialize(playerId, startingDeck);

// Subscribe to state changes for playability updates
EventBus<EnergyChanged>.Subscribe(_ => handManager.RefreshAllPlayability());
EventBus<NodeInfoStateChanged>.Subscribe(_ => handManager.RefreshAllPlayability());
```

---

## Task Summary

| # | Task | Depends On | Can Do Now? |
|---|------|-----------|-------------|
| 1 | TargetType enum + TargetResult | None | Yes |
| 2 | CardDataSO + CardModel | Task 1 | Yes |
| 3 | IEvent types | Task 1 | Yes |
| 4 | CardViewHandler.SetPlayableBorder | None | Yes |
| 5 | CardView fields + methods | Task 1 | Yes |
| 6 | CardViewFSM transitions | Task 5 | Yes |
| 7 | ChoosingState full implementation | Tasks 1, 3, 5 | Yes* |
| 8 | DragState extension | Tasks 1, 3, 5 | Yes |
| 9 | TargetController | None (MVP placeholder) | Yes |
| 10 | HandManager | Tasks 1, 3, 9 | Yes |
| 11 | BezierArrows recreate | None (requires scene setup) | Code: Yes / Scene: No |
| 12 | BattlefieldView | Tasks 3, INodeTarget interface | Code: Yes / Scene: No |
| 13 | PlayZone setup | None (Unity Editor) | Scene only |
| 14 | BattleManager wiring | S2-S5 completed | No |

> *ChoosingState can be coded now. SingleTarget mode's BezierArrows call is wrapped in null-check for now.

**Recommended first session:** Tasks 1–8 (data + events + FSM changes). These change existing code and are the core of this spec. Tasks 9–14 add new files and can follow.

---

## Validation

After each task: Open Unity, enter Play mode. Verify:
1. No compilation errors
2. CardView still functions (Idle/Hover/Drag/Disabled states unchanged)
3. ChoosingState activates on click (card stays in place, arrow visible for single-target cards)
4. DragState drags card and shows green/gray playability
5. PlayZone detection works (drag to upper area = card played)
