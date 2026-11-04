---
title: HybridCLR 正式接入与本地补丁发布方案
status: draft
last_updated: 2026-11-03
last_published: null
related:
  - hybridclr-boundary-design.html
  - ../battle/card-effect-binding-architecture.md
  - ../../plan/2026-11-03-hybridclr-implementation-prompt.md
---

# HybridCLR 正式接入与本地补丁发布方案

## 1. 目标与范围

直接为 Cognitive Shot 接入可维护的 HybridCLR 架构：易变业务整体迁入热更新程序集，通用层、启动层和编辑器工具分别隔离；通过现有 Addressables 加载真实配置、Prefab 和战斗场景；使用本机 HTTP 服务发布补丁。

不创建 HybridCLRLab、测试效果接口、故意出错的卡牌或演示战斗。架构接入和验收均使用现有游戏。公开示例项目只作实现参考，不复制成项目的前置实验。

本文替代原 `hybridclr-local-lab-design.md`。本次仅调整文档，没有迁移业务脚本、修改场景、构建玩家或发布补丁。后续代码实现的授权提示词见关联文档。

完成标准：原安装包不替换，在本机下载兼容的业务 DLL/必要资源，重启后进入真实战斗并表现出已记录的业务变化；下载失败不破坏可用内容，启动失败可在下一进程恢复。

默认由实施者采用的选择：先支持当前 Mac 的 StandaloneOSX/IL2CPP，保留扩展平台字段；只建一个业务热更新 DLL；沿用 Addressables；更新在下次启动启用。不接入云平台、账号、运营后台，不采购商业热重载版本，不重做玩法。

## 2. 当前事实与待验证项

2026-11-03 文件检查：

| 项目 | 状态 |
|---|---|
| Unity / HybridCLR | 6000.3.27f2 / 本地包 9.0.3 |
| 热更新程序集 | `Assets/HotUpdate/HotUpdateAssembly.asmdef` 已登记，仅定义名称，尚无业务脚本 |
| 主要代码 | 在 `Assets/Scripts/` 默认程序集；不是 AGENTS 历史描述中的早期仅 UI 状态 |
| 启动场景 | 当前构建列表开启 `Assets/Scenes/BattleScene.unity` |
| IL2CPP 配置 | Standalone/Android 已配置 IL2CPP；useGlobalIl2cpp=true，拟改为项目本地安装 |
| 资源 | Addressables 已接入；仍须清点配置、预制体、场景和直接引用 |
| 出包前检查 | `EventBusUtil.cs` 顶部 UnityEditor 引用未加条件保护 |
| 自动初始化 | CardDataBase、EventBusUtil 使用 RuntimeInitializeOnLoadMethod；迁移后需显式组织 |
| 资源类型身份 | CardDataSo 使用 SerializeReference；Buff 配置保存装配限定类型名 |
| 场景重载 | PrototypeSetupController 当前按 buildIndex / scene.name 重载，需兼容 Addressables 场景 |

尚未实机验证 Installer 状态、工具链、Player 编译和补丁加载。实施前重新检查 git 状态及源码，避免依赖这张表覆盖用户后续变更。

本地 9.0.3 的实际菜单为 `HybridCLR/CompileDll/MacOS`、`HybridCLR/CompileDll/ActiveBuildTarget_Release`；编译 API 为 `HybridCLR.Commands.CompileDllCommand.CompileDll(BuildTarget, bool)`。旧网页中的菜单或命名空间不一定适用。

## 3. 目录与程序集

