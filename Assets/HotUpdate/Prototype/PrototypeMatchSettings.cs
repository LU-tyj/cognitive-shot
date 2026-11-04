namespace Prototype
{
    /// <summary>
    /// Prototype match settings. Static so they survive scene reloads within a play session
    /// (the setup screen applies them, then reloads the battle scene).
    /// </summary>
    public static class PrototypeMatchSettings
    {
        public const int MinGridSize = 3;
        public const int MaxGridSize = 9;

        /// <summary>Battlefield side length (N x N cells).</summary>
        public static int GridSize = 5;

        /// <summary>Cores per side at battle start.</summary>
        public static int CoresPerSide = 3;

        /// <summary>True while the setup screen should be shown and battle start is deferred.</summary>
        public static bool SetupPending;

        public static int MaxCoresPerSide => GridSize * GridSize / 2;
    }
}
