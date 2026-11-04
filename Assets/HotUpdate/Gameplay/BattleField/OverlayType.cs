using System;
using System.Collections.Generic;
using Gameplay.Target;

namespace Gameplay.Data
{
    public enum OverlayType
    {
        Ephemeral,
        Persistent
    }

    public enum InfoState
    {
        UnDetected,
        Detected
    }

    

    public struct CoreInfo : ITarget
    {
        public int OwnerPlayerId;
        public int CoreId;
        public bool IsReal;
        public global::Data.Card.CardSuit Color;

        public int EntityId => CoreId;
    }

    public class ScanAreaData
    {
        public int ScanGroupId;
        public OverlayType Type;
        public int CoreCount;
        public bool PresenceOnly;
        public HashSet<int> CoveredNodeIds;
    }
}
