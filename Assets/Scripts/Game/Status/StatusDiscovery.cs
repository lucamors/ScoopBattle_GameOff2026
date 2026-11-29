using ScoopBattle.Core;

using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Remembers (PlayerPrefs, across runs) which statuses the player has already met, to point at the new ones:
    /// <see cref="Context.Shop"/> = its keyword tooltip was read (the NEW badge disappears),
    /// <see cref="Context.Battle"/> = it already triggered in a battle (the slow-motion intro plays once).
    /// </summary>
    /// <example>
    /// <code>
    /// if (StatusDiscovery.IsNew(StatusType.Freeze, StatusDiscovery.Context.Shop)) badge.SetActive(true);
    /// StatusDiscovery.MarkSeen(StatusType.Freeze, StatusDiscovery.Context.Shop);
    /// </code>
    /// </example>
    public static class StatusDiscovery
    {
        public enum Context { Shop, Battle }

        const string Prefix = "ScoopBattle.StatusSeen.";

        /// <summary>A status was seen for the first time in a context.</summary>
        public static event System.Action Changed;

        static string Key(StatusType status, Context context) => Prefix + context + "." + status;

        public static bool IsNew(StatusType status, Context context) => PlayerPrefs.GetInt(Key(status, context), 0) == 0;

        public static void MarkSeen(StatusType status, Context context)
        {
            if (!IsNew(status, context)) return;
            PlayerPrefs.SetInt(Key(status, context), 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Forgets everything (debug menu): every status is new again.</summary>
        public static void ResetAll()
        {
            foreach (StatusType status in System.Enum.GetValues(typeof(StatusType)))
                foreach (Context context in System.Enum.GetValues(typeof(Context)))
                    PlayerPrefs.DeleteKey(Key(status, context));
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Whether any status of the flavor is still new in the context.</summary>
        public static bool HasNew(ScoopData data, Context context)
        {
            if (data == null) return false;
            foreach (var s in data.onLickStatuses)
                if (s.amount > 0 && IsNew(s.status, context)) return true;
            return false;
        }
    }
}
