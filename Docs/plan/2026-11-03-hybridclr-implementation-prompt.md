---
title: HybridCLR 正式接入代码实现提示词
status: draft
last_updated: 2026-11-03
last_published: null
related:
  - ../architecture/hybridclr/hybridclr-integration-design.md
---

# 下一段对话的代码实现提示词

将以下正文作为下一段对话的实现要求。架构文档是本轮实现依据；已有设计意图明确，先核对项目实际状态后直接推进，不重新要求做独立实验。

---

请在 `/Users/touyijun/unity_proj/Cards` 中，按 `Docs/architecture/hybridclr/hybridclr-integration-design.md` 正式接入 HybridCLR，并完成可在本机发布补丁、启动真实战斗的实现。

这是代码与资产实施任务，不是方案咨询。不要只回复计划，不创建 HybridCLRLab、独立测试效果、故意出错卡牌或演示游戏；使用现有 Gameplay、Data、Managers、UI、Addressables 与 BattleScene。遵守 AGENTS.md；所有文档写在 Docs 中。

开始时读取上述设计、Docs/README.md，核对 git 状态、当前脚本、程序集、HybridCLR 包、Addressables 设置与 Unity 工具能力。保留用户已有未提交工作，不回退其他人的改动。默认目标为本机 macOS IL2CPP，沿用项目现有依赖与玩法。

请持续完成以下工作：

1. 将易变的真实业务整体迁入 Assets/HotUpdate，使用一个 HotUpdateAssembly；通用且无业务依赖的代码放入 Assets/Scripts/Foundation 的独立 AOT 程序集，启动与更新放入 Bootstrap，编辑器工具隔离到 Editor-only 程序集。AOT 不能引用热更新类型，热更新不能引用默认 Assembly-CSharp / firstpass。不要只移动文件夹。
2. 保留脚本和资产 GUID，处理 DOTween Modules、DottedArrow、输入生成代码、IsExternalInit、现有测试工具及编辑器工具的跨程序集引用。IEvent 与业务事件分离；修复运行时 UnityEditor 引用。避免无关玩法改造。
3. 实现正式 GameBootstrap / HotUpdateLoader / GameEntry。重构 CardDataBase、事件注册和静态清理为显式、幂等初始化，处理 Editor 无 Domain Reload；Editor 不重复 Assembly.Load。反射异步入口必须等待真实业务就绪后再确认版本。
4. 通过现有 Addressables 构建/加载真实配置、Prefab 和 BattleScene，先加载 DLL 再反序列化业务资源；普通包内场景只保留 Bootstrap。迁移并验证 SerializeReference、Buff 装配限定类型名；修复 PrototypeSetupController 的场景重载，使开始对局、ESC 返回及再次开局保持正确。
5. 实现本地清单、基线/平台兼容检查、版本比较、SHA-256/大小校验、临时下载、完整发布版本选择及缓存。先选定本次本地版本，业务就绪后检查并暂存新版，下次启动启用，不覆盖运行中的 DLL。保留 confirmed，候选启动失败在下一进程恢复，记录失败版本与清单内容哈希，自动排除同一失败内容以免反复启用；仅新内容或用户明确重试时解除。禁止同进程重复加载同名 DLL。资源 catalog 和 bundle 与 DLL 作为兼容版本组合，验证离线缓存及旧版恢复。
6. 关闭 HybridCLR 全局 IL2CPP 模式，使用项目本地 Installer；不修改 Unity Editor 安装目录。用当前本地 9.0.3 包核对菜单/API，不能照搬旧文档命名。首包冻结最终 AOT/元数据及 Addressables 构建基线；补丁不重新构建 Player 或覆盖该基线。
7. 提供正式 Editor 菜单：检查配置、构建基础包、构建补丁、发布到 LocalHotUpdate/server、显示输出路径。清单最后发布；本地服务使用 `python3 -m http.server 8000 --bind 127.0.0.1 --directory LocalHotUpdate/server`。构建产物设置合适忽略规则。
8. 使用 Unity 工具编辑场景/资产并检查编译。为兼容判断、校验、路径限制、版本选择和失败恢复添加必要测试，执行真实战斗回归。工具链允许时构建并运行 V1 IL2CPP 包，再用兼容的真实业务变更制作 V2 补丁，证明原包未变、重启后执行新逻辑；不要故意注入业务 bug。如果只做正式版本诊断变化验证 DLL 替换，要明确其不等于玩法修复验证。

已知重要依赖和风险详见架构文档：当前 IEffect 签名依赖 IGameAction，业务链需整体处理；Events.cs 有 BuffManager 等业务引用；PredefinedAssemblyUtil 仅扫描默认程序集；CardDataSo 使用 SerializeReference；Buff 记录装配限定名；PrototypeSetupController 依赖普通场景重载；现有代码可能在即便不进入业务场景时自动初始化。

这是正式接入授权，普通迁移、必要配置与本地构建不需反复询问。只有实际缺少必要权限、无法获取外部依赖或遇到会改变已明确目标的关键选择时，解释具体阻塞；继续完成不受阻塞的部分。若无法操作 Unity/构建工具链，不得假称验证成功，应完成可执行的代码与资产准备，列出精确剩余步骤和原因。

最后提供：主要架构与路径变化、真实资源迁移结果、基础包/补丁构建发布操作、已执行的测试/Player 验证、未验证项及风险。在 Docs/plan 中写标准 frontmatter 的实现与验收记录，并维护 Docs/README.md。不要在本次任务中部署远程服务、推送代码、发布外部消息或变更玩法设计。
