using System;
using System.Collections.Generic;
using System.Linq;
using Data.Card;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Modifiers;
using Gameplay.Card.Zones;
using Managers;

namespace Gameplay.Card.Cost
{
    /// <summary>All entry points share exact-set suit matching. Resources stay in their existing owners.</summary>
    public sealed class CostSystem
    {
        private readonly CardManager _cards;
        private readonly RunManager _run;
        private readonly CardResolver _resolver;
        public CostSystem(CardManager cards, RunManager run, CardResolver resolver)
        { _cards = cards; _run = run; _resolver = resolver; }
        public bool CanPlay(CardModel card)
        {
            if (_cards == null || _run == null || !_run.TryGetCurrentHp(card.OwnerPlayerId, out var hp)) return false;
            try
            {
                return CanPlay(_resolver.GetFinalStat(card, CardStatType.DiscardCount),
                    _resolver.GetFinalStat(card, CardStatType.HpCost), card.RequiredSuits,
                    _cards.HandModels, hp, card.CardId, card.OwnerPlayerId);
            }
            catch (OverflowException) { return false; }
        }
        public bool CanPlay(ActionContext context)
        {
            var cost = context.ResolvedCost;
            return cost != null && _run != null && _run.TryGetCurrentHp(context.PlayedCard.OwnerPlayerId, out var hp) &&
                CanPlay(cost.DiscardCount, cost.HpCost, cost.RequiredSuits, _cards.HandModels, hp,
                    context.PlayedCard.CardId, context.PlayedCard.OwnerPlayerId);
        }
        public bool CanCompletePayment(ActionContext context, IReadOnlyCollection<int> selectedIds, int candidateId)
        {
            if (context.ResolvedCost == null || context.IsCommitted || selectedIds.Contains(candidateId) ||
                !_run.TryGetCurrentHp(context.PlayedCard.OwnerPlayerId, out int hp) || hp < context.ResolvedCost.HpCost) return false;
            var forced = selectedIds.ToList();
            forced.Add(candidateId);
            var cost = context.ResolvedCost;
            return ExistsPaymentSet(cost.DiscardCount, cost.RequiredSuits, _cards.HandModels, forced,
                context.PlayedCard.CardId, context.PlayedCard.OwnerPlayerId);
        }
        public bool ValidatePayment(ActionContext context)
        {
            var cost = context.ResolvedCost;
            return cost != null && _run.TryGetCurrentHp(context.PlayedCard.OwnerPlayerId, out int hp) && hp >= cost.HpCost &&
                ValidatePayment(cost.DiscardCount, cost.RequiredSuits, _cards.HandModels, context.Payment.ReservedIds,
                    context.PlayedCard.CardId, context.PlayedCard.OwnerPlayerId);
        }
        internal bool TryPreparePayment(ActionContext context, out PreparedPayment payment)
        {
            payment = null;
            if (context.IsCommitted || context.ResolvedCost == null || !IsCostCurrent(context) || !ValidatePayment(context)) return false;
            var chosen = context.Payment.ReservedIds.Select(id => _cards.HandModels.First(c => c.CardId == id)).ToArray();
            payment = new PreparedPayment(context, chosen, context.ResolvedCost.HpCost);
            return true;
        }
        internal void ApplyPayment(PreparedPayment payment)
        {
            _cards.ApplyConsumedCards(payment.Cards);
            _run.ApplyHpCost(payment.Context.PlayedCard.OwnerPlayerId, payment.HpCost);
        }
        internal void PublishPayment(PreparedPayment payment)
        {
            _cards.PublishConsumedCards(payment.Cards);
            if (payment.HpCost > 0) _run.PublishHpChanged();
        }
        internal bool IsCostCurrent(ActionContext context)
        {
            try
            {
                var rules = _resolver.GetApplicableModifiers(context.PlayedCard);
                return _resolver.GetFinalStat(context.PlayedCard, CardStatType.DiscardCount, rules) == context.ResolvedCost.DiscardCount &&
                    _resolver.GetFinalStat(context.PlayedCard, CardStatType.HpCost, rules) == context.ResolvedCost.HpCost &&
                    new HashSet<long>(context.UsedModifierSourceIds).SetEquals(rules.Select(r => r.SourceId));
            }
            catch (OverflowException) { return false; }
        }
        public static bool CanPlay(int discardCount, int hpCost, IReadOnlyList<CardSuit> suits,
            IReadOnlyList<CardModel> hand, int currentHp, int excludeCardId, int playerId) =>
            hpCost >= 0 && currentHp >= hpCost && ExistsPaymentSet(discardCount, suits, hand, Array.Empty<int>(), excludeCardId, playerId);

