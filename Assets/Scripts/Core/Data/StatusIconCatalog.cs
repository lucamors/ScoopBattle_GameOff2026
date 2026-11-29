using System;
using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    /// <summary>
    /// Identity of each <see cref="StatusType"/> as a keyword, shared by every view that shows statuses
    /// (scoop badges, detail card, keyword tooltip, battle pills): icon, display name, color, curve glyph and rule.
    /// Keyed explicitly so reordering the enum never breaks the mapping; missing statuses are added in the Inspector.
    /// </summary>
    /// <example>
    /// <code>
    /// Sprite icon = catalog.IconFor(StatusType.Freeze);   // null if not assigned
    /// string name = catalog.NameFor(StatusType.Freeze);   // "Freeze" when the display name is empty
    /// Color color = catalog.ColorFor(StatusType.Freeze);  // keyword color (white if not set)
    /// </code>
    /// </example>
    [CreateAssetMenu(menuName = "ScoopBattle/Status Icon Catalog", fileName = "StatusIconCatalog")]
    public class StatusIconCatalog : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public StatusType status;
            [Tooltip("9x9 UI icon (UI_Icons_*)")]
            public Sprite icon;
            [Tooltip("Name shown to the player. Empty = the enum name")]
            public string displayName;
            [Tooltip("Keyword color (name in the tooltip, curve, floating numbers). Readable on dark panels.")]
            public Color color;
            [Tooltip("11x7 glyph showing how the status behaves over time (UI_StatusCurve_*)")]
            public Sprite curve;
            [Tooltip("One-line rule. Tokens filled from the Battle Config: {every} {voracityDecay} {tastinessGrowth} " +
                     "{freezeThreshold} {freezeDuration} {refreshedMultiplier} {refreshedDuration} " +
                     "{astringencyMultiplier} {sourStatusMultiplier}")]
            [TextArea(2, 4)] public string rule;
        }

        [SerializeField] List<Entry> entries = new List<Entry>();

        /// <summary>The icon of the status, or null when none is assigned.</summary>
        public Sprite IconFor(StatusType status) => TryGet(status, out var e) ? e.icon : null;

        /// <summary>The curve glyph of the status, or null when none is assigned.</summary>
        public Sprite CurveFor(StatusType status) => TryGet(status, out var e) ? e.curve : null;

        /// <summary>The display name, falling back to the enum name.</summary>
        public string NameFor(StatusType status) =>
            TryGet(status, out var e) && !string.IsNullOrEmpty(e.displayName) ? e.displayName : status.ToString();

        /// <summary>The keyword color, white when not set.</summary>
        public Color ColorFor(StatusType status) =>
            TryGet(status, out var e) && e.color.a > 0f ? e.color : Color.white;

        /// <summary>The raw rule text with its {tokens} (see StatusText in the game layer to fill them).</summary>
        public string RuleFor(StatusType status) => TryGet(status, out var e) ? e.rule : string.Empty;

        public bool TryGet(StatusType status, out Entry entry)
        {
            foreach (var e in entries)
            {
                if (e.status != status) continue;
                entry = e;
                return true;
            }
            entry = default;
            return false;
        }

        // keep exactly one entry per status: add the missing ones
        void OnValidate()
        {
            foreach (StatusType status in Enum.GetValues(typeof(StatusType)))
            {
                bool found = false;
                foreach (var e in entries)
                    if (e.status == status) { found = true; break; }
                if (!found) entries.Add(new Entry { status = status, color = Color.white });
            }
        }
    }
}
