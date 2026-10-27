---
title: "卡牌视图 UGUI 重构设计规格"
status: reviewing
last_updated: 2026-10-26
last_published: null
related: [card-view-architecture.md, card-play-targeting-design.md, ../target/target-system-architecture.md, ../../gdd/systems/04-card-system.md, ../../gdd/core/02-core-rules.md]
---

# 卡牌视图 UGUI 重构设计规格

## 2026-10-26 实现同步

HandView 在 Buff/Modifier、手牌、HP、回合、出牌及队列状态变化时标 dirty，LateUpdate 合并一次 RefreshCardStates。数值来自同一个 CardResolver，支付高亮共用 CostSystem，预览不构造 ResolvedCost/ActionContext。进入选择会话继续保持 Playable=false。

CardViewController.ApplyCostPresentation 转发数值/原始花色到 CardView.RenderCost；元数据绑定不再直接读取模板费用。CardUIView 静态展示只读 CardModel 基础值。两者均显示 0c/HP；N<M 保留重复原始槽并明确“任选N个”，宝石容量不足用摘要显示完整要求，不截断支付规则。现有只有宝石的 prefab 由视图运行时创建 CostSummary 文本，沿用名称字体；没有重做布局。

HandView.RetainForUse 暂留已提交视图，SyncHand 从手牌集合移除但不回收，动画回调 ReleaseAfterUse。Reset 清模型、CardId、选择/会话/费用提示；集中事件订阅 OnDisable 退订，保留视图在销毁时释放。

独立编译已通过。实际文字可读性（含中文字体）、费用标签位置/重叠、动画时序和池化复用仍需 Unity Play Mode 视觉验收，见 [实施记录](../../plan/2026-10-26-card-modifier-implementation.md)。


**项目：** Cognitive Shot
**版本：** v3.1（出牌手势统一 + 会话视图契约）
**状态：** Reviewing
**最后更新：** 2026-08-27

---

## 1. 概述

### 1.1 背景与目标

卡牌渲染载体从 **SpriteRenderer + BoxCollider（世界空间）** 迁移为 **UGUI 驱动**（`Image` / `TextMeshProUGUI` + `GraphicRaycaster`）。卡牌布局依据 GDD §2.4.7 费用 UI 规范与 `Docs/ui-mockups/card-ui-demo.html` 视觉规范，具体层级以 CardUIScene 中 Card 对象为准。

本次重构范围（已确认）：

1. **卡牌数据** — CardDataSo / CardModel 对齐 GDD（花色、类型、稀有度、代价表达式）
2. **卡牌元素引用** — 新 UGUI 版 CardView 持有全部卡面元素引用
3. **卡牌交互显示控制** — CardViewController 的 UGUI 适配（射线、排序、跟手、置灰）
4. **卡面特效** — 混合方案：自定义 UGUI Shader（呼吸光晕/描边/流光）+ DOTween（transform 与材质参数动画）
5. **HandView 最小适配** — 保留 Spline 布局结构，仅适配新接口；坐标转换遗留问题标注为已知问题

v3.1 起纳入：出牌手势（§4.5/§5/§6）与会话视图契约（§4.6）。仍不在范围：CardPlayer 结算链路、HandView 的 Playable/InteractState 接线（TargetSystem 落地时进行）、手牌布局专项（分辨率适配）。

### 1.2 组件架构

```
CardDataSo (ScriptableObject)          ← 静态卡牌模板（对齐 GDD）
  └─ ToModel() ──┐
                 ▼
CardModel (纯C#)                       ← 运行时本体（暴露 Type/Suits/Rarity/Cost）
                 │
                 │ CardViewPool.Get(model) → Initialize(model)
                 ▼
CardViewController (MB, Card 根)       ← 输入标志位 + FSM owner + 状态视觉调用 + ITargetView
  ├─ 标志位: IsPointerOver / IsDragging / IsSelected / IsDisabled / IsPlayable / IsPlayed
  └─ CardViewFSM (纯C#)               ← Idle/Hover/Drag/Choosing/Played/Disabled
        │ State.OnEnter → Controller.SetXxx()
        ▼
CardView (MB, Card 根, UGUI 版)       ← 显示原语：元素引用 + 数据绑定 + 动画 + 特效
```

- `CardView` 沿用原类名与职责边界（显示原语：动画执行 + 颜色/置灰控制 + 全局操作锁），仅渲染载体从 SpriteRenderer 换成 UGUI 元素。
- `CardViewController` 沿用原职责（输入事实记录者 + FSM owner + 状态视觉调用者），适配 UGUI 坐标/排序/射线机制；v3.1 起实现 `ITargetView`（目标选择会话视图契约，§4.6）。
- `CardViewPool` **零逻辑改动**。

