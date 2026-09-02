using System.Collections.Generic;
using Gameplay.Card.Cost;
using Gameplay.Card.Runtime;
using Gameplay.Target;

namespace Gameplay.Card.ActionSteps
{
    /// <summary>一次出牌流程的共享上下文（纯数据）。</summary>
    public sealed class ActionContext
    {
        public CardModel PlayedCard;
        public PaymentSession Payment;
        public CardPlayer Player;
        public List<TargetResult> StepResults { get; } = new();
    }
}
