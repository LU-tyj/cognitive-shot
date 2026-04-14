# Log

## Introduction

以日期为单位记录我的开发流程以及遇到的问题。



## 4.12

完成了 `BaseStateMachine`，基本按照 [git-amend 3D platformer](https://github.com/adammyhre/3D-Platformer) 的结构实现。

> 大致思路如下：
>
> - `IState` 负责作为State的接口，有那传统的四个方法
> - `FuncPredicate` 实现`IPredicate`接口，维护一个返回Bool的委托
> - `Transition` 实现`ITransition`接口，维护了一个`FuncPredicate` 类的Condition以及目标State
> - `StateMachine` 维护了一个内置类`StateNode` current（其有State以及自己特有的Transition set）、一个`anyTransition` set（任意状态都可以进行转换）、一个存放所有node（所有种类state）的字典，并且开放了注册条件转换的方法。其Update函数会先遍历两个Transition set，判断是否切换状态，然后再调用`current.State.OnUpdate()`
>
> 这个状态机的缺点是会把其控制的类变成超级类，因为所有的状态转换条件都可以在外部写。

通过继承BaseStateMachine，实现了CardViewFSM，其存储了CardView以及一个CardViewHandler

> `CardViewHandler` 将DOTween的函数进一步封装，并且开放了访问鼠标位置的接口

实现了卡牌的Hover、Drag等状态。其中通过CardView中的SetSortOrder来实现Hover时卡牌的渲染顺序。

但也出现了Bug：

1. Drag时出现卡牌闪烁（我猜测是状态一直频繁切换的问题）
2. Hover时如果鼠标在两张卡牌中间会出现交替闪烁的问题

交给明天解决。



### 4.13

解决了Bug1（但早上解决的忘记方法了），然后通过添加 `entryByDrag` 的bool变量来实现既可以点击使用卡牌，又可以拖拽。

> Unity内置的鼠标Drag、Enter、Click方法详细介绍：
>
> Unity 的 [OnPointerClick](https://www.google.com/search?q=OnPointerClick&client=safari&hs=lWhp&sca_esv=089c91361eed6c29&rls=en&sxsrf=ANbL-n5FoWrlXEf-8zxWsEIIW6Zpv2lPVw%3A1776088249902&ei=ufTcaffaNr7n2roPg8HrqAY&ved=2ahUKEwj5x9W8_OqTAxUmr1YBHYTnG6kQgK4QegQIARAB&uact=5&oq=unity+OnPointerClick+识别顺序&gs_lp=Egxnd3Mtd2l6LXNlcnAiIXVuaXR5IE9uUG9pbnRlckNsaWNrIOivhuWIq-mhuuW6jzIIEAAYgAQYogQyCBAAGIAEGKIEMggQABiABBiiBDIFEAAY7wVI9ShQjwdYwydwC3gAkAEGmAGcA6ABoSeqAQYzLTEyLjK4AQPIAQD4AQGYAhKgApAVwgIKEAAYRxjWBBiwA8ICBRAAGIAEwgIGEAAYFhgewgILEAAYgAQYigUYhgPCAgUQIRigAZgDAIgGAZAGCJIHCDExLjMtNS4yoAfoIrIHBTMtNS4yuAfpFMIHBTIuOC44yAcwgAgB&sclient=gws-wiz-serp&mstk=AUtExfDpF9ap_T3Esm83lE3mzXu1cLKwnhXO9CjnBaKerLiX7KpuLyVCr6656hl9RylNrOXCndTZ_3pO96AmJbgSWpUeCIlin8MQlYayF-2qsB4ydcd5izO1rIcminnqpffba-GrWAN8OqkrPTb0mv6oCjFuH5rDsKdmFvr-y0sQz8sNjNCHkGdmBMt_nAghr2CtjVqlMakLTZgVACCZk2xryIfWIJkO9uDePoyaiR-0toNSHs9XAKyUTDj-hleWIR8LTotZHn3HNbvtu-ypO37Ucb4-6NLP5BpaGbyKDgHhBBkgWQ&csui=3) 识别顺序是基于 **EventSystem** 的。如果对象同时实现了多个接口，事件优先级和相关性如下：
>
> - **拖拽优先**：如果按住物体移动，系统会优先触发 `OnInitializePotentialDrag` -> `OnBeginDrag` -> `OnDrag`，而不是 `OnPointerClick`。
> - **层级顺序**：若多个 UI 元素重叠，`EventSystem` 会根据**层级视图中从下到上**（或渲染顺序）的顺序，只触发最上层被射线检测到的元素的 `OnPointerClick`。
> - **射线检测**：如果点击区域没有被其它 UI 元素阻挡，3D 物体可以配合 `PhysicsRaycaster`响应 `OnPointerClick`

Bug2 还没有解决，用过的方法是在CardView中使用一个静态的CardView currentCardView，但不能解决问题。现在的想法是使用Handler来进行统一管理，将有一个Hover时其他所有的Collider都关闭。

还通过 [游戏开发教程：如何实现杀戮尖塔中的选择箭头](https://www.bilibili.com/video/BV1Ea411A7c1/?share_source=copy_web&vd_source=1dadf19b8a8e9197b68cfcf097161612) 学习了如何创建箭头，但实现出来的结果很怪。实现的过程就是贝塞尔曲线，给你两个点出发点和终点，然后中间取点放prefab。

> 关于这个如何接入卡牌我是这么想的（还没实现）：有两个方法，第一个是每个CardView管理一个Emitter，但没必要，所以另一个方法是统一使用一个Emitter，可以直接在场景中创建，然后新增ChoosingState，进入放法和DragState类似，只是多了一个canChoose（判断能否指东西）

明天应该可以完成我的CardView前端，即修复bug2、实现箭头选择。然后构建CardDataSO这些，开始着手后端。



## 4.14

修复了Bug2，更新了箭头效果。

Bug2修复方法：在Handler中写一个`IsOperating`的静态变量，然后在CardView中在进入HoverState、DragState、ChoosingState等时设置为true，在离开这些状态时设置为false，然后在Update方法中持续判断Col是否可以使用。

箭头效果基本都是Claude是实现，其实还行。

> 思考了下ChoosingState，得出了下面的这些结论：
>
> - CardView不能自己掌控ChoosingState，必须开放接口让别的System来调控，不然就是VM耦合了，自己根据CardModel，自己改变View，自己提供信息
>
> - System的选择上，一个常见方案是引入 `TargetingSystem`作为独立模块，专门负责：发起目标选择请求、过滤合法目标、等待玩家输入、返回结果。BattleSystem 把"需要目标"这件事委托出去，自己只等回调。这样目标选择逻辑可以复用，不和具体卡牌绑定。
>
>   View 层通过 EventBus 订阅 `TargetingStartedEvent` 开箭头，订阅 `TargetingEndedEvent` 关箭头，自己不持有任何逻辑状态。

接下来就是后端了。

也写了一下游戏文档（让gpt和gemini吵架），最终得出了一些基础的机制，现在再思考一下特殊的卡牌。





