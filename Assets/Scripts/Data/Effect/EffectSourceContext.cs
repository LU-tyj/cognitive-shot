namespace Data.Effect
{
    /// <summary>SourceId > 0 exclusively identifies a Buff instance; direct card effects use 0.</summary>
    public readonly struct EffectSourceContext
    {
        public long SourceId { get; }
        public int OwnerPlayerId { get; }
        public int CarrierPlayerId { get; }
        public int EffectIndex { get; }
        public EffectSourceContext(long sourceId, int ownerPlayerId, int carrierPlayerId, int effectIndex)
        { SourceId = sourceId; OwnerPlayerId = ownerPlayerId; CarrierPlayerId = carrierPlayerId; EffectIndex = effectIndex; }
    }
}
