using Cysharp.Threading.Tasks;
using Data.Card;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>获得卡牌：模板实例化 ×count 入手牌（瞬态标记由模板 IsTransient 数据驱动）。</summary>
    public class GainCardAction : GameAction
    {
        private readonly CardDataSo _template;
        private readonly int _count;

        public GainCardAction(CardDataSo template, int count = 1)
        {
            _template = template;
            _count = count;
        }

        public override bool Validate(GameContext ctx)
        {
            return _template != null && Managers.CardManager.Instance != null;
        }

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            Managers.CardManager.Instance.GainCard(_template, _count);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success, $"Gained {_count}x {_template.CardName}"));
        }
    }
}
