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

