using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>抽 1 张牌（牌库空 → DrawFailedEvent 由 CardManager 发布，本 GA 返回 Skipped）。</summary>
    public class DrawCardAction : GameAction
    {
        public override bool Validate(GameContext ctx)
        {
            return Managers.CardManager.Instance != null && Managers.CardManager.Instance.DeckCount > 0;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            bool ok = Managers.CardManager.Instance.DrawCard();
            return UniTask.FromResult(ok
                ? new GameActionResult(GameActionResult.Kind.Success, "抽牌成功")
                : new GameActionResult(GameActionResult.Kind.Skipped, "牌库为空，抽牌失败"));
        }
    }
}