### 1.3 方案选型记录

| 候选 | 结论 |
|---|---|
| A. 单组件全包（一个 UGUI CardView 含输入+FSM+视觉） | 否决：职责过多，违背 MVC 拆分方向 |
| **B. 双组件拆分（CardView 视觉层 + CardViewController 控制层）** | **采用** |
| C. 三组件再拆 CardInteraction | 否决：输入仅 FSM 一个消费者，无实际收益（YAGNI） |
| 特效：纯叠加 Sprite / 纯 Shader | 否决：采用混合（Shader 做光晕描边流光，DOTween 做 transform 与参数动画） |

---

## 2. 数据层设计

### 2.1 新增枚举（`Assets/Scripts/Data/Card/`）

| 枚举 | 值 | 说明 |
|---|---|---|
| `CardType` | `Attack` / `Skill` / `Power` | 机制类型：攻击 / 技能 / 能力（GDD §4.1） |
| `CardSuit` | `Silver` / `Blue` / `Red` / `Green`，`[Flags]` | 花色（GDD §2.4.7）；银=万能（Rare 专属+子弹），一张牌可多花色 |
| `CardRarity` | `Common` / `Uncommon` / `Rare` | 稀有度（GDD §4.5）：边框 铜 / 银 / 金 |

注意：**无学派字段**——学派（Scout/Bombard/Obscure）为已移除的设计构思（GDD v2.11，§4.2），颜色倾向由花色（CardSuit）表达，不存每张卡上。

### 2.2 CostData（`[Serializable]` 纯 C#，自 CardCostSpec 更名）

代价表达式，嵌入 CardDataSo：

```
字段:
  DiscardCount (int)                 弃牌数量 → 决定宝石槽数
  RequiredSuits (List<CardSuit>)     颜色要求（如地雷=[Red]；急袭=[Red] 表示 1 红 + 1 任意）
  HpCost (int)                       可选 HP 代价，0 = 无

派生:
  AnyCount => DiscardCount - RequiredSuits.Count   无色（任意）槽数
```

- GDD 约束：宝石槽最多 3 个；HP 代价牌从 Run 奖励引入（初始牌组无），UI 槽位预留，结算层负责 HP=余烬×2 翻倍规则。
- 不含余烬预算（EmberBudget）——仅设计期度量，不入运行时数据。

### 2.3 CardDataSo 字段变更

| 操作 | 字段 | 说明 |
|---|---|---|
| 新增 | `CardType Type` | 类型徽章文字来源 |
| 新增 | `CardSuit Suits` | 自身花色（ValuePanel 宝石） |
| 新增 | `CardRarity Rarity` | 边框着色/材质参数 |
| 新增 | `CostData Cost` | 代价表达式（CostPanel 宝石） |
| 保留 | CardId / CardName / CardDescription / CardIcon / CardBack / BaseCost / TargetType / SelectionMode / TargetCount | 不变 |
| 删除 | `BaseDamage` | GDD 无攻击力概念，伤害由效果层决定 |
| 删除 | `CardCover` | 与 CardIcon 职责重叠 |

### 2.4 CardModel 扩展

- 新增属性：`Type` / `Suits` / `Rarity` / `Cost`（delegate 到 CardDataSo）。
- 新增派生 `CostGemOrder`：`List<CardSuit?>`，显示顺序 = 有色要求在前（按 RequiredSuits 顺序），其余填 `null`（任意/无色）。视觉层直接消费，不做顺序推导。

### 2.5 数据 → UI 映射

| 卡面区域 | 场景对象 | 数据来源 |
|---|---|---|
| 边框 | CardBack (Image) | `Rarity` → 材质参数/预设 Sprite |
| 卡图 | CardImageMask / CardImage | `CardIcon` sprite |
| 卡名 | CardName (TMP) | `CardName` |
| 类型徽章 | TagPanel / TagText (TMP) | `Type` → 攻击/技能/能力 |
| 代价宝石 | CostPanel / Mana_0..2 (Image) | `Cost.CostGemOrder`：槽位数=DiscardCount，颜色=要求色，无色槽=灰白宝石，多余槽 `SetActive(false)` |
| 描述 | DiscriptionPanel / DiscriptionText (TMP) | `CardDescription` |
| 花色宝石 | ValuePanel / Value_0..2 (Image) | `Suits`，最多 3 个，多余槽隐藏 |

---

## 3. CardView（UGUI 版）视觉层

