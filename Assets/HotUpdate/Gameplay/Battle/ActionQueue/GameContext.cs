using Gameplay.Data;

namespace Gameplay.Battle.ActionQueue
{
    /// <summary>效果执行的战斗级共享环境（纯数据）。BattleManager 构建，随战斗存活。</summary>
    public sealed class GameContext
    {
        public BattleFieldModel BattleField;
        public ActionQueue Queue;
        public Gameplay.Battle.Buff.BuffManager Buffs;
    }
}
