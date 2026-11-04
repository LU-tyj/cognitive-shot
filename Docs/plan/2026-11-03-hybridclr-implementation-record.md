---
title: HybridCLR 正式接入实现与验收记录
status: draft
last_updated: 2026-11-03
last_published: null
related:
  - 2026-11-03-hybridclr-implementation-prompt.md
  - ../architecture/hybridclr/hybridclr-integration-design.md
---

# 实现范围与状态

直接修改 Cards 原项目；保留实施前所有未提交内容。迁移前差异与脚本 GUID 清单保存在忽略目录 `LocalHotUpdate/verification/`。本文随实施更新，未完成的实机项不得视为通过。

## 实施清单

- [x] 读取正式接入方案、执行提示、Docs 命名规范；检查本地 HybridCLR 9.0.3 源码、Unity 6000.3.27f2 与 Xcode。
- [x] Gameplay / Data / Managers / UI / Prototype / 原有 Test 工具迁入 HotUpdate，保留脚本 .meta。
- [x] Foundation 独立 AOT（状态机、对象池、事件基础）；IEvent 与业务事件分离。
- [x] 独立输入、DOTween Modules、DottedArrow 与示例程序集；Editor 工具隔离。
- [x] 显式 GameEntry / CardDataBase 生命周期、Editor 无 Domain Reload 清理、Addressables 场景重载。
- [x] Bootstrap 更新协议、完整文件校验、候选/确认/失败恢复、异步入口等待。
- [x] 基础包/补丁/不可变本地发布工具实现。
- [x] Unity 导入与完整编译通过；真实资产迁移验证。
- [x] Unity Test Runner；Editor 真实战斗开局、支付/出牌、伤害/Buff、意图/回合、ESC/重开。
- [x] 本地 Installer、V1 IL2CPP 包、V2 补丁构建发布；原包完整文件树不变。
- [x] V2 原包重启启用、缓存离线启动及真实战斗回归验收（用户执行，见「实机验收记录」）。
- [ ] 实际 Player 候选失败恢复验收（独立测试缓存，尚未执行）。

## 决策与边界

- 业务入口 `HotUpdate.GameEntry.StartAsync(string catalogPath)` 返回 Task。配置、场景与 CardManager 实际就绪后才允许确认版本。
- 普通包内场景为 Bootstrap；真实 BattleScene 地址为 `Scenes/Battle`，采用 Additive 加载/卸载保留启动宿主。
- 首包和补丁资源均是独立完整版本目录。Catalog 的 `{CognitiveShotContentRoot}` 在初始化前设置为所选版本的 content 目录；不依赖服务器持续在线。
- 事件总线在泛型第一次使用时登记清理委托，避免 AOT 启动时扫描未加载的热更新类型，也避免依赖默认程序集名。
- `MovedFrom` 为旧 Assembly-CSharp 业务数据类提供映射；Buff 事件字符串仅通过 SerializedObject 对实际字段迁移。
- 构建工具使用 9.0.3 实际 SettingsUtil 路径（当前为 Library/HybridCLR），不假定旧 HybridCLRData 路径。
- 补丁不运行 GenerateAll、不构建 Player、不修改冻结 AOT；首包构建多轮核对最终剥离元数据后才冻结。

## 验证记录

进行中。运行时协议测试已由独立 .NET 测试运行器链接生产源文件执行，12 个用例通过；此结果不替代 Unity Test Runner、Addressables 或 IL2CPP Player 验证。

### Editor 已验证（首轮）

- Unity 6000.3.27f2 编译无错误；Validate Setup 通过（macOS IL2CPP、本地 Installer、程序集边界、场景入口）。
- Unity Test Runner：首轮 12/12 更新协议用例通过，后续扩充到 15 个需重跑。
- 从 Bootstrap Play 进入真实 BattleScene，数据库 9 项（8 张正式卡 + Bullet），15 张初始牌库；帧计数持续推进。
- 实际部署 3 核进入玩家回合；现有 CoreBuffCardValidation 共 10 项全部 PASS（含真实 DrawCardPayload、c4 先扫描再二次选点攻击、Buff 生命周期与反应队列）。
- 实际 CardPlayer 打出 Glance：先选择 Flare 支付、再选择节点 12，手牌 10→8，CardPlayer 结束 busy，扫描叠层存在。
- 注入实际 Escape 按键：SetupPending=true、旧战斗卸载、场景配置就绪；再次开局能够重新进入核心部署。
- 当前战斗运行时错误数 0。既有测试 Fixture 会输出缺省 Buff 配对表警告；RandomManager 挂在子节点时有既有 DontDestroyOnLoad 警告，未在本轮改动随机行为。
- 卡面美术通过 AssetDatabase.MoveAsset 从 Resources/Art 移至 Assets/Art/CardArt，保留全部 .meta；DOTween 设置保留在 Resources。

