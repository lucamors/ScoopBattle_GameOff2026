namespace ScoopBattle.Online
{
    /// <summary>Supabase connection settings. The publishable key is meant to ship in the client (access is enforced by RLS).
    /// NEVER put the secret / service_role key here.</summary>
    /// <example>
    /// <code>
    /// if (OnlineConfig.Enabled) StartCoroutine(UploadRoutine(row));   // nothing leaves the machine in offline mode
    /// </code>
    /// </example>
    public static class OnlineConfig
    {
        /// <summary>
        /// Online features on (auth, snapshot upload, opponent fetch). Off in offline mode: opponents come from the
        /// local OpponentDatabase bots and nothing is sent to the server.
        /// </summary>
        public static bool Enabled => !IsOffline;

        /// <summary>
        /// Offline mode for free testing: the editor menu toggle (ScoopBattle / Online / Offline Mode, saved per machine)
        /// or the <c>-offline</c> command line argument in a desktop build.
        /// </summary>
        public static bool IsOffline
        {
            get
            {
#if SCOOP_FORCE_OFFLINE
                return true;   // temporary builds: Player Settings > Scripting Define Symbols
#endif
#if UNITY_EDITOR
                if (UnityEditor.EditorPrefs.GetBool(OfflineEditorPrefKey, false)) return true;
#endif
                return OfflineArgument;
            }
        }

        public const string OfflineEditorPrefKey = "ScoopBattle.OfflineMode";
        public const string OfflineCommandLineArg = "-offline";

        static bool? offlineArgument;
        static bool OfflineArgument
        {
            get
            {
                if (!offlineArgument.HasValue)
                {
                    offlineArgument = false;
                    foreach (var arg in System.Environment.GetCommandLineArgs())
                        if (string.Equals(arg, OfflineCommandLineArg, System.StringComparison.OrdinalIgnoreCase)) offlineArgument = true;
                }
                return offlineArgument.Value;
            }
        }

        public const string Url = "https://mqwjzkhxcczvdkpdzoft.supabase.co";
        public const string PublishableKey = "sb_publishable_dNXW9OvNgtTYGDxw4kdsbw_kL5ikJtM";

        /// <summary>Players only meet snapshots with the same value. Bump it when a balance/flavor change
        /// makes old teams unfair (the pool restarts empty and bot teams fill in).</summary>
        public const string DataVersion = "3";
    }
}
