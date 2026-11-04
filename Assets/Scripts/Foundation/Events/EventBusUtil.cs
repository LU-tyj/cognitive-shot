using System;
using System.Collections.Generic;

namespace Utils.EventBus
{
    /// <summary>Tracks buses when first used, including event types loaded after AOT startup.</summary>
    public static class EventBusUtil
    {
        private static readonly HashSet<Action> Clearers = new();
        internal static void Register(Action clear) => Clearers.Add(clear);
        public static void ClearAllBuses()
        {
            foreach (var clear in new List<Action>(Clearers)) clear();
        }
    }
}