```text
Assets/
├─ Scripts/
│  ├─ Bootstrap/                       Game.Bootstrap.asmdef，AOT
│  │  ├─ GameBootstrap.cs
│  │  ├─ UpdateService.cs
│  │  ├─ UpdateManifest.cs
│  │  ├─ PatchStore.cs
│  │  ├─ HotUpdateLoader.cs
│  │  └─ BootstrapSettings.cs
│  ├─ Foundation/                      Game.Foundation.asmdef，AOT
│  │  ├─ StateMachine/
│  │  ├─ Pool/
│  │  └─ Events/                       IEvent / EventBus / EventBinding
│  └─ Editor/                          Game.Editor.asmdef，Editor only
│     ├─ BuildAndPublish/
│     ├─ Migration/
│     └─ 原有导入、校验与资源迁移工具
├─ HotUpdate/
│  ├─ HotUpdateAssembly.asmdef          唯一业务 DLL
│  ├─ Entry/GameEntry.cs
│  ├─ Gameplay/
│  ├─ Managers/
│  ├─ Data/
│  ├─ UI/
│  ├─ Events/                          业务事件、Buff 事件注册
│  └─ Prototype/                       现有对局设置流程，保留现有用途
├─ Scenes/Bootstrap.unity              随包启动场景
└─ StreamingAssets/HotUpdate/           首版清单、DLL、必要元数据/本地资源包
```

不在 `Scripts` 根目录直接创建覆盖所有子目录的 asmdef。分别建立 Foundation、Bootstrap、Editor 边界，降低编辑器代码被错误纳入运行时的风险。

引用关系：

```text
Game.Bootstrap → Game.Foundation / HybridCLR.Runtime / 资源加载运行库
HotUpdateAssembly → Game.Foundation / 所需 Unity 包与第三方程序集
Game.Editor → 所需 AOT / 业务 / HybridCLR.Editor / Addressables Editor
AOT → 通过反射入口启动 HotUpdateAssembly，不直接引用业务类型
```

HotUpdateAssembly 设置 `autoReferenced:false`；Editor 若直接使用业务类型必须显式引用。第一版不预建 Contracts：启动入口使用无业务参数的稳定静态异步入口或受控反射桥接即可。需要跨层接口时，只提取确实共享且无业务反向依赖的契约。

### 3.1 现有模块落点与改动目的

| 现有内容 | 落点 | 目的 / 注意事项 |
|---|---|---|
| Gameplay、Data、UI | HotUpdate | 保留 IEffect→IGameAction→GameContext 依赖链，规则和表现可一起更新 |
| BattleManager、CardManager、RunManager | HotUpdate/Managers | 它们是业务组合根，不因为 Manager 名称而留 AOT |
| RandomManager | HotUpdate/Managers | 当前有业务子系统枚举和重放语义，不随意拆解或改变随机序列 |
| Singleton | 默认随业务迁移；有真实基础层调用再提取 | 不为目录整齐制造反向依赖 |
| 通用状态机、ObjectPool | Foundation | 仅保留与游戏业务无关的内核 |
| EventBus、EventBinding、IEvent | Foundation | IEvent 从业务 Events.cs 中拆出；避免 Foundation 引用业务类型 |
| Events.cs 中具体事件 | HotUpdate/Events | 保留 BuffManager、TargetingSessionContext 等业务依赖在同一层 |
| EventBusUtil、PredefinedAssemblyUtil | 拆为通用清理/注册能力与业务注册器 | 不再仅扫描默认程序集；热更新入口显式注册，退出时清理 |
| Assets/Editor 的工具 | Scripts/Editor 或现有 Editor-only asmdef | 更新引用、硬编码路径，保留原工具能力 |
| BuffEventTypeDrawer | 属性保留业务；PropertyDrawer 实现移入 Editor | 避免运行时依赖 UnityEditor |
| CardInput 自动生成代码 | 核对消费者；需要时独立输入程序集 | 自定义 asmdef 不能引用默认 Assembly-CSharp；同步生成设置，不手改生成结果作为长期方案 |
| DOTween Modules、DottedArrow | 独立第三方程序集，保留 AOT | 支持业务自定义 asmdef 引用；不得依赖默认 firstpass；避免将示例脚本带入运行库 |
| IsExternalInit | 按实际 record/init 使用的程序集提供兼容方案 | 当前 internal 定义不能假定跨程序集可见；避免编译时缺失或重复类型冲突 |
| Test 脚本、TutorialInfo | 逐项检查引用并归入测试/Editor/必要业务程序集 | 即使不进构建场景，也可能参与编译；不直接删除原有测试工具 |

