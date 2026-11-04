using System.Collections.Generic;
using Data.Card;
using Gameplay.Battle.ActionQueue;

namespace Data.Effect
{
    /// <summary>卡牌效果统一接口：静态数据内嵌于 CardDataSo，运行时副本由 CardModel 经 Clone 派生。</summary>
    public interface IEffect
    {
        TargetSpec TargetSpec { get; }

        /// <summary>目标已确定的纯翻译；无法构建时返回 null（装配层跳过并警告）。</summary>
        IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext);

        /// <summary>运行时深拷贝：资产引用共享，可变参数逐实例复制。</summary>
        IEffect Clone();
    }
}
