using ScoopBattle.Online;

using UnityEditor;

using UnityEngine;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// ScoopBattle / Online / Offline Mode: a checkbox for free testing in the editor. While it is on, nothing is sent to
    /// Supabase (no auth, no snapshot upload, no opponent fetch) and the opponents are the local bots.
    /// Saved per machine (EditorPrefs), so it never ends up in a build. Builds use the -offline argument instead.
    /// </summary>
    public static class OfflineModeMenu
    {
        const string MenuPath = "ScoopBattle/Online/Offline Mode (testing)";

        [MenuItem(MenuPath, priority = 0)]
        static void Toggle()
        {
            bool offline = !EditorPrefs.GetBool(OnlineConfig.OfflineEditorPrefKey, false);
            EditorPrefs.SetBool(OnlineConfig.OfflineEditorPrefKey, offline);
            Debug.Log(offline
                ? "[Online] Offline mode ON: no auth, no snapshot upload, opponents from the local bots."
                : "[Online] Offline mode OFF: the game talks to Supabase again.");
        }

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, EditorPrefs.GetBool(OnlineConfig.OfflineEditorPrefKey, false));
            return true;   // also during Play: the flag is read on every call, so uploads stop at once
        }
    }
}