移动脚本必须保留 `.meta` GUID，更新路径引用；GUID 保留并不能自动解决 SerializeReference 的程序集身份变化。

## 4. AOT 启动与本地更新

### 4.1 必要职责与方法

以下是建议类/方法，不要求机械拆成每项一个文件，但职责必须完整：

| 类 / 方法 | 工作内容 | 目的 |
|---|---|---|
| GameBootstrap.Start / BootAsync | 统一启动状态与错误展示 | 更新代码未加载时也能启动和恢复 |
| UpdateService.CheckAsync | 获取清单，比较基线、平台、版本 | 只接受兼容补丁，超时后选择已验证本地内容 |
| UpdateService.DownloadAsync | 下载版本内容，校验大小与 SHA-256 | 不把部分下载当可用版本 |
| PatchStore.Stage / Select / Confirm / Reject | 管理内置、候选、确认版本 | 重启启用，失败保留旧内容 |
| HotUpdateLoader.LoadMetadata | 加载与安装包匹配的必要 AOT 元数据 | 支持业务对 AOT 泛型的调用 |
| HotUpdateLoader.LoadAssembly | 按依赖顺序 Assembly.Load | 每个进程同名业务 DLL 只加载一次 |
| HotUpdateLoader.InvokeEntry | 反射找到 GameEntry 并启动 | AOT 不引用真实业务类型 |
| BootstrapSettings | 本地地址、超时、资源入口、基线与诊断开关 | 避免把机器绝对路径编译进游戏 |

AOT 的默认最小更新界面显示下载进度、失败重试、离线继续、包体与业务版本；不重做游戏 UI。具体 UI 框架沿用项目习惯，在实施时读取相应 Unity UI 技能。

### 4.2 启动顺序与所有权

```text
AOT Bootstrap
→ 检查上次候选是否启动失败
→ 从已完整下载的本地内容选择本次内置、已确认或候选版本
→ 加载对应包基线的必要 AOT 元数据
→ 加载业务 DLL
→ 配置所选 Addressables 内容版本并初始化资源系统
→ 显式初始化 EventBus、CardDataBase 等业务服务
→ 通过 Addressables 加载真实 BattleScene
→ 配置成功且场景就绪后确认版本
→ 检查本机服务器更新（短超时，可后台或手动触发）
→ 下载并校验完整新版，保存 pending，提示下次启动启用
```

热更新入口负责业务初始化和战斗资源加载；AOT 负责内容选择、基础文件读取、DLL 和必要元数据加载。实现中确定唯一的资源系统初始化入口，禁止 CardDataBase 自动初始化抢跑到 DLL 加载之前。

本次进程的版本在加载前确定；本次新下载的内容不改变该选择。启动器/更新服务在进入业务后继续存活以支持检查与暂存，不重复加载业务 DLL。

用 coroutine/Task 或现有 UniTask 都可，需确保 AOT 保留和元数据正确。反射调用异步方法时必须等待其完成、传播异常，不能把“反射调用成功返回一个 Task”误判为首屏已就绪。

Editor 已有程序集，不重复 Assembly.Load；Editor 直读资源仅用于日常开发，不作为热更新验收证据。支持从 Bootstrap Play 进入战斗；直接 Play BattleScene 如要保留，必须复用显式、幂等的初始化入口。

## 5. 真实资源接入与迁移