重写 `Assets/Scripts/Gameplay/Card/CardView.cs`。职责与旧版一致：显示原语 + 颜色/置灰控制 + 全局操作锁（`IsOperating` 静态锁保留）。不处理输入，不读 FSM 状态。

### 3.1 元素引用（场景对象名不变）

| 字段 | 场景对象 | 类型 |
|---|---|---|
| `_frame` | CardBack | `Image` |
| `_artMask` | CardImageMask | `Mask` |
| `_artImage` | CardImage | `Image` |
| `_nameText` | CardName | `TMP_Text` |
| `_costPanel` | CostPanel | `RectTransform` |
| `_costGems` | Mana_0 / Mana_1 / Mana_2 | `List<Image>` |
| `_descText` | DiscriptionText | `TMP_Text` |
| `_tagText` | TagText | `TMP_Text` |
| `_suitGems` | Value_0 / Value_1 / Value_2 | `List<Image>` |
| `_canvasGroup` | Card（根，需添加组件） | `CanvasGroup` |

> 场景对象名一律不改（CardBack / Mana_* / Value_* / Discription* 保持原样），字段名按代码语义命名。

### 3.2 方法

```
数据绑定:
  ApplyCardData(CardDataSo data)      一次性填充：卡名/描述/类型文字、卡图 sprite、
                                      代价宝石（按 CostGemOrder 设色、隐藏多余槽）、
                                      花色宝石（按 Suits 设色、隐藏多余槽）、
                                      稀有度边框（材质参数或预设 Sprite）

动画原语:
  MoveTo(Vector2 anchoredPos, float dur, Ease)    DOTween anchoredPosition
  ScaleTo(Vector3 scale, float dur, Ease)         DOTween localScale
  RotateTo(float zAngle, float dur, Ease)         DOTween 绕 Z 轴 localRotation
  KillAll()                                       中断全部 tween + 材质参数 tween

视觉调控:
  SetGray(bool)                         CanvasGroup alpha 置灰
  SetOperating(bool)                    全局操作锁（静态 IsOperating 保留）

特效（描边三通道统一收敛到 ApplyOutline，优先级 selected > valid > playable）:
  PlayRarityGlow(bool on)               Rare 金色呼吸：DOFloat 驱动 _GlowIntensity 0↔1 循环
  SetPlayableHighlight(bool on)         可打出描边（会话外，绿，宽 10）——写 _playableOutline 标志
  SetValidOutline(bool on)              会话合法候选描边（淡蓝白，宽 10）——写 _validOutline 标志
  SetTargetSelected(bool on)            会话已选中描边（金，宽 16）——写 _selectedOutline 标志
  PlayUseAnimation(Action onComplete)   出牌动画：放大 + DOFade 淡出，回调发布 CardUseAnimationFinished
```

- 三通道颜色/宽度为序列化字段（`_playableOutlineColor` / `_validOutlineColor` / `_selectedOutlineColor` / `_selectedOutlineWidth`），默认值见代码。
- 通道互斥由会话生命周期保证：**会话期间 playable 全关**（valid/selected 接管），**会话外 valid/selected 关闭**（playable 恢复）。同一材质参数 `_OutlineWidth`/`_OutlineColor` 由 `ApplyOutline()` 唯一写入。

### 3.3 特效实现（混合方案）

**自定义 UGUI Shader**（建议命名 `UI/CardFX`，URP 17 兼容，基于 UI/Default 扩展）：

| 参数 | 用途 |
|---|---|
| `_MainTex` | 卡面纹理（UI 标准） |
| `_GlowColor` / `_GlowIntensity` | 呼吸光晕（mockup rareGlow 效果），DOTween `DOFloat` 循环驱动 |
| `_OutlineColor` / `_OutlineWidth` | 可打出高亮描边 |
| `_ScanlineColor` / `_ScanlinePos` | Rare 流光，`_ScanlinePos` 由 `_Time` 或 DOTween 驱动 |

- **材质管理**：CardView Awake 时 clone 材质实例，`OnDestroy` 释放；`ApplyCardData` 按稀有度设置参数。
- **DOTween 部分**：transform 动画、`DOFloat` 材质参数呼吸、`DOFade` 出牌消失全部走 DOTween。
- **置灰**：CanvasGroup alpha，不占 Shader 通道。
- Shader 资产与材质的创建步骤见 §8 场景布置方法（用户 Editor 操作）。

### 3.4 职责边界

- ✅ 持有元素引用、执行数据绑定、播放动画/特效、管理操作锁
- ❌ 不处理输入、不读 FSM 状态、不做游戏逻辑（与旧版一致）

