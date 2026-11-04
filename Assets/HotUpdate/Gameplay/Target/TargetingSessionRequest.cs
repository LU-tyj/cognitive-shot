using UnityEngine;

namespace Gameplay.Target
{
    public sealed class TargetingSessionRequest
    {
        public ITargetSource Source;
        public TargetingReason Reason;
        public bool HasCost;
        public Transform ArrowOrigin;
    }
}
