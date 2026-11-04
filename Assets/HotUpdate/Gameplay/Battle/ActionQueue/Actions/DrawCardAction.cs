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
                    GameActionResult.Kind.Skipped, "Deck empty, draw failed"));

            bool partial = drawn < _count;
            return UniTask.FromResult(new GameActionResult(
                partial ? GameActionResult.Kind.Skipped : GameActionResult.Kind.Success,
                partial ? $"Deck ran out early, drew only {drawn}/{_count}" : $"Drew {drawn} cards"));
        }
    }
}