---

## 4. CardViewController 交互控制层

改造 `Assets/Scripts/Gameplay/Card/CardViewController.cs`。职责不变：输入事实记录者（IPointer* 写组①标志位）+ FSM owner + 状态视觉调用者。

### 4.1 UGUI 适配对照

| 项 | 旧（SpriteRenderer） | 新（UGUI） |
|---|---|---|
| 射线载体 | `BoxCollider` | 无（`GraphicRaycaster` 走 `raycastTarget`） |
| 排序 | `SortingGroup.sortingOrder` | 卡牌根节点嵌套 Canvas（`overrideSorting`）+ `sortingOrder` 数值：基础 = 手牌索引，置顶 = 索引 + 1000（Hover/Drag/Choosing 进入时 `ElevateSorting`，Idle/Disabled 恢复时 `RestoreSorting`）。不再使用 sibling 操作（快速划过无挤占） |
| 跟手 | `Camera.ScreenToWorldPoint` | `RectTransformUtility.ScreenPointToLocalPointInRectangle`（Overlay Canvas 下直接屏幕坐标） |
| 移动/旋转 | transform position / eulerAngles | anchoredPosition / 绕 Z 轴 localRotation |
| 置灰 | `_sr.color = gray` | CanvasGroup（仅 alpha 置灰；`blocksRaycasts` **必须保持 true**——防穿透由 raycastTarget 承担，见 §4.3） |

### 4.2 状态视觉方法（语义不变）

| 方法 | 行为 |
|---|---|
| `SetIdle` | KillAll → 缩放回 1 + 移回原始 anchoredPosition + 旋转回原始角度 + 排序回基础值 |
| `SetHover` | KillAll → 放大 1.25 + 上移（UI 平面）+ 置顶 + 操作锁；根 Image 以负 `raycastPadding` 向下扩展命中区域（Awake 按卡面尺寸/上移量/放大倍数计算），使 Hover 后的命中区仍覆盖原卡面，防 Exit/Hover 振荡 |
| `ClearHover` | 释放操作锁 |
| `SetDrag` | KillAll → 放大 1.1 + 旋转归零 + 置顶 + 操作锁 |
| `ClearDrag` | KillAll + 释放操作锁 |
| `SetChoosing` | KillAll → 放大 1.25 + 置顶 + 操作锁 |
| `ClearChoosing` | 释放操作锁 |
| `SetPlayed` | KillAll → 放大 1.25 + 移到屏幕右侧四分之一处（屏宽 3/4、垂直居中 + Inspector 偏移 `_playedPositionOffset`）+ 旋转回正 + 置顶；**不持操作锁**（见 §4.3） |
| `SetDisabled` | KillAll → 同 Idle + CanvasGroup 置灰 |
| `ClearDisabled` | 取消置灰 |
| `FollowMouse` | RectTransformUtility 跟手：鼠标换算到父节点局部空间并减去锚点参考点偏移（与 CardRoot 位置/锚点解耦） |

### 4.3 防穿透机制（仅会话外生效）

`CardView.IsOperating` 静态全局锁 + `CardViewController.Update()` 中关闭非操作卡的射线载体：

```csharp
if (_interactState == InteractState.Normal && !IsPlayed)
{
    bool target = _view.IsThisOperating || !CardView.IsOperating;
    if (target != _lastRaycastTarget)
        ApplyRaycastTargets(target);
}
```

- **会话外**（Normal 且非 Played）：逻辑与旧版一致——操作一张卡时其余卡的 Image 不接收射线，防 Hover 振荡与穿透。
- **会话中 / Played 卡**：翻转**关闭**（D3 决议）——Dimmed 必须保持 raycastTarget 吞点击（点击分支被 IsDisabled 守卫吞掉）、Highlighted 必须可点选上报；翻转会在悬停他卡时误关合法目标。`SetInteractState(Dimmed/Highlighted)` 内强制 `ApplyRaycastTargets(true)` 恢复射线。
- PlayedState 因此**不持操作锁**：否则等待期间锁会让其他卡射线被误关，支付选择会话无法进行。

### 4.4 池化接口

`Initialize(model)` / `Reset()` 签名与流程不变；新增标志复位：`IsPlayable = true`（默认可打，由 HandView 逐牌重算）、`IsPlayed = false`、`_interactState = Normal`、`_sessionContext = null`、三描边通道关闭。`CardViewPool` 代码零改动，prefab 由用户在 Editor 替换为新 UGUI 版。

### 4.5 打出流程与取消（CardPlayer 回调面）

