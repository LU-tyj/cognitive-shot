using Cysharp.Threading.Tasks;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>得 1 发子弹（连锁奖励载体，本次仅测试用）。</summary>
    public class GainBulletAction : GameAction
    {
        public override bool Validate(GameContext ctx)
        {
            return Managers.CardManager.Instance != null;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            Managers.CardManager.Instance.GainBullet();
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success, "获得 1 发子弹"));
        }
    }
}
