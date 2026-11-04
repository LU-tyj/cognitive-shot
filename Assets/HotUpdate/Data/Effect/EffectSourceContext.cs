using Utils.EventBus;

namespace Data.Effect
{
    /// <summary>SourceId identifies a Buff instance only; binding and trigger snapshots have separate identities.</summary>
    public readonly struct EffectSourceContext
    {
        public long SourceId { get; }
        public int OwnerPlayerId { get; }
        public int CarrierPlayerId { get; }
        public int EffectIndex { get; }
        public int? BoundCoreId { get; }
        public IEvent TriggerEvent { get; }
        public int? TriggerNodeId => TriggerEvent is NodeDestroyedEvent death ? death.NodeId : (int?)null;
        public EffectSourceContext(long sourceId, int ownerPlayerId, int carrierPlayerId, int effectIndex,
            int? boundCoreId = null, IEvent triggerEvent = null)
        {
            SourceId = sourceId; OwnerPlayerId = ownerPlayerId; CarrierPlayerId = carrierPlayerId;
            EffectIndex = effectIndex; BoundCoreId = boundCoreId; TriggerEvent = triggerEvent;
        }
    }
}