| 方法 | 行为 |
|---|---|
| `UpdateChoosing()` | Choosing 手势轮询（ChoosingState.OnUpdate 直调，唯一调用方）：右键任意位置 → `CancelChoosing()`；左键 + `!IsPointerOver`（点在卡上由 OnPointerClick 再点取消）+ 鼠标在 PlayZoneMask 内 → `Play()` |
| `Play()` | `IsPlayed = true` → FSM 进入 PlayedState（Choosing 轮询判定合法区域 / Drag 松手合法区域两路径调用） |
| `CancelChoosing()` | `IsSelected = false` → Choosing 回 Idle（UpdateChoosing 右键轮询 / 再点卡调用） |
| `NotifyCancelled()` | **CardPlayer 会话取消时调用**：`IsPlayed = false`（Played → Idle）+ `IsSelected = false`（防 IsPlayable 恢复后 Hover→Choosing 重入） |
| `NotifyPlayRequested()` | `CardPlayer.Instance?.OnPlayRequested(CardId)`（PlayedState.OnEnter 直调；CardPlayer 为 SceneSingleton，静态访问，无引用注入） |
| `PlayUseAnimation()` | 打出成功动画（CardPlayer 成功路径调用，完成后由 CardPlayer 回收） |

### 4.6 会话视图契约（ITargetView + Playable 轴）

`CardViewController` 实现 `ITargetView`（规格见 target-system-architecture.md §3.3/§5.2）：

| 方法 | 行为 |
|---|---|
| `SetInteractState(InteractState)` | 交互态分发（唯一调用方 HandView）：**Dimmed** → 强制恢复射线 + `EnterDisabled()`（→ FSM DisabledState，灰化吞点击）+ 清选中视觉；**Highlighted** → 强制恢复射线 + `ExitDisabled()` + Valid 描边；**Normal** → `ExitDisabled()` + `ClearSessionSelection()` + 清 valid/selected 描边。**IsPlayed 卡直接 return**（发起卡豁免兜底，§5.6） |
| `SetTargetingContext(context)` | 存上下文引用；**null = 退出会话** → 清选中视觉 |
| `EnterDisabled()/ExitDisabled()` | `IsDisabled=true` 的唯一写入入口（Dimmed 经此进入 DisabledState，不直接写标志位）；EnterDisabled 对 IsPlayed 卡豁免 |
| `ClearSessionSelection()` | `IsSelected = false`——会话结束清理，防 IsSelected 残留导致 Hover→Choosing 重入 |
| `SetPlayable(bool)` | Playable 轴（唯一调用方 HandView，target doc §3.6）：写 IsPlayable + `SetPlayableHighlight`（会话外绿色描边）；会话期间 HandView 统一关闭；回合门控在 `HandView.RefreshPlayable` 内叠加（非玩家回合一律 false，仅可 Hover） |

**写入者约定**：`IsDisabled` 只经 `EnterDisabled/ExitDisabled` 写；`IsPlayed` 只经 `Play/NotifyCancelled` 写；`IsPlayable` 只经 `SetPlayable` 写；`IsSelected` 只经点击事件与 `ClearSessionSelection/NotifyCancelled` 写——外部系统不直接赋值标志位。

### 4.7 输入分支

- **隔断守卫**：`OnPointerClick` / `OnBeginDrag` 入口 `if (IsDisabled || IsPlayed) return;`——Dimmed 吞点击、Played 冻结。`OnPointerEnter/Exit` 不设防（IsPointerOver 保持新鲜，取消/Dimmed 退出后 Hover 无缝恢复）。
- **会话中**（`_interactState != Normal`，即 Highlighted）：左键 = 选中切换（翻转 IsSelected + `SetTargetSelected(IsSelected)` + `EventBus<TargetCardClickedEvent>.Publish`，合法性由视图交互态保证）；右键不处理（会话取消走 TargetSelector 右键轮询）。
- **会话外**：不可打（`!IsPlayable`）→ 左键忽略；可打 → 左键翻转 IsSelected（→ Choosing；再点取消）。右键统一不处理——取消由 UpdateChoosing（Choosing）/ TargetSelector（会话）轮询承担（任意位置，与射线无关）。
- **拖拽**：`OnBeginDrag` 仅 Normal + IsPlayable 时写 IsDragging；`OnEndDrag` 置 IsDragging=false 后，Normal + IsPlayable 且 `PlayZoneMask.ContainsScreenPoint(eventData.position)` → `Play()`，否则归位。

---

## 5. CardViewFSM 与 States

