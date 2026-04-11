# FANG CARD

## Introduction

这是一个 Unity 开发的卡牌游戏，设计目标是实现一套完整的卡牌对战系统。



### 技术栈

| 技术                           | 用途                                                |
| ------------------------------ | --------------------------------------------------- |
| **Unity（C#）**                | 主引擎与游戏逻辑                                    |
| **ScriptableObject**           | 卡牌数据配置（CardDataSO、GameConfigSO）            |
| **DOTween**                    | 卡牌拖拽、数字滚动、出场/死亡等 UI 动画             |
| **Mirror + Telepathy**         | 局域网联机，基于权威服务端架构                      |
| **EventBus（泛型 Action<T>）** | 系统间解耦通信，替代直接引用调用                    |
| **ObjectPool（泛型）**         | CardView 预制件、VFX 粒子、AudioSource 的运行时复用 |



### 架构概览

框架由 **4 个 Manager** 统一协调，下设 5 个功能层：

- **_Core**：EventBus（事件总线）、ObjectPool（对象池），构成基础设施
- **_Data**：CardDataSO / CardDatabase / GameConfigSO，纯数据，运行时只读
- **_Manager**：GameManager · BattleManager · UIManager · AudioManager，负责生命周期与调度
- **_Gameplay**：TurnSystem · ManaSystem · HandSystem · BoardSystem · ActionSystem，承载全部战斗逻辑
- **_UI / _AI**：表现层与 AI 决策，通过 EventBus 与逻辑层零耦合

核心战斗流程为：**玩家拖拽 → 合法性验证 → 资源消费 → 构建 ActionContext → ActionQueue 逐步结算 → EventBus 广播 → View/VFX/Audio 响应 → 检查游戏结束**，总计约 20 周（每天 1~2 小时）可完整实现，含 AI 人机、卡组构建、局域网联机与 Rogue 拓展模式。

------

## 文档参考

交互式架构文档位于：

```
Docs/card_game_framework.html
```

使用浏览器直接打开即可，包含以下三个标签页：

- **① 模块架构**：可折叠的目录树，展示所有 `.cs` 文件的职责说明，以及 4 个 Manager 卡片的角色描述
- **② 核心流程**：从「打出一张卡牌」到「效果结算完成」的 8 步调用链，点击每步可展开详细说明与方法签名
- **③ 实现时间线**：7 个阶段 × 共约 20 周的开发计划，含每周任务拆解与关键实现要点

> 该文档不依赖外部资源，离线可用。