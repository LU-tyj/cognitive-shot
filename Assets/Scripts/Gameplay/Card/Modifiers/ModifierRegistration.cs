namespace Gameplay.Card.Modifiers
{
    public sealed class ModifierRegistration
    {
        private readonly StatModifier _modifier;
        public long ModifierId { get; }
        public long SourceId { get; }
        public int OwnerPlayerId => Scope.PlayerId;
        public CardModifierScope Scope { get; }
        public IModifier Modifier => _modifier.Clone();
        internal StatModifier Rule => _modifier;
        public (long SourceId, int EffectIndex, int ModifierIndex) RegistrationKey { get; }
        public long Sequence { get; }
        internal ModifierRegistration(long id, long sourceId, CardModifierScope scope, StatModifier modifier,
            (long, int, int) key, long sequence)
        { ModifierId = id; SourceId = sourceId; Scope = scope; _modifier = modifier; RegistrationKey = key; Sequence = sequence; }
    }
}
