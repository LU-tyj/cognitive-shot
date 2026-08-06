using System.Collections.Generic;

namespace Gameplay.BattleField
{
    public enum OverlayType
    {
        Ephemeral,
        Persistent,
        Destroyed
    }

    public enum InfoState
    {
        UnDetected,
        Detected
    }

    

    public struct CoreInfo
    {
        public int OwnerPlayerId;
        public int CoreId;
        public bool IsReal;
    }

    public class ScanAreaData
    {
        public int ScanGroupId;
        public OverlayType Type;
        public int CoreCount;
        public HashSet<int> CoveredNodeIds;
    }
}
