---
title: 战场粉笔显示的手动 Editor 设置
status: draft
last_updated: 2026-10-27
last_published: null
related:
  - Docs/plan/2026-10-27-battlefield-display-code-implementation.md
  - Docs/architecture/battlefield/battlefield-display-design.md
---

# 战场粉笔显示：手动设置与接线

> **本轮实现已按用户要求撤回。** 以下仅保留历史接线方案，当前脚本已恢复改造前版本，请勿据此继续配置新字段；待方案确定后再实施。

本轮代码不包含情报面板，也不创建、查找或实例化它。一个共享 BattleFieldModel 和原有目标选择链路继续工作；没有情报列表也能扫描、选目标、显示意图和摧毁节点。

本清单是待你执行的 Editor 操作，代码没有替你修改任何场景、Prefab 或配置资源。建议先在 `Assets/Scenes/BattleFieldScene.unity` 配置，验证后将同一套组件应用到实际游戏场景。

## 1. 更新 Node.prefab

编辑 `Assets/Prefabs/BattleField/Node.prefab`，保留根对象和 NodeView 组件，保留原有 GUID。建议整理为：

```text
Node                         RectTransform + NodeView + Image(HitArea)
├── Border                   Image：透明中间的粉笔空心框
└── Content                  CanvasGroup：只放节点内容
    ├── Core                 Image：中央己方核心
    ├── ScanEphemeral        Image：左上短划
    ├── ScanPersistent       Image：左上菱形，放在短划旁边
    ├── ScanOverlap          Image：两个小点，表示多组覆盖
    ├── Destroy              Image：中央叉号 / 空圈
    ├── IntentScan           Image：右上类型图标
    ├── IntentDamage         Image：右上准星
    ├── IntentMove           Image：右上移动图标
    ├── IntentSpecial        Image：右上特殊图标
    └── RevealFlash          Image：短暂白色闪光，可选
```

| NodeView Inspector 字段 | 拖入对象 / 配置 |
| --- | --- |
| Base Image | Border 的 Image；**不要**用不透明实心方块 Sprite |
| Chalk Color | 例如 `#e5e5e5` |
| Destroyed Border Color | 例如 `#595959` |
| Content Group | Content 的 CanvasGroup；不要包含 Border / HitArea |
| Core Icon Image | Core 的 Image |
| Ephemeral Scan Image | ScanEphemeral 的 Image |
| Persistent Scan Image | ScanPersistent 的 Image |
| Scan Overlap Image | ScanOverlap 的 Image |
| Destroy Icon Image | Destroy 的 Image，**与 Core 分开** |
| Scan / Damage / Move / Special Intent Image | 对应四个独立 Image，不要四个字段都指向同一个对象 |
| Reveal Flash Image | RevealFlash，可留空 |
| Core Sprite | 己方核心 Sprite |
| Destroyed Sprite | 命中叉号 Sprite |
| Miss Sprite | 未命中空圈 Sprite |

建议以当前 `CellSize=120` 为基准：扫描符号 10–14 px，左上内缩 12–16 px；中央核心 / 叉圈 30–40 px；右上意图图标 16–20 px，多类型图标分开放置，避免互相重叠。不要恢复上一轮的左上多晶体或击落总数。

每种扫描与意图 Image 自己指定对应 Sprite，颜色由代码统一为粉笔灰白。Core / Destroy 使用表中 Sprite。RevealFlash 用白色填充 Sprite、Stretch 填满节点，代码仅在揭示时短暂显示约 0.35 秒。

HitArea 的 Image 色彩 Alpha 可为 0，Raycast Target 必须开启。Border 和其余所有装饰 Image 的 Raycast Target 关闭。NodeView 会自动关闭内容 Image 的 Raycast，但 Border / HitArea 的职责由你明确配置。Content 的 CanvasGroup 保持 Blocks Raycasts=true，不要用它阻止点击；非法目标仍交给 TargetSelector 判定。

旧 OverlayImage 可以关闭或移除：代码不再使用整格扫描叠色。NodeView 中保留的隐藏旧字段只用于禁用它。旧 Base Colors / Highlight Colors 已移除，不需再配置。

## 2. 战场根对象

保留现有 BattleFieldController、BattleFieldView、BattleFieldTargetingAdapter。建议添加两个覆盖层：

```text
BattleField
├── GridContainer            原有节点容器
├── RegionLayer              RectTransform + BattleFieldRegionGraphic + CanvasRenderer
└── DustLayer                RectTransform + BattleFieldScanEffects + CanvasRenderer（可选）
```

RegionLayer 与 DustLayer 放在 GridContainer 上方的同一 Canvas，RectTransform 覆盖棋盘区域即可。两者不要添加 Button，不要接收 Raycast。代码会将 Graphic.raycastTarget=false。

| BattleFieldView 字段 | 连线 |
| --- | --- |
| Config | 现有 BattleFieldConfig |
| Node Prefab | 已更新的 Node.prefab |
| Grid Container | 原有 GridContainer |
| Region Graphic | RegionLayer 的 BattleFieldRegionGraphic |
| Scan Effects | DustLayer 的 BattleFieldScanEffects；不做吹散可以留空 |

**必要引用只有 Config、Node Prefab 和 Grid Container。** Region Graphic 不接时玩法仍工作，但不会显示区域断框；建议接上才能获得完整选区反馈。Scan Effects 不接仅省略粉尘，不影响清理和回合推进。

