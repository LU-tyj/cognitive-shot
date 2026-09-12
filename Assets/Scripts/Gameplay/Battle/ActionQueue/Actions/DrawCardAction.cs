using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>抽 count 张牌；中途牌库耗尽则停止并返回 Skipped（DrawFailedEvent 由 CardManager 发布）。</summary>
    public class DrawCardAction : GameAction
    {
        private readonly int _count;

        public DrawCardAction(int count = 1)
        {
            _count = count;
        }

        public override bool Validate(GameContext ctx)
        {
            return Managers.CardManager.Instance != null && Managers.CardManager.Instance.DeckCount > 0;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var manager = Managers.CardManager.Instance;
            int drawn = 0;
            while (drawn < _count && manager.DrawCard())
                drawn++;

            if (drawn == 0)
                return UniTask.FromResult(new GameActionResult(
                    GameActionResult.Kind.Skipped, "牌库为空，抽牌失败"));

            bool partial = drawn < _count;
            return UniTask.FromResult(new GameActionResult(
                partial ? GameActionResult.Kind.Skipped : GameActionResult.Kind.Success,
                partial ? $"牌库提前耗尽，仅抽 {drawn}/{_count} 张" : $"抽牌 {drawn} 张"));
        }
    }
}
