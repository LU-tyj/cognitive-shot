# 新建文档

你是一个资深的unity架构师，我现在正按照gdd文档和BattleField 架构设计文档进行BattleField的实现。我现在的修改想法如下：
# NodeView
1. NodeView的外框高亮等改变可以使用Shader（我是URP）
2. localPlayerId我没看懂其用处
3. 对于Func来获得当前的交互状态，和保存一个InteractionMode变量相比，请进行抉择
4. NodeView中，现在的实现是每个Node要叠3张Image上去，我的想法是叠两张，一张底座，一张上面的Icon。Icon的切换只需要改变sprite就行了
5. 在 SerializeField 中需要添加相关的Color，供Inspector中进行调控

# BattleFieldModel
1. _scanAreas 为什么不用 OverlayType 来当 key，这样的话更好进行统一遍历，请说明理由
2. private int _nextScanGroupId = 1; 这个属性是什么
3. 我认为 BFM 中只需要一种 GetNodes 方法即可，不需要多余的 GetNearBy 等，其他的均加入一个中介，在之后进行翻译

# BattleFieldView
1. 我想使用简单的 Grid Layout Group 组建进行自适应排布，左下角为 0, 0
2. 是否需要实现Overlay 和 Badge 的 prefab。
