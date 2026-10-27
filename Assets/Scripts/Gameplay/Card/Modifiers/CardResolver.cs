using System;
using System.Collections.Generic;

namespace Gameplay.Card.Modifiers
{
    public sealed class CardResolver
    {
        private readonly CardModifierManager _modifiers;
        public CardResolver(CardModifierManager modifiers) { _modifiers = modifiers; }
        public IReadOnlyList<ModifierRegistration> GetApplicableModifiers(CardModel card) => _modifiers.GetApplicableModifiers(card);
        public int GetFinalStat(CardModel card, CardStatType statType) =>
            GetFinalStat(card, statType, GetApplicableModifiers(card));

        internal int GetFinalStat(CardModel card, CardStatType statType, IReadOnlyList<ModifierRegistration> rules)
        {
            double add = 0, mul = 1;
            bool zero = false;
            foreach (var registration in rules)
            {
                var rule = registration.Rule;
                if (rule.StatType != statType) continue;
                if (rule.Operation == ModifierOperation.Add) add += rule.Value;
                else if (rule.Value == 0) zero = true;
                else mul *= rule.Value;
            }
            // A valid zero multiplier wins even when other finite factors overflow their product.
            if (zero) return 0;
            if (mul == 0 || double.IsInfinity(mul) || double.IsNaN(mul))
                throw new OverflowException("Multiplier product is not representable");
            double subtotal = card.GetBaseStat(statType) + add;
            double value = subtotal * mul;
            if (subtotal > 0 && value == 0) throw new OverflowException("Resolved stat underflow");
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new OverflowException("Invalid resolved stat");
            value = Math.Ceiling(Math.Max(0, value));
            if (value > int.MaxValue) throw new OverflowException("Resolved stat exceeds Int32");
            return (int)value;
        }
    }
}
