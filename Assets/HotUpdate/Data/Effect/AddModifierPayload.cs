using System;
using System.Collections.Generic;
using Data.Card;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Gameplay.Card.Modifiers;
using Managers;
using UnityEngine;

namespace Data.Effect
{
    [Serializable, AddTypeMenu("Data/Effect/AddModifier")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "AddModifierPayload")]
    public sealed class AddModifierPayload : EffectPayload
    {
        public enum ScopeKind { CarrierPlayer, CarrierCardType, SpecificCardInstance }
        [SerializeField] private ScopeKind _scope;
        [SerializeField] private CardType _cardType;
        [SerializeReference, SubclassSelector] private List<IModifier> _modifiers = new();
        // Explicit runtime grant binding; never authored as an instance id in an asset.
        [NonSerialized] public int? BoundCardId;

        public override bool ValidateConfiguration()
        {
            if (!base.ValidateConfiguration() || _modifiers == null || _modifiers.Count == 0 ||
                !Enum.IsDefined(typeof(ScopeKind), _scope) ||
                (_scope == ScopeKind.SpecificCardInstance && (!BoundCardId.HasValue || BoundCardId.Value <= 0))) return false;
            try
            {
                foreach (var modifier in _modifiers)
                {
                    if (modifier is not StatModifier stat) return false;
                    stat.Validate();
                }
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
        {
            if (sourceContext.SourceId <= 0 || !ValidateConfiguration()) return null;
            CardModifierScope scope;
            switch (_scope)
            {
                case ScopeKind.CarrierPlayer: scope = CardModifierScope.ForPlayer(sourceContext.CarrierPlayerId); break;
                case ScopeKind.CarrierCardType: scope = CardModifierScope.ForCardType(sourceContext.CarrierPlayerId, _cardType); break;
                case ScopeKind.SpecificCardInstance:
                    if (!BoundCardId.HasValue || BoundCardId.Value <= 0) return null;
                    scope = CardModifierScope.ForCard(sourceContext.CarrierPlayerId, BoundCardId.Value); break;
                default: return null;
            }
            return new AddModifierAction(RunManager.Instance?.BuffManager, sourceContext, scope, _modifiers);
        }

        public override IEffect Clone()
        {
            var copy = (AddModifierPayload)base.Clone();
            copy._modifiers = new List<IModifier>(_modifiers.Count);
            foreach (var modifier in _modifiers) copy._modifiers.Add(modifier?.Clone());
            return copy;
        }
        internal bool HasSameBinding(AddModifierPayload other) => _scope == other._scope &&
            _cardType == other._cardType && BoundCardId == other.BoundCardId;
    }
}
