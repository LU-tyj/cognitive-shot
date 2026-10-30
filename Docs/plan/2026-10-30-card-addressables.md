---
title: CardDataBase 与卡牌 Addressables 实施
status: draft
last_updated: 2026-10-30
last_published: null
related: [../architecture/card/card-manager-architecture.md]
---
# Card Addressables Implementation Plan

目标：启动时加载 Card 标签下全部 CardDataSo，在 Completed 中按 CardId 建索引；卡牌图片改为 AssetReferenceSprite，视图负责加载和释放。

约束：保留已有用户改动、卡牌数值与预制体交互；不引入 VFX；沿用 Addressables 2.7.6 和现有对象池。

- [x] 测试数据库按 Id 查询、重复/空 Id、失败与释放；测试图片重绑、回收后迟到回调、共享引用独立释放。
- [x] 新增 Data.Card.CardDataBase：启动加载、Completed 原子建索引、Get(string)、应用结束释放。
- [x] CardDataSo/CardModel 改为 AssetReferenceSprite；CardView/CardUIView 绑定图片并处理池化生命周期。
- [x] CardManager 等数据库加载完成再创建初始牌库；战斗启动等待初始化。
- [x] 迁移 9 张卡牌和美术 Addressables 配置，清空预制体卡面静态占位引用。
- [x] 运行实际 Unity 引用编译及现有回归测试，检查迁移后的引用与 Label。

实现决定：初始牌组配置继续保留模板选择字段，初始化时按模板 CardId 从数据库取值；效果模板仍支持现有运行时接口。Card.prefab 与 CardUI.prefab 继续由原对象池实例化，图片异步绑定。

## 验证记录

- `python3 Tests/CardAddressables/run.py`：9 项通过。
- `python3 Tests/CardModifiers/run.py`：83 项通过，含异步牌库启动成功/失败检查；同步更新原测试边界中已过时的 BoardGeometry 和 MoveCoreAction 签名。
- `python3 Tests/ActionQueue/run.py`：7 项通过。
- `python3 Tests/CardModifiers/compile_unity.py --include-editor`：通过，保留 CardView 原有两个未使用字段警告。
- Unity Editor 自动刷新执行迁移，Editor.log 确认 CardAddressablesMigration 成功；9 张卡牌、18 个图片引用、9 个 Card 标签、2 个美术条目和 2 个预制体卡面字段均已核对。
- 共享切片图移至 Assets/Art，保留 GUID；Resources 中资产不能直接登记为 Addressable。
- 尚待人工 Play 验收：手牌图片、展示面板图片、场景重载及 Console。图片共享图集仍被现有装饰 UI 引用，实际内存收益取决于这些依赖，不承诺整张图集完全按需常驻。

## 使用

CardDataBase 在 BeforeSceneLoad 自动调用 LoadAsync；加载完成并且 IsReady 为 true 后，使用 `Data.Card.CardDataBase.Get("c1")` 取得模板。未就绪抛 InvalidOperationException，未知 Id 抛 KeyNotFoundException。返回的加载 handle 由数据库持有，调用者不应 Release。

CardView/CardUIView 的卡面 Image 已接入异步加载；可选 `_backImage` 字段供以后出现卡背显示元素时绑定，当前预制体无独立卡背元素。模板字段继续持有 AssetReferenceSprite，不持有已加载 Sprite。
