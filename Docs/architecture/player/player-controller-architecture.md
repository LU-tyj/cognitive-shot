---
title: PlayerController 玩家实体架构（属性 / Buff 持有与初始化分层）
status: implemented
last_updated: 2026-10-26
last_published: null
related:
  - ../card/card-cost-buff-design.md
  - ../battle/buff-system-architecture.md
  - ../card/card-manager-architecture.md
  - ../enemy/enemy-ai-system-architecture.md
  - ../turn/turn-system-architecture.md
  - ../infrastructure/event-bus-system.md
  - ../../gdd/systems/04-card-system.md
  - ../../gdd/systems/05-combat-system.md
  - ../../gdd/systems/06-roguelike-map-system.md
  - ../../gdd/systems/07-economy-growth-system.md
---

# 玩家初始化与 Run 资源边界

2026-10-26 最小 HP 支付能力已接入；其余 Run 成长/结算仍保持现有范围。实现约束见 [临时属性设计](../card/card-cost-buff-design.md)。

## 所有权

| 持有者 | 数据 |
|---|---|
| RunManager | BuffManager、ModifierManager/Resolver 引用、真实 CurrentHp、配置初始 HP、绑定的玩家 ID |
| PlayerController | 玩家实体锚点及本方 BuffContainer 引用，触发玩家身份绑定 |
| EnemyController | 敌方实体及同 Run 的敌方 BuffContainer 引用 |
| CardManager | 卡牌实例、牌库/Hand/Discard/Played；玩家实体不重复持有卡牌 |

GDD 的 Run/战斗资源分层仍适用：HP 跨战斗，Battle Buff 按场清理，Run Buff 和卡牌集合随 Run 存活。不新增玩家资源服务或另一套 HP 数据。

## 初始化

RunManager.Awake 从 `_initialHp`（默认25、至少1）初始化 CurrentHp，构造 BuffManager；可序列化引用 BuffEventDataSo 配对表，缺失使用标准事件兜底。

BattleManager 在 LocalPlayerId 就绪后调用 PlayerController.Initialize：RunManager.InitializePlayer 只绑定身份，同一玩家重复调用不会恢复 HP；随后 GetOrCreateContainer 获取同一个 Run 容器。不同玩家 ID 重绑拒绝。

EnemyController 懒构建运行时时也使用 GetOrCreateContainer；换场重建实体不替换旧 Run 容器。初始牌库在 Awake 早于玩家 ID 就绪构造，CardManager.InitBattle 会按实际 LocalPlayerId 绑定归属。

## 费用读写

CostSystem 使用 TryGetCurrentHp(playerId, out hp) 读取真实余额，不接受其他玩家的资源。支付准备先检查余额，统一提交内 ApplyHpCost 同步扣除，提交后发布 PlayerHpChangedEvent。HandView 合并刷新显示与可支付性。

HP-only 牌无需弃牌选取，仍检查并实际扣 HP。混合费用同时支付。恰好花至0按现有费用政策允许，IsRunOver 阻止后续玩家行动；不新增“必须保留1 HP”。

## 清理与未完成边界

Battle 结束和销毁统一 ClearScope(Battle)、取消未提交选择、清 ActionQueue。RunManager.OnDestroy 清所有来源并 Dispose 路由。实体重复初始化不得直接 new 容器覆盖原容器。

完整 HP HUD、受伤/恢复/商店交易、Run 结束界面与结算/存档未实现；没有以支付接入宣称完整 HP/Run 系统完成。

[实施记录](../../plan/2026-10-26-card-modifier-implementation.md)：真实 RunManager/PlayerController/CardManager 代码在引擎替身环境中验证初始 HP、归属读写、重复初始化、HP-only/混合支付和提交终态；Unity 场景/生命周期仍需手动验收。