v3.1 起 6 个状态：Idle / Hover / Drag / Choosing / **Played** / Disabled。手势统一：**点击任意可打卡 → Choosing，拖拽任意可打卡 → Drag**——`SelectionMode` 不再门控 FSM，Targeted/非 Targeted 的分流完全交给打出后的 CardPlayer（按会话类型处理）。

| 过渡 | 谓词 |
|---|---|
| Idle → Hover | `IsPointerOver && !IsDragging && !IsDisabled && !IsPlayed` |
| Hover → Choosing | `IsSelected && IsPlayable && !IsDisabled` |
| Hover → Drag | `IsDragging && IsPlayable && !IsDisabled` |
| Hover → Idle | `!IsPointerOver && !IsDragging && (!IsSelected \|\| !IsPlayable)`（会话中 IsPlayable=false，选中卡不被锁死在 Hover） |
| Drag → Played | `IsPlayed` |
| Drag → Idle | `!IsDragging && !IsPlayed`（松手在合法区域外） |
| Choosing → Played | `IsPlayed` |
| Choosing → Idle | `!IsSelected && !IsPlayed`（UpdateChoosing 右键轮询 / 再点取消） |
| Played → Idle | `!IsPlayed`（CardPlayer.NotifyCancelled） |
| Any → Disabled | `IsDisabled`（Dimmed 会话暗化） |
| Disabled → Idle | `!IsDisabled` |

- **谓词互斥约定**：`BaseStateMachine` 的 Transitions 为 `HashSet`（无序）——同源多过渡**不能依赖注册顺序**，谓词必须互斥（Drag/Choosing 的 →Played 与 →Idle 均含互补项 `IsPlayed`）。
- 旧 `Hover→Drag` 的 `(IsSelected && SelectionMode != Targeted)` 点击进 Drag 分支**已移除**（点击进入 Drag 后无拖拽事件会卡死跟手）。

**PlayedState**：打出后等待态，仅从 Choosing/Drag 进入。OnEnter → `SetPlayed()`（放大 1.25 + 移到屏幕右侧四分之一处 + 旋转回正 + 置顶，不持操作锁）+ `NotifyPlayRequested()`；取消回 Idle（`!IsPlayed`），成功由 CardViewPool 回收。

**ChoosingState**：OnEnter → `SetChoosing()`；OnExit → `ClearChoosing()`；OnUpdate → `Owner.UpdateChoosing()`（提交/取消轮询，§4.5）。不再直调 TargetSelector.ShowArrow/HideArrow（箭头已移除）。

---

## 6. 合法区域 PlayZoneMask

`Assets/Scripts/Gameplay/Card/Runtime/PlayZoneMask.cs`——打出合法区域判定组件（与战场无关，纯屏幕区域）。**纯几何查询**：无射线、无事件、无开关，`raycastTarget` 恒为 false（Awake 一次性置关）。

| 项 | 规格 |
|---|---|
| 结构 | 场景 GameObject 挂 `Image`（透明色）+ `PlayZoneMask` 组件；RectTransform 锚定**顶部对齐、覆盖上方 75%**（底部 25% 留白 = 手牌区，锚点由用户 Editor 调整） |
| 层级 | 战场视图之上、手牌卡之下（排序与射线无关，仅视觉层级） |
| Choosing 提交 | `ChoosingState.OnUpdate` → `UpdateChoosing()` 轮询：左键 + `!IsPointerOver` + `ContainsScreenPoint(鼠标位置)` → `Play()` |
| Drag 判定 | 卡自身 `OnEndDrag` → `ContainsScreenPoint(eventData.position)`（`RectTransformUtility.RectangleContainsScreenPoint`）→ 在内 `Play()`，在外归位（松手回手牌区 = 取消） |
| 访问形态 | 场景级单体 + 静态访问器 `Instance`（与 TargetSelector 同模式）：ChoosingState 为纯 C# 状态类不持场景引用；每卡 OnEndDrag 均需判定，序列化绑定每卡 prefab 成本高 |

---

## 7. HandView 最小适配与测试器

### 7.1 HandView

保留 Spline 布局结构，`AddCard` / `RemoveCard` 接口不变：