        public static bool ValidatePayment(int discardCount, IReadOnlyList<CardSuit> suits, IReadOnlyList<CardModel> hand,
            IReadOnlyList<int> selectedIds, int excludeCardId, int playerId)
        {
            if (discardCount < 0 || suits == null || selectedIds == null || selectedIds.Count != discardCount ||
                selectedIds.Distinct().Count() != selectedIds.Count) return false;
            var selected = new List<CardModel>();
            foreach (int id in selectedIds)
            {
                var card = hand.FirstOrDefault(c => c.CardId == id && c.CardId != excludeCardId &&
                    c.OwnerPlayerId == playerId && c.CurrentZone == CardZone.Hand);
                if (card == null) return false;
                selected.Add(card);
            }
            return HasSuitMatching(selected, suits, Math.Min(discardCount, suits.Count));
        }
        private static bool ExistsPaymentSet(int count, IReadOnlyList<CardSuit> suits, IReadOnlyList<CardModel> hand,
            IReadOnlyCollection<int> forcedIds, int excludeCardId, int playerId)
        {
            if (count < 0 || suits == null || hand == null || forcedIds == null ||
                forcedIds.Distinct().Count() != forcedIds.Count || forcedIds.Count > count) return false;
            var eligible = hand.Where(c => c.CardId != excludeCardId && c.OwnerPlayerId == playerId && c.CurrentZone == CardZone.Hand)
                .GroupBy(c => c.CardId).Select(g => g.First()).ToList();
            if (count > eligible.Count) return false;
            var forced = eligible.Where(c => forcedIds.Contains(c.CardId)).ToList();
            if (forced.Count != forcedIds.Count) return false;
            var pool = eligible.Where(c => !forcedIds.Contains(c.CardId)).ToList();
            return SearchSets(0);
            bool SearchSets(int index)
            {
                if (forced.Count == count) return HasSuitMatching(forced, suits, Math.Min(count, suits.Count));
                if (pool.Count - index < count - forced.Count) return false;
                for (int i = index; i < pool.Count; i++)
                {
                    forced.Add(pool[i]);
                    if (SearchSets(i + 1)) return true;
                    forced.RemoveAt(forced.Count - 1);
                }
                return false;
            }
        }
        private static bool HasSuitMatching(IReadOnlyList<CardModel> cards, IReadOnlyList<CardSuit> suits, int required)
        {
            if (required == 0) return true;
            var assigned = Enumerable.Repeat(-1, suits.Count).ToArray();
            int matches = 0;
            for (int card = 0; card < cards.Count; card++)
                if (Augment(card, new bool[suits.Count]) && ++matches >= required) return true;
            return false;
            bool Augment(int card, bool[] seen)
            {
                for (int slot = 0; slot < suits.Count; slot++)
                {
                    if (seen[slot] || ((cards[card].Suits & suits[slot]) == 0 && (cards[card].Suits & CardSuit.Silver) == 0)) continue;
                    seen[slot] = true;
                    if (assigned[slot] < 0 || Augment(assigned[slot], seen))
                    { assigned[slot] = card; return true; }
                }
                return false;
            }
        }
    }
    internal sealed class PreparedPayment
    {
        internal ActionContext Context { get; }
        internal IReadOnlyList<CardModel> Cards { get; }
        internal int HpCost { get; }
        internal PreparedPayment(ActionContext context, IReadOnlyList<CardModel> cards, int hpCost)
        { Context = context; Cards = cards; HpCost = hpCost; }
    }
}