### 补充验证

- 全项目 EditMode：16/16 PASS，结果保存 `LocalHotUpdate/verification/unity-protocol-tests-final.json`（其中协议测试 15 个，另有项目发现用例）。
- 无 Domain Reload 连续两次 Play：第二次 4,873 帧时配置 9 项、BattleScene active、CardManager ready，活动 EventSystem=1。已恢复实施前 Play 设置。
- 真实敌方回合日志包含 DamageNodeAction 成功、命中核心、EnemyIntentPhase 重揭示及再次进入 PlayerTurn。
- 脚本 GUID 审计：原 Scripts 下 172 个 C# 脚本 GUID 全部仍存在；Assets 全部 .meta 无重复 GUID。审计记录见本地 verification/guid-audit.json。
- 首包构建进行中：GenerateAll 使用项目本地 Library/HybridCLR/LocalIl2CppData-OSXEditor 工具链，未修改 Editor 安装目录。

## 本机构建与发布操作

在 Unity 的 `Tools/Cognitive Shot/Hot Update/` 使用：

1. `Prepare Project`：建立场景入口与资源登记、迁移序列化类型，等待编译结束。
2. `Install Local HybridCLR`：仅在本地 Installer 缺失/版本不匹配时使用；冻结基线后禁止覆盖安装。
3. `Validate Setup`：核对 macOS、IL2CPP、.NET Framework、唯一热更新 DLL 与引用方向。
4. `Build Base Player`：生成首包并稳定最终剥离元数据；输出 `LocalHotUpdate/player-v1/CognitiveShot.app`，冻结 `LocalHotUpdate/baseline/macos-v1/`。
5. `Build Patch`：仅编译业务 DLL 与该版本完整资源；使用已冻结元数据、校验 AOT 输入及原 Player 未变。
6. `Publish Local`：复制完整不可变发布目录后最后替换 `server/macos/version.json`。
7. `Show Paths`：在 Console 显示构建/缓存/服务地址。

服务命令：

```sh
python3 -m http.server 8000 --bind 127.0.0.1 --directory LocalHotUpdate/server
```

原包进入业务就绪点后检查更新。新版本完整下载校验后标记 pending；当前进程继续运行原版本，完全退出后再次打开原包才启用。更新详情提供普通检查与明确的失败版本重试；确认版本与上一版本保留。退出前候选未完成业务就绪，下次进程自动排除同一清单哈希并恢复旧版。

初始 Player/基线存在时，基础包构建会拒绝覆盖；补丁阶段不得重新 GenerateAll、修改 AOT、改平台/架构/PlayerSettings。需要这些变更时必须采用新的 packageBaseline，并在构建工具与 BootstrapSettings 一致更新。

### 独立复核与首包复建

- 首轮 IL2CPP 试包实际无服务器进入 GameEntry 就绪，卡牌/战场可加载，日志 `player-v1.log` 保留。
- 独立复核发现首次内置启动中断会错误排除唯一兜底版本；已先补失败测试再修复，内置版始终完整校验后可作为恢复下限，缓存候选仍按版本+清单哈希排除。
- 同步增强原包校验：冻结 `Frozen.playerFiles`，补丁/发布阶段校验整个 .app 文件树，保留原可执行校验。
- 未发布的首轮试包、基线和 staging 已原样归档到 verification/trial-build-before-recovery-fix；最终首包重新构建后再冻结。
- 复编译后 Unity 全项目 EditMode 最终轮 20/20 PASS（协议 19 个 + Addressables 包示例占位用例 1 个）。
- 首次复建延迟回调被域重载打断，未产生结果；改为直接在已就绪编辑器调用构建，避免把“已调度”当作“已构建”。

## 用户接手时的精确状态（2026-11-03）

用户主动要求停止后续实施并交接。以下为交接前只读复核，不代表后续步骤已执行。