1. 清点 BattleScene、卡牌与展示面板 Prefab、棋盘/节点、卡牌/敌人/Buff ScriptableObject、图片及直接引用资源，记录迁移前基线。
2. 为业务场景设置稳定 Addressables 地址，例如 `Scenes/Battle`；业务资源按现有引用方式和标签整理，不凭文件名全部重新命名。
3. 随包普通场景只保留 Bootstrap。热更新脚本对应资源使用 AB/Addressables 构建，不直接作为随包普通场景或 Resources 资产反序列化。
4. 更新 PrototypeSetupController 的重载逻辑：通过业务场景服务持有 Addressables SceneInstance/加载句柄，正确卸载与重载，保留 Start Battle / ESC 行为。不能继续依赖 BattleScene 在 Build Settings 中的 buildIndex。
5. 为涉及 SerializeReference 的类型制定显式旧名到新程序集映射；使用适用的 MovedFrom 或迁移脚本处理并验证所有卡牌效果与敌人意图。Buff 装配限定名字符串按具体字段迁移，禁止跨项目粗暴全局文本替换。
6. 将 CardDataBase Bootstrap/Reset 和事件扫描改为显式、幂等生命周期，支持战斗重载及 Editor 无 Domain Reload。事件监听和资源句柄正确释放，不提前清理跨战斗 Run 状态。
7. 已有 Editor 工具继续可用，更新导入器/资源迁移器中的路径、程序集引用、类型下拉。

### 5.1 DLL 与资源必须形成同一个发布版本

发布单元包含 DLL、所选资源 catalog 及其可用 bundle、兼容基线和完整性清单。先暂存并验证完整依赖，再切换版本指针。

实施时必须选定可离线读取的 Addressables 路径策略并记录：首包资源内置，补丁内容在独立版本目录或 Unity 已验证缓存内可解析；保持 catalog 的 InternalId 与 bundle 实际路径一致。不要仅下载一个 catalog 就宣称完成资源更新，不假定服务器永远在线，也不要让最新全局 catalog 覆盖旧版回退所需内容。

优先使用项目已安装 Addressables 的受支持构建/更新和缓存 API；如需路径转换，先验证完整依赖解析与离线加载。锁定 Addressables 内容构建基线和 content-state 产物，按包体版本归档。纯代码补丁可复用旧资源清单，但必须确认类型和资源结构仍兼容。

## 6. 本地发布协议与恢复策略

默认输出 `LocalHotUpdate/`，不属于文档；加入合适忽略规则，不提交构建缓存。

```text
LocalHotUpdate/
├─ player-v1/                        冻结的原始 .app
├─ baseline/<packageBaseline>/       AOT DLL、设置、Addressables content-state
└─ server/macos/
   ├─ version.json                  当前候选发布清单
   └─ releases/<contentVersion>/    业务 DLL、catalog、资源包与版本清单
```

开发机启动服务：

```bash
python3 -m http.server 8000 --bind 127.0.0.1 --directory LocalHotUpdate/server
```

默认清单地址 `http://127.0.0.1:8000/macos/version.json`。只监听本机即可；第一阶段不做局域网手机/云端部署。首次安装工具链和 HybridCLR 依赖可能仍需联网，与补丁本地化不冲突。

清单至少包含 schemaVersion、packageBaseline、platform、contentVersion（可比较整数）、entryType、资源入口与文件列表；每个文件记录相对路径、size、SHA-256、用途。版本号来自发布配置，不依赖业务日志解析。生产 HTTPS/签名验证留作后续，SHA-256 本身仅验证完整性，不证明发布者身份。

缓存使用 `Application.persistentDataPath/HotUpdate/<packageBaseline>/<platform>/`，不混用正式存档。路径归一化并限制在版本目录内；拒绝不兼容基线、平台、无效版本、越界路径和校验失败。

临时下载 → 校验 → 版本完整性确认 → 保存 pending；启动候选前写 booting，成功进入业务就绪点后更新 confirmed，保留上一版本。指针采用临时写入后替换，旧指针留到新内容完整就绪。

如果上次 booting 未清除，下一次跳过失败候选并回到 confirmed，必要时内置版。加载后异常不在同一进程换回另一个同名 DLL；退出后恢复。确认成功仅覆盖已定义的业务就绪点，不声称能够捕获全部后续玩法错误。