- `SetOrderInLayer(i)` 调用点不变（CardViewController 保留该方法签名，内部改为 `SetSiblingIndex`）。
- `MoveToHandPosition` 语义改为 **anchoredPosition + 绕 Z 轴旋转**；HandView 新增 `[SerializeField] Canvas _canvas`，坐标变换（设计空间 → Canvas 空间）：`spline.EvaluatePosition` → **设计原点映射到画布中心 + handAnchor，设计单位 × (画布高 / designUnitsPerScreenHeight) → Canvas 单位** → 传给卡牌。样条容器在场景中的位置不参与映射；变换与分辨率解耦（CanvasScaler 下参考单位不变）。
- **已解决**：世界空间 Spline 与 UI 坐标矛盾（Overlay 下世界坐标≈屏幕像素，样条设计单位直接透传导致卡牌落点错位）；现由上述显式坐标变换处理，剩余手牌排布细节（间距、弧高等）由序列化字段 `designUnitsPerScreenHeight` / `handAnchor` 调优。
- **Playable/InteractState 接线（已落地）**：`RefreshPlayable` 逐牌 `CostSystem.CanPlay → SetPlayable`，并叠加回合门控（订阅 `PlayerTurnStarted/EndedEvent`，非玩家回合一律 false）；EnterTargetMode 全部 `SetPlayable(false)`、ExitTargetMode 经 `RefreshPlayable` 恢复；会话上下文分发（手牌卡唯一写入者，发起卡豁免）——见 target-system-architecture.md §5.6。

### 7.2 CardViewTester

- 新增可选 `[SerializeField] CardDataSo _defaultCardData`，DrawCard 时若配置则对抽出的卡调 `ApplyCardData`，便于调试不同卡面。

---

## 8. 数据流

```
1. 抽牌: CardViewTester.DrawCard → Instantiate(prefab) → CardViewPool/HandView.AddCard
2. 绑定: Initialize(model) → CardView.ApplyCardData(model.Data)
3. 交互: IPointer* 事件 → 组①标志位 → CardViewFSM 谓词 → State.OnEnter → Controller.SetXxx()
        → CardView 动画原语 / 特效 / 操作锁
4. 出牌（手势统一）:
   点击可打卡 → Choosing → ChoosingState.OnUpdate 轮询（左键 + 鼠标在 PlayZoneMask 内）→ Play()
   拖拽可打卡 → Drag → 松手合法区域（ContainsScreenPoint）→ Play()
   → PlayedState.OnEnter → SetPlayed（移到屏幕右侧四分之一处 + 旋转回正）+ NotifyPlayRequested
   → CardPlayer.OnPlayRequested(cardId)（骨架：代价支付会话 → 效果目标会话）
5. 取消: 右键任意位置（ChoosingState.OnUpdate 轮询）/再点卡 → IsSelected=false → Idle
        会话取消 → CardPlayer 调 NotifyCancelled() → IsPlayed=false → Played → Idle
6. 成功: CardPlayer 结算 → PlayUseAnimation → CardUseAnimationFinished → CardViewPool.Release
```

**错误处理**：CardView Awake 时校验关键引用（`_frame` / `_artImage` / `_nameText` / `_canvasGroup`），缺失则 `Debug.LogError` 明确指出缺失字段名；`ApplyCardData(null)` 直接跳过。

---

## 9. 场景布置方法（Editor 操作清单）

由用户在 Unity Editor 手动完成（不改 .unity / .prefab 文件）：

1. **挂组件**：CardUIScene 中 Card 根 GameObject 添加 `CardView`（新 UGUI 版）与 `CardViewController` 两个组件；Card 根添加 `CanvasGroup` 组件（**Blocks Raycasts 必须勾选**，否则整棵卡牌子树不参与射线，指针事件不触发）；Card 根添加 **Canvas** 组件（渲染排序载体，配置：**Override Sorting 勾选**、Sorting Order 任意——运行时由代码按手牌索引管理）；Card 根**必须同时添加 GraphicRaycaster**（默认配置即可）。原因：UGUI 的 Graphic 注册到最近的 active Canvas（`Graphic.CacheCanvas` 用 `GetComponentsInParent<Canvas>` 选第一个），而 `GraphicRaycaster.Raycast` 只查询自己 Canvas 的注册表（`GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas)`）——嵌套 Canvas 没有自己的 GraphicRaycaster 时，整棵卡牌子树收不到任何指针事件。**不要**添加 CanvasScaler（对非根 Canvas 无效，源码对 `!isRootCanvas` 直接 return）。
2. **绑定 CardView 字段**：按 §3.1 引用表绑定（CardBack、CardImageMask、CardImage、CardName、CostPanel、Mana_0/1/2、DiscriptionText、TagText、Value_0/1/2、CanvasGroup）。
3. **绑定 CardViewController 字段**：`_view` → 同物体上的 CardView（若代码自动 GetComponent 则无需绑定）。
4. **创建 Shader**：`Assets/` 下新建 Shader 文件 `UI-CardFX.shader`（代码提供），创建材质 `CardFX_Rare.mat`（金色呼吸参数）；旧资产 `CardView.prefab` 的处置由用户决定（不在本次代码改动范围）。
5. **创建 CardDataSo 资产**：`Assets/Data/Card/`（建议路径）下为初始牌组 8 种卡各建一个资产（Create Asset Menu 由代码提供），填 §2.5 映射所需字段。
6. **HandView**：绑定新增 `_canvas` 字段 → Canvas 对象。
7. **DrawButton**：onClick 绑定 `CardViewTester.DrawCard`（如未绑定）。
8. **创建 PlayZoneMask**（§6）：根 Canvas 下新建 GameObject「PlayZoneMask」→ 挂 `Image`（Color 任意，建议透明或极低 alpha）+ `PlayZoneMask` 组件；RectTransform 锚定顶部对齐、覆盖上方 75%（Anchor: Min(0, 0.25) Max(1, 1) 即 bottom 留 25% = 手牌区）；**层级顺序**：战场视图之上、手牌卡之下（根 Canvas 子物体列表中位于手牌卡之前/上）。Image 的 raycastTarget 初始勾选状态任意（Awake 自动置 false）。
9. **可选**：将 Card 导出为 prefab 供 CardViewPool 使用。