BattleFieldController 的 Config、View、Local Player Id 保持原连线；Local Player Id 必须与己方 CoreInfo.OwnerPlayerId 一致。TargetingAdapter 继续引用同一个 BattleFieldView，不创建第二个可操作战场。

旧 BattleFieldView 的 Badge Prefab、Scan Overlay Prefab、Frame Glow Image 字段已移除，**不必再连线**。旧 Badge.prefab / OverlayMask.prefab 可以保留在资源目录；没有运行时创建链路，不会影响本次显示。

## 3. 粉笔纹理与布局

- Border 使用中间完全透明的手绘线框 Sprite，可设置 Sliced 保持边缘粗细；不要给状态配置不同的整格填充色。
- RegionLayer 的 Chalk Texture 是可选 Texture。留空先显示清晰实线/虚线；有粉笔颗粒纹理时再拖入。Line Width 建议 2，Corner Padding 建议 4。
- DustLayer 的 Chalk Texture 也可留空。Duration 默认约 0.6 秒，每节点 4 点，全场上限 60，使用 uGUI 网格绘制，Screen Space Overlay Canvas 同样可显示，不需要 ParticleSystem 或新插件。
- 不要在 GridContainer 上添加自动改变节点位置的 LayoutGroup：位置由 Config.GridOrigin / CellSize / CellSpacing 控制。
- 如果相邻节点边线重叠偏粗，可设置少量 CellSpacing 或调整 Border Sprite 边缘；代码不会改变你的 CellSize / GridOrigin。
- 保留当前 CanvasScaler 设置；确认 RegionLayer 和 GridContainer 属于同一 Canvas，代码会转换两者坐标，支持缩放与位移。

## 4. 敌方意图：不依赖文字组件

BattleFieldController 直接订阅 EnemyIntentShowEvent，显示最新完整意图快照。即使没有 EnemyIntentDisplay，棋盘标记仍然更新。

如果保留现有 EnemyIntentDisplay，仅连 Intent Text 与 Battle Field View；它负责文字和悬停增强。旧类型颜色和 1.5 秒隐藏延时字段已移除。节点意图不会再通过改底色、过时延迟任务消失。若要删除意图文字组件，可以直接移除，战场核心显示不依赖它。

## 5. 接线后的验收顺序

1. 等待 Unity 编译完成，检查 Console 没有新增错误；本次未添加 asmdef 或安装包。
2. 点击 Tools → Cognitive Shot → Run Battlefield Display Regression Tests。通过时 Console 显示 `PASS: 14 battlefield display regression tests`。这是纯数据/几何检查，不能代替场景验收。
3. Play：放置己方真实核心应显示中央图标；敌方真实核心、己方假核心不应被当作己方真实核心显示。
4. 临时/永久扫描同一节点，两种左上符号同时存在；多组不让节点颜色变深。此阶段**没有扫描计数面板**，数量仍保留在 Model。
5. 结束回合：临时符号清除，永久符号保留；配置 DustLayer 时可见粉尘，不阻塞回合；没配 DustLayer 也正常推进。
6. 目标选择：矩形、十字、离散区域的实际边界正确，十字空角不被当作覆盖。扫描记录不改变目标合法集，格间隙不会当作节点悬停。
7. 揭示敌方意图：图标在右上、己方核心仍在中央。连续两次揭示后不会被旧的 1.5 秒任务清掉。可以临时禁用 EnemyIntentDisplay，确认节点仍更新。
8. 分别击中有核 / 无核节点：显示叉号 / 空圈，扫描和意图图标不残留。这里只保留命中布尔事实，不显示上一轮的总数。
9. 在动画未结束时 ResetAll、重新放核和扫描：无旧节点数据、闪光或粉尘残留。禁用再启用 BattleFieldView，显示按最新 Model 重建；整个战场禁用期间若目标会话结束/替换、意图变化或清空，重新启用后不得恢复旧会话或旧意图。
10. 检查目标点击仍沿 NodeClickedEvent → BattleFieldTargetingAdapter → TargetSelector；不要在新增 Graphic 上配置另一套点击回调。

## 6. 后续情报面板的边界（本轮不实现）

未来面板可以自行订阅 Model.ScanAreaAdded / ScanAreaCountsChanged / ScanAreasCleared / ResetCompleted，并通过 GetScanAreas() 初始化快照；计数使用 Model.CoreCount，不自行重新推理。View 不持有面板、Presenter 或它的生命周期。

若需要悬停联动，可由外部组件调用 `BattleFieldView.SetInspectedRegion(nodeIds)`，退出 / 禁用 / 删除组件时调用 `SetInspectedRegion(null)`；目标选择期间战场优先显示目标区域，会话结束再恢复查看范围。未使用该入口时不影响任何战场操作。

**不包含：** 面板类、面板 Prefab、面板桥接脚本、引线、计数列表、折叠记录。这些留待下一轮实现。

## 7. 可选的命令行复查

已经在本机运行通过：`python3 Tests/BattleFieldDisplay/run-managed-tests.py`。它只使用当前 Unity 工程生成的编译引用，在临时目录编译并执行 14 项数据/几何检查、3 项模拟生命周期检查，同时检查 Editor 测试菜单能编译。它不打开 Unity、不设置对象、不保存场景、不覆盖 Library 中的 DLL。

生命周期检查替换了 MonoBehaviour/Selector 的宿主，只证明会话同步与事实订阅的代码路径，不能代替上面的 Play 场景验收。如果新机器还没有 Library/Bee response file，先让 Unity 正常编译一次再使用。
