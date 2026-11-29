using System;
using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    /// <summary>
    /// Look of each flavor tier (rarity), the same everywhere so the player learns it:
    /// the info card frame, the colored tray of the shop cases, the small icon and the colors of the odds panel.
    /// Tier names come from <see cref="ShopConfig.TierName"/>; this asset only holds the presentation.
    /// </summary>
    /// <example>
    /// <code>
    /// if (catalog.TryGet(scoopData.tier, out var look)) trayImage.sprite = look.tray;
    /// Color text = catalog.TextColor(scoopData.tier, Color.black);
    /// </code>
    /// </example>
    [CreateAssetMenu(menuName = "ScoopBattle/Scoop Tier Catalog", fileName = "ScoopTierCatalog")]
    public class ScoopTierCatalog : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("Tier number, as in ScoopData.tier (1 = first)")]
            public int tier;
            [Tooltip("Info card frame (UI_ScoopCardTier_*), same size as UI_ScoopCard")]
            public Sprite card;
            [Tooltip("Tray drawn over the shop case art (SH_TierTray_*), same size as the case")]
            public Sprite tray;
            [Tooltip("9x9 icon (UI_TierIcon_*)")]
            public Sprite icon;
            [Tooltip("Fill color (e.g. the slice of the odds bar)")]
            public Color color;
            [Tooltip("Readable dark shade for the tier name on light backgrounds")]
            public Color textColor;
        }

        [SerializeField] List<Entry> entries = new List<Entry>();

        /// <summary>The look of a tier; false when the tier has no entry.</summary>
        public bool TryGet(int tier, out Entry entry)
        {
            foreach (var e in entries)
            {
                if (e.tier != tier) continue;
                entry = e;
                return true;
            }
            entry = default;
            return false;
        }

        /// <summary>The text color of a tier, or <paramref name="fallback"/> when the tier has no entry.</summary>
        public Color TextColor(int tier, Color fallback) => TryGet(tier, out var e) ? e.textColor : fallback;
    }
}