---

## 10. 验收标准

- [ ] CardUIScene 运行：点击 DrawButton 抽卡，卡牌以 UGUI 渲染出现在手牌
- [ ] 卡面元素齐全：卡名 / 描述 / 类型文字 / 代价宝石（数量+颜色）/ 花色宝石 / 卡图
- [ ] Hover 放大上移、拖拽跟手、Disabled 置灰与旧版一致
- [ ] 防穿透机制会话外生效（操作一张卡时其他卡不可交互）
- [ ] Rare 卡显示金色呼吸边框特效
- [ ] `CardViewPool` 文件零改动；无新增编译错误
- [ ] 手牌经 HandView 最小适配后排列正常（坐标转换正确）
- [ ] **出牌手势（v3.1）**：点击可打卡 → Choosing 抬起（1.25x）；点击合法区域 → PlayedState（主体保持 Hover 视觉）；拖拽 → Drag → 松手合法区域 → Played；松手回手牌区 → 归位
- [ ] **取消路径**：Choosing 右键任意位置（ChoosingState.OnUpdate 轮询）/ 再点卡 → 回 Idle；会话取消 → Played → Idle
- [ ] **Mask 纯几何**：无射线拦截（点击战场正常穿透）；左键提交经 UpdateChoosing 轮询判定（含 `!IsPointerOver` 守卫：点卡探入 Mask 边界部分 → 取消而非提交）
- [ ] **Playable/InteractState 轴**（HandView 接线后验收）：会话外 playable 绿描边；会话中 Dimmed 灰化吞点击、Highlighted 可点选且点击变色上报 `TargetCardClickedEvent`

---

## 11. 变更日志

| 日期 | 变更 |
|------|------|
| 2026-08-18 | 初稿：UGUI 重构设计规格（数据层对齐 GDD、CardView 视觉层、CardViewController 适配、HandView 最小适配） |
| 2026-08-18 | 修正 §8：嵌套 Canvas 必须挂 GraphicRaycaster（Graphic 注册到最近 Canvas，根 raycaster 不穿透，无 raycaster 则整棵子树收不到指针事件） |
| 2026-08-19 | §4.2 FollowMouse：改为父节点空间换算（画布空间坐标直接赋 anchoredPosition 在 CardRoot 移动/改锚点后产生恒定跟手偏移） |
| 2026-08-27 | v3.1 出牌手势统一 + 会话视图契约：新增 PlayedState（打出后等待态，仅 Choosing/Drag 进入，OnEnter 直调 CardPlayer.OnPlayRequested）；点击任意可打卡 → Choosing（SelectionMode 门移除，分流交给 CardPlayer）；Drag/Choosing 提交打出；Choosing 缩放降为 1.25；无箭头（移除 ShowArrow 直调）；新增 PlayZoneMask（上 3/4 屏幕合法区域，Choosing 点击提交 / Drag 松手判定）；CardViewController 实现 ITargetView（SetInteractState/SetTargetingContext/EnterDisabled/ExitDisabled/ClearSessionSelection）+ Playable 轴（SetPlayable）+ 输入隔断守卫（IsDisabled/IsPlayed）+ 会话内外点击分支；CardView 描边三通道（playable 绿/valid 淡蓝白/selected 金，ApplyOutline 统一收敛）；防穿透翻转仅会话外生效（D3）；删除 TargetSelector 事件订阅与 IsPointerInPlayZone |
