using System;
using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    /// <summary>
    /// Presentation data shared by every flavor of a family (today: the icon).
    /// One entry per <see cref="ScoopFamily"/>, keyed explicitly so reordering the enum never breaks the mapping.
    /// Missing families are added automatically in the Inspector, so you only have to drag the sprites in.
    /// </summary>
    /// <example>
    /// <code>
    /// Sprite icon = catalog.IconFor(scoopData.family); // null if not assigned
    /// </code>
    /// </example>
    [CreateAssetMenu(menuName = "ScoopBattle/Scoop Family Catalog", fileName = "ScoopFamilyCatalog")]
    public class ScoopFamilyCatalog : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public ScoopFamily family;
            [Tooltip("9x9 UI icon (UI_Icons_family_*)")]
            public Sprite icon;
        }

        [SerializeField] List<Entry> entries = new List<Entry>();

        /// <summary>The icon of the family, or null when none is assigned.</summary>
        public Sprite IconFor(ScoopFamily family)
        {
            foreach (var e in entries)
                if (e.family == family) return e.icon;
            return null;
        }

        // keep exactly one entry per family: add the missing ones, keep the order of the enum
        void OnValidate()
        {
            foreach (ScoopFamily family in Enum.GetValues(typeof(ScoopFamily)))
            {
                bool found = false;
                foreach (var e in entries)
                    if (e.family == family) { found = true; break; }
                if (!found) entries.Add(new Entry { family = family });
            }
        }
    }
}
