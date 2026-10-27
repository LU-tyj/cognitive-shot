using System;
using System.Collections.Generic;
using System.Linq;
using Gameplay.Card.Cost;
using Gameplay.Card.Modifiers;
using Gameplay.Card.Runtime;
using Gameplay.Target;

namespace Gameplay.Card.ActionSteps
{
    public sealed class ActionContext
    {
        public CardModel PlayedCard { get; init; }
        public PaymentSession Payment { get; private set; }
        public CardPlayer Player;
        public List<TargetResult> StepResults { get; } = new();
        public ResolvedCost ResolvedCost { get; private set; }
        public IReadOnlyCollection<long> UsedModifierSourceIds { get; private set; } = Array.Empty<long>();
        public bool IsCommitted { get; internal set; }
        public void InitializeCost(CardResolver resolver)
        {
            if (ResolvedCost != null) throw new InvalidOperationException("Cost already initialized");
            if (PlayedCard == null) throw new InvalidOperationException("Missing played card");
            var rules = resolver.GetApplicableModifiers(PlayedCard);
            int discard = resolver.GetFinalStat(PlayedCard, CardStatType.DiscardCount, rules);
            int hp = resolver.GetFinalStat(PlayedCard, CardStatType.HpCost, rules);
            ResolvedCost = new ResolvedCost(discard, hp, PlayedCard.RequiredSuits);
            UsedModifierSourceIds = Array.AsReadOnly(rules.Select(r => r.SourceId).Distinct().ToArray());
            Payment = new PaymentSession(this);
        }
    }
}
