using System;
using System.Collections.Generic;
using System.Linq;
using Gameplay.Battle.Buff;
using Utils.EventBus;

namespace Gameplay.Card.Modifiers
{
    public sealed class CardModifierManager
    {
        private readonly BuffManager _sources;
        private readonly List<ModifierRegistration> _rules = new();
        private long _sequence;
        internal CardModifierManager(BuffManager sources) { _sources = sources; }

        public bool RegisterBatch(long sourceId, int effectIndex, CardModifierScope scope, IReadOnlyList<IModifier> modifiers)
        {
            if (!_sources.IsSourceActive(sourceId) || !scope.IsValid || effectIndex < 0 || modifiers == null || modifiers.Count == 0)
                return false;
            var registeredBatch = _rules.Where(r => r.SourceId == sourceId && r.RegistrationKey.EffectIndex == effectIndex).ToList();
            if (registeredBatch.Count > 0 && registeredBatch.Count != modifiers.Count) return false;
            var pending = new List<ModifierRegistration>();
            try
            {
                for (int i = 0; i < modifiers.Count; i++)
                {
                    if (modifiers[i]?.Clone() is not StatModifier rule) return false;
                    rule.Validate();
                    var key = (sourceId, effectIndex, i);
                    var existing = _rules.Find(r => r.RegistrationKey == key);
                    if (existing != null)
                    {
                        if (!existing.Scope.Equals(scope) || !Equivalent(existing.Rule, rule)) return false;
                        continue;
                    }
                    pending.Add(new ModifierRegistration(_sequence + pending.Count + 1, sourceId, scope, rule, key,
                        _sequence + pending.Count + 1));
                }
            }
            catch (ArgumentException) { return false; }
            // No callbacks between source validation, complete validation/copy, and insertion.
            _rules.AddRange(pending);
            _sequence += pending.Count;
            if (pending.Count > 0) NotifyChanged(scope.PlayerId);
            return true;
        }

        public void RemoveModifier(long modifierId)
        {
            var rule = _rules.Find(r => r.ModifierId == modifierId);
            if (rule == null) return;
            _rules.Remove(rule);
            NotifyChanged(rule.OwnerPlayerId);
        }

        public void RemoveBySource(long sourceId) => RemoveBySource(sourceId, true);

        internal void RemoveBySource(long sourceId, bool notify)
        {
            var players = new HashSet<int>(_rules.Where(r => r.SourceId == sourceId).Select(r => r.OwnerPlayerId));
            _rules.RemoveAll(r => r.SourceId == sourceId);
            if (notify) foreach (var player in players) NotifyChanged(player);
        }

        public IReadOnlyList<ModifierRegistration> GetApplicableModifiers(CardModel card)
        {
            var result = new List<ModifierRegistration>();
            var chosenNext = new List<List<ModifierRegistration>>();
            foreach (var group in _rules.Where(r => _sources.IsSourceActive(r.SourceId) && r.Scope.Matches(card))
                         .OrderBy(r => r.Sequence).GroupBy(r => r.SourceId))
            {
                var rules = group.ToList();
                if (_sources.IsNextCardSource(group.Key))
                {
                    if (chosenNext.Any(previous => EquivalentGroup(previous, rules))) continue;
                    chosenNext.Add(rules);
                }
                result.AddRange(rules);
            }
            return result.AsReadOnly();
        }

        private static bool EquivalentGroup(List<ModifierRegistration> left, List<ModifierRegistration> right)
        {
            if (left.Count != right.Count) return false;
            var remaining = right.Select(r => r.Rule).ToList();
            foreach (var item in left)
            {
                int index = remaining.FindIndex(r => Equivalent(item.Rule, r));
                if (index < 0) return false;
                remaining.RemoveAt(index);
            }
            return true;
        }
        private static bool Equivalent(StatModifier a, StatModifier b) =>
            a.StatType == b.StatType && a.Operation == b.Operation && a.Value == b.Value;
        internal static void NotifyChanged(int playerId) => EventBus<CardModifiersChangedEvent>.Publish(
            new CardModifiersChangedEvent { PlayerId = playerId });
    }
}
