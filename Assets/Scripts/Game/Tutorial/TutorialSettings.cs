using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Whether the guided tutorial plays in the next game. On at the first launch; turned off when the player
    /// finishes or skips it, turned on again from the Settings window (the "Tutorial" box) to replay it.
    /// </summary>
    public static class TutorialSettings
    {
        const string Key = "tutorial.enabled";

        /// <summary>Raised when the flag changes (the Settings box follows it).</summary>
        public static event System.Action Changed;

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Key, 1) != 0;
            set
            {
                if (Enabled == value) return;
                PlayerPrefs.SetInt(Key, value ? 1 : 0);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }
    }
}
