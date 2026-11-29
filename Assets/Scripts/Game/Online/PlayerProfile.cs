using System.Text;

using UnityEngine;

namespace ScoopBattle.Online
{
    /// <summary>Name shown to other players. Defaults to "Player" + 7 random digits, editable on the title screen
    /// (pencil next to the name) and in Settings, kept in PlayerPrefs.
    /// Allowed: ASCII letters, digits, space, '_' and '-', max 16 chars (same rule as the server check).</summary>
    public static class PlayerProfile
    {
        public const int MaxNameLength = 16;
        const string NameKey = "profile.name";

        public static string DisplayName
        {
            get
            {
                string name = Sanitize(PlayerPrefs.GetString(NameKey, ""));
                if (name.Length == 0)
                {
                    name = "Player" + Random.Range(0, 10000000).ToString("D7");
                    Save(name);
                }
                return name;
            }
            set
            {
                string name = Sanitize(value);
                if (name.Length > 0) Save(name);   // NOTE: empty input keeps the previous name
            }
        }

        public static bool IsAllowed(char c) =>
            (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == ' ' || c == '_' || c == '-';

        /// <summary>Drops disallowed chars, collapses repeated spaces, trims, cuts to MaxNameLength.</summary>
        public static string Sanitize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (!IsAllowed(c)) continue;
                if (c == ' ' && (sb.Length == 0 || sb[sb.Length - 1] == ' ')) continue;
                sb.Append(c);
            }
            string name = sb.ToString();
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            return name.Trim();
        }

        /// <summary>The name was changed (from the title screen or the settings).</summary>
        public static event System.Action Changed;

        static void Save(string name)
        {
            bool changed = PlayerPrefs.GetString(NameKey, "") != name;
            PlayerPrefs.SetString(NameKey, name);
            PlayerPrefs.Save();
            if (changed) Changed?.Invoke();
        }
    }
}