失败记录包含 contentVersion 与发布清单内容哈希，自动更新排除同一失败内容，避免回退后再次下载并循环启用。仅服务器提供新的兼容发布内容，或用户明确选择重试，才能重新成为候选；重试前仍执行完整校验。

## 7. 构建与发布工具

在正式 `Tools/Cognitive Shot/Hot Update/` 下提供菜单，实施时可以调整名称但须更新操作文档：

| 菜单职责 | 相关 API / 产物 | 验收 |
|---|---|---|
| Validate Setup | 程序集依赖、HybridCLR 设置、资源入口、工具链状态 | 报出具体阻塞，不静默忽略 |
| Build Base Player | GenerateAll、准备首版 DLL/元数据/资源、构建 Player | 从 Bootstrap 进入真实战斗 |
| Build Patch | CompileDll(target,false)、构建所需 Addressables 内容 | 不构建新 Player，不覆盖旧 AOT 基线 |
| Publish Local | 复制到独立发布目录，生成哈希，最后写 version.json | 服务器内容完整可下载 |
| Show Paths / Open Output | 显示产物、基线、缓存路径 | 可手动检查来源 |

当前包 API：`HybridCLR.Commands.PrebuildCommand.GenerateAll()`；`HybridCLR.Commands.CompileDllCommand.CompileDll(BuildTarget.StandaloneOSX, false)`。

首包生成后归档最终 Player 对应的 `HybridCLRData/AssembliesPostIl2CppStrip/StandaloneOSX/` 与配置。补充元数据列表按 AOTGenericReferences 的生成建议和真实依赖核对，使用 SuperSet 并检查 API 返回值；不能在每次补丁时用新 AOT 文件覆盖已发布包基线。

实际构建顺序以依赖闭环为准：平台与设置冻结 → 编译/生成 → DLL 与元数据准备 → Addressables 内容准备 → Player 构建 → 基线一致性核对 → 冻结。元数据需要调整时在首包冻结前完成重建，记录实际过程。

## 8. Unity Editor 配置及执行顺序

1. 实施前保存当前改动并查看 git 状态；不回退用户未提交内容。
2. Unity Hub 核对 Mac IL2CPP 模块；核对 Xcode 工具链。`HybridCLR/Settings...` 开启 Enable，关闭 Use Global Il2cpp，`Installer...` 使用项目本地安装，不改 Editor 全局 libil2cpp。
3. 通过实际菜单/工具检查当前包版本；按第 3 节建立程序集并保留 GUID，修复所有编译错误，再迁移资产序列化引用。
4. 新建 Bootstrap.unity，挂正式 GameBootstrap；配置更新地址与基线。BootstrapSettings 不引用热更新类型或业务 ScriptableObject。
5. 在 Addressables Groups 配置真实业务场景、配置与 Prefab；按第 5 节确定首包和补丁路径、构建产物归档。
6. `File → Build Profiles` 选择 macOS，Player Settings 核对 IL2CPP、.NET Framework、固定架构，首包和补丁统一 Release。构建普通场景列表只包含 Bootstrap；BattleScene 通过 Addressables 进入。
7. 本地 HTTP 在开发配置中允许；选择仅开发可用的配置开关，记录恢复要求。首包与补丁编译 Development 状态保持一致，避免混用。
8. 运行 Validate Setup、Build Base Player，打开原始 .app 验证完整战斗。记录业务版本、DLL 哈希与 Player 可执行哈希，冻结基础包。
9. 对真实业务做一项已明确记录、可观察的兼容变更，不故意破坏逻辑；如暂无真实缺陷，可只增加正式启动版本诊断标识，验证同一业务 DLL 已替换，标明此项不等于玩法修复验收。
10. Build Patch → Publish Local → 启动本机服务 → 原玩家下载补丁 → 完全退出并重开，验证真实业务与资源。

以上是待实施操作，不代表已经执行。后续通过 Unity CLI/官方工具创建、编辑场景和资产，不手写复杂场景 YAML；无法操作 Editor 时交付代码和精确剩余操作，明确未验证项。

