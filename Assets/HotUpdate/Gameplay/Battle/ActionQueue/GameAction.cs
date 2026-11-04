using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue
{
    /// <summary>战斗领域变更单元：有序、可被反应插入、结果需记录。具体 GA 构造参数永远携带确定目标。</summary>
    public interface IGameAction
    {
        bool Validate(GameContext ctx);
        UniTask<GameActionResult> ExecuteAsync(GameContext ctx);
        void Cancel(GameContext ctx);
    }

    public abstract class GameAction : IGameAction
    {
        public virtual bool Validate(GameContext ctx) => true;
        public abstract UniTask<GameActionResult> ExecuteAsync(GameContext ctx);
        public virtual void Cancel(GameContext ctx) { }
    }
}