- 最终基础包与补丁构建结果均为 PASS。
- 原包：`LocalHotUpdate/player-v1/CognitiveShot.app`；冻结基线：`LocalHotUpdate/baseline/macos-v1/`。
- V2 已发布：`LocalHotUpdate/server/macos/releases/1793676714/`，清单列出 87 个文件。
- V2 已完整下载并校验，缓存 pending.version=1793676714；confirmed.version=1，booting 无有效版本。
- 当前 Player PID=98770，仍执行 V1；日志 `verification/player-v1-download-v2.log` 明确显示 content=1、business=hybridclr-integration-v1、cards=9。
- 原包完整文件树 SHA-256：`de930f751b5069c349b077bae0ac08f8b1d5ff31cca4a9d60b5752572f672396`，补丁构建/发布/下载后再次核对完全未变。
- Unity EditMode 最终 20/20 PASS（19 个更新协议用例 + 1 个 Addressables 示例占位用例）；Editor 真实业务回归 10/10 PASS。
- Addressables 临时 linker 指纹误报已修正：用冻结的 addressables-settings/link.xml 在原逻辑路径重建首包输入指纹，未改冻结基线或元数据，V2 构建与发布已通过。
- V2 只修改正式启动诊断标识并增加战斗场景加载阶段日志，没有玩法修复变更；它用于验证 DLL 替换。

### 接手后的操作顺序

1. 完全退出当前 Cards Player，再打开上述同一 `.app`；不要重新构建基础包。
2. 确认日志出现 `content=1793676714` 与 `[GameEntry] Business ready: hybridclr-integration-v2; cards=9`；缓存 confirmed 应变为该版本、pending 清空。
3. 在 Player 操作真实 Start Battle、部署、出牌支付与目标选择、敌人回合、ESC 返回、再次开局。Editor 已通过，V2 Player 这轮尚未完成。
4. 停止本地 8000 服务，再完全退出重开同一原包，验证缓存 V2 能离线进入真实战斗。
5. 需要更完整验收时，用临时测试目录/独立测试缓存验证损坏文件、候选启动中断恢复与同一失败清单不反复启用。协议测试已覆盖，实际 Player 进程中断回退尚未完成；勿破坏唯一确认缓存或冻结原包。
6. 在本文追加实际结果。后续业务改动只使用 Build Patch → Publish Local；不要覆盖 `baseline/macos-v1`、不要重新 GenerateAll 或构建 Player。

本机服务命令与菜单见上文。没有提交/推送代码，没有部署远程服务。试构建和完整验证证据保存在忽略目录 LocalHotUpdate/verification。

## 实机验收记录（2026-11-03，用户操作 + 日志监督）

完成交接步骤 1–4：完全退出 V1 进程 → 重开同一原包启用 V2 → 停止本地 8000 服务 → 离线重启并完整打完真实战斗。未执行交接步骤 5（独立测试缓存的失败恢复实测）。

### 重启启用与离线启动

- 重启后缓存状态 `state.json`：confirmed=1793676714（V2），previous=1（内置版），pending/booting 清空。版本确认发生在业务就绪之后，符合 Confirm 语义。
- 服务停止后再次启动原包：日志 `[HotUpdate] package=macos-v1 content=1793676714 …` 从缓存选中 V2；`[GameEntry] Business ready: hybridclr-integration-v2; cards=9`。
- 离线更新检查走预期回退：唯一 `[HotUpdate]` 警告为 `System.IO.IOException: Update request failed: Cannot connect to destination host`，不影响战斗。

### V2 真实战斗回归（Player 实机）

- 部署完成进入玩家回合；共 4 轮玩家回合，多次 `DamageNodeAction → Success`，3 次 core hit（节点 13、6、10）。
- 敌方回合正常：`Intent` 意图广播 ×3、`IntentState` 执行；核心计数 3→2→1→0；`BattleEnd: Victory` 完整对局结束。
- ESC 重开：`ReloadScene` → 旧战斗卸载 Succeeded → 重新加载 `Scenes/Battle` Succeeded；第二局在部署完成前即退出，未观察到第二次 CombatInit。
- 退出干净：`ForgetAtShutdown` → `ClearAllBuses` → `ApplicationQuit` → IL2CPP 清理。
- 全日志无运行时异常；事件绑定清理（Clearing … bindings）在战斗卸载时正常执行。

### 观察

- `state.json` 的 `booting` 字段序列化为空指针对象而非 null，下次启动会走一次 AddRejected 空指针去重路径，无功能影响。`rejected` 中已存在一条历史空指针残留（version 0），同理无影响。
