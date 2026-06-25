# Card Play & Targeting — 推荐实现顺序

基于依赖关系从底向上排列。每个 TODO 标注了：文件、方法、依赖的前置 TODO。

## 第 1 层：注册表（无依赖）

| 顺序 | 文件 | 方法 | 说明 |
|------|------|------|------|
| 1.1 | `TargetSelector.cs` | `RegisterView / UnregisterView` | 已实现，直接可用 |
| 1.2 | `TargetSelector.cs` | `RegisterTarget / UnregisterTarget` | 参照 RegisterView 的写法 |

## 第 2 层：过滤（依赖第 1 层）

| 顺序 | 文件 | 方法 | 说明 |
|------|------|------|------|
| 2.1 | `TargetingFilter.cs` | `GetValidTargets` | 从 `_allTargets` 中按 TargetType 过滤。MVP 只需 EnemyNode / SelfCore |

## 第 3 层：选目标会话（依赖第 1、2 层）

| 顺序 | 文件 | 方法 | 说明 |
|------|------|------|------|
| 3.1 | `TargetSelector.cs` | `BeginTargeting` | 调 GetValidTargets → 高亮合法目标 → 显示箭头 |
| 3.2 | `TargetSelector.cs` | `Finish` | 清理高亮 + 箭头 + 内部状态 |
| 3.3 | `TargetSelector.cs` | `Cancel` | 调 Finish + 发布 OnCancelled |
| 3.4 | `TargetSelector.cs` | `OnTargetHovered` | 验证 entityId → 还原旧 hover → 设新 hover |
| 3.5 | `TargetSelector.cs` | `OnTargetExited` | 验证 → 恢复 Valid |
| 3.6 | `TargetSelector.cs` | `OnTargetClicked` | 验证合法 → 构造 TargetResult → Finish + OnConfirmed |

## 第 4 层：场景组件（依赖第 3 层）

| 顺序  | 文件                          | 方法                     | 说明                                    |
| --- | --------------------------- | ---------------------- | ------------------------------------- |
| 4.1 | `NodeTargetView.cs`         | `SetHighlight`         | 根据 HighlightState 改 SpriteRenderer 颜色 |
| 4.2 | `NodeTargetView.cs`         | `OnEnable / OnDisable` | 注册/注销到 TargetSelector                 |
| 4.3 | `NodeTargetView.cs`         | `OnPointerXxx`         | 转发 Pointer 事件到 TargetSelector         |
| 4.4 | `BackgroundClickHandler.cs` | `OnPointerClick`       | 调 TargetSelector.Cancel               |

## 第 5 层：流程协调（依赖以上所有）

| 顺序 | 文件 | 方法 | 说明 |
|------|------|------|------|
| 5.1 | `CardViewPool.cs` | `CreateNew / 构造函数` | Instantiate + 初始入池 |
| 5.2 | `CardViewPool.cs` | `Get` | 出池 + Initialize |
| 5.3 | `CardViewPool.cs` | `Release` | Reset + 入池 |
| 5.4 | `CardPlayer.cs` | `Awake` | 收集 ITarget + 注册 + 订阅事件 |
| 5.5 | `CardPlayer.cs` | `OnEnterTargetMode` | BeginTargeting |
| 5.6 | `CardPlayer.cs` | `ExecuteCard` | 执行效果 → 等动画 |
| 5.7 | `CardPlayer.cs` | `OnCardUseAnimationFinished` | 回收卡牌 |

---

## 每层完成后的验证点

| 层 | 可验证的行为 |
|----|------------|
| 1-2 | 代码编译通过，`GetValidTargets` 返回正确结果（Debug.Log 验证） |
| 3 | 手动调 `BeginTargeting` → 场景中的 Node 变绿色 |
| 4 | 鼠标滑过节点 → 节点变黄；点击背景 → Cancel |
| 5 | 完整流程：点牌 → 选目标 → 打出 → 回收 |