## 9. 实施任务顺序与验收

| 阶段 | 交付 | 必须验证 |
|---|---|---|
| 依赖与资产清点 | 脚本落点、第三方依赖、序列化身份映射、旧行为基线 | 未遗漏默认程序集依赖或用户修改 |
| 程序集迁移 | Foundation / Bootstrap / HotUpdate / Editor | Editor、Player 脚本编译通过；AOT 无业务反向引用 |
| 初始化与资源迁移 | 正式入口、Addressables BattleScene、幂等初始化 | 配置完整、卡牌效果未丢失、重载/ESC 行为正确 |
| 更新与本地发布 | 清单、校验、候选缓存、构建菜单 | 半成品不启用；离线选用可用内容 |
| 基础包与补丁验收 | 原 Player、真实 DLL 补丁、必要资源、结果记录 | 原包不变，重启执行新版业务 |

回归至少覆盖：对局设置、开始战斗、出牌与支付、目标选择、伤害与 Buff、敌人意图、回合切换、ESC 返回与重开；以当前可运行能力为准，不在此轮扩展玩法。

更新验收覆盖：无服务器的内置启动、下载和重启启用、缓存离线进入战斗、损坏文件拒绝、错误平台/基线拒绝、下载中断、候选启动失败下一次回退、代码与资源组合一致。不会制造正式业务缺陷；错误文件/不兼容清单使用独立测试发布目录。

对解析、兼容判断、路径约束、校验、版本选择与候选恢复写有意义的自动化测试；迁移和资源恢复还需 Editor/Player 集成验证。不要用“Editor Play 正常”替代 IL2CPP Player 补丁验收，也不为每个机械搬迁脚本编写重复测试。

## 10. 风险、限制与交付要求

- 程序集迁移是一次新的基础包边界；此前不支持该结构的已安装程序不能靠补丁自动获得启动器。
- 普通程序集热更新不改变已有原生/AOT 成员或引擎代码；新增被裁剪的 AOT API 调用需分析兼容性，必要时新包。
- 第三方模块程序集化、SerializeReference 身份迁移、Addressables 内容版本切换是实际工程任务，不得仅创建目录就声称完成。
- 不预先拆分每个业务系统一个 DLL，不为了热更新重写 MVC/FSM/事件模型或引入第二个资源框架。
- 业务脚本与资源变更保留原 GUID，资产迁移要可检查、可重复执行；发现缺失类型必须修复而非重置资产掩盖。
- 日志报告真实包体/业务/资源版本、来源与阶段；失败信息对用户可理解，详细异常保留诊断。
- 最终提供代码与资产改动、构建发布操作、已运行验证及未运行项。验证记录写在 `Docs/plan/`，所有 Markdown 使用标准 frontmatter。

## 11. 参考

- 项目本地 `Packages/com.code-philosophy.hybridclr/Editor/Commands/`：实际 9.0.3 菜单/API。
- [HybridCLR 安装](https://www.hybridclr.cn/docs/basic/install)、[程序集划分](https://www.hybridclr.cn/docs/basic/hotupdateassemblysetting)、[编译](https://www.hybridclr.cn/docs/basic/compileassembly)、[加载](https://www.hybridclr.cn/docs/basic/runhotupdatecodes)、[组件资源要求](https://www.hybridclr.cn/docs/basic/monobehaviour)、[AOT 泛型](https://www.hybridclr.cn/docs/basic/aotgeneric)。
- [Deer](https://github.com/It-Life/Deer_GameFramework_Wolong)：底层与更新流程固定、业务热更新的公开参考。
- [TEngine](https://github.com/Alex-Rachel/TEngine)：启动主程序集与业务热更新程序集结构参考。

这些来源用于解释机制与参考结构，本文件的具体目录、版本协议、恢复策略是针对本项目的设计；实施时核对本地包与当前文档，不把其他框架的内部 API 当作本项目现有能力。
