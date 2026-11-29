using ScoopBattle.Core;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// "Shop odds" panel (UI_OddsCard, 74x94): the chance that each shop case rolls each tier today,
    /// as a bar split in the tier colors plus one row per tier (icon, name, percentage).
    /// A tier the shop can't roll yet shows the day it unlocks instead of 0%.
    /// It takes the place of the scoop info card while no scoop is hovered.
    /// </summary>
    /// <example>
    /// <code>
    /// odds.Show(shop, shop.State.Day, shopConfig);   // after every shop change (restock, new day)
    /// </code>
    /// </example>
    public class ShopOddsView : MonoBehaviour
    {
        [System.Serializable]
        public struct Row
        {
            public GameObject root;
            public Image icon;
            public TMP_Text nameLabel;
            public TMP_Text valueLabel;
        }

        [SerializeField] GameObject panel;
        [SerializeField] TMP_Text dayLabel;
        [SerializeField] string dayFormat = "Day {0}";
        [Tooltip("Inside of the bar: the slices are laid out left to right in its rect (whole pixels)")]
        [SerializeField] RectTransform bar;
        [Tooltip("One slice per tier (index 0 = tier 1), plain images tinted with the tier color")]
        [SerializeField] Image[] slices;
        [Tooltip("One row per tier (index 0 = tier 1)")]
        [SerializeField] Row[] rows;
        [SerializeField] ScoopTierCatalog tiers;
        [Tooltip("Text color of a tier the shop can't roll today")]
        [SerializeField] Color lockedColor = new Color32(0xcf, 0x7b, 0x4e, 0xff);
        [Tooltip("Shown instead of the percentage when a tier unlocks on a later day ({0} = day)")]
        [SerializeField] string unlocksFormat = "Day {0}";
        [Tooltip("Font size of the unlock day (smaller than the percentages, so it never touches a long tier name)")]
        [SerializeField] float unlocksFontSize = 3f;

        [Header("Placement")]
        [Tooltip("Optional: the panel hides while this card shows a scoop, and comes back when it hides")]
        [SerializeField] ScoopDetailView detailCard;

        float[] odds;
        float[] valueFontSizes;
        readonly int[] percents = new int[8];
        readonly int[] widths = new int[8];

        void Awake()
        {
            valueFontSizes = new float[rows.Length];
            for (int i = 0; i < rows.Length; i++)
                valueFontSizes[i] = rows[i].valueLabel != null ? rows[i].valueLabel.fontSize : unlocksFontSize;
            if (detailCard != null) detailCard.VisibilityChanged += OnCardVisibility;
        }

        void Start()
        {
            if (detailCard != null) SetVisible(!detailCard.IsShowingScoop);
        }

        void OnDestroy()
        {
            if (detailCard != null) detailCard.VisibilityChanged -= OnCardVisibility;
        }

        void OnCardVisibility(bool cardShown) => SetVisible(!cardShown);

        public void SetVisible(bool visible) => panel.SetActive(visible);

        /// <summary>Shows the odds of <paramref name="day"/> as the shop really rolls them.</summary>
        public void Show(ShopService shop, int day, ShopConfig config)
        {
            int count = Mathf.Min(config.TierCount, percents.Length);
            if (odds == null || odds.Length != config.TierCount) odds = new float[config.TierCount];
            shop.GetTierOdds(day, odds);

            if (dayLabel != null) dayLabel.text = string.Format(dayFormat, day);
            Split(odds, count, 100, percents, false);

            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                bool used = i < count;
                if (row.root != null) row.root.SetActive(used);
                if (!used) continue;

                int tier = i + 1;
                ScoopTierCatalog.Entry look = default;
                bool known = tiers != null && tiers.TryGet(tier, out look);
                bool rolls = odds[i] > 0f;
                if (row.icon != null)
                {
                    row.icon.sprite = known ? look.icon : null;
                    row.icon.enabled = row.icon.sprite != null;
                    row.icon.color = rolls ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                }
                Color text = !rolls ? lockedColor : known ? look.textColor : Color.black;
                row.nameLabel.text = config.TierName(tier);
                row.nameLabel.color = text;
                row.valueLabel.color = text;
                if (rolls)
                {
                    row.valueLabel.text = percents[i] + "%";
                    row.valueLabel.fontSize = valueFontSizes[i];
                }
                else
                {
                    int unlock = shop.FirstDayWithTier(tier, day + 1);
                    row.valueLabel.text = unlock > 0 ? string.Format(unlocksFormat, unlock) : "-";
                    row.valueLabel.fontSize = unlocksFontSize;
                }
            }
            LayoutBar(count, tiers);
        }

        // slices side by side in the bar, in whole pixels; every tier that can roll gets at least 1 pixel
        void LayoutBar(int count, ScoopTierCatalog catalog)
        {
            if (bar == null || slices == null) return;
            int total = Mathf.RoundToInt(bar.rect.width);
            Split(odds, count, total, widths, true);
            float height = bar.rect.height;
            int x = 0;
            for (int i = 0; i < slices.Length; i++)
            {
                var slice = slices[i];
                if (slice == null) continue;
                int w = i < count ? widths[i] : 0;
                slice.gameObject.SetActive(w > 0);
                if (w <= 0) continue;
                var rt = slice.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(x, 0f);
                rt.sizeDelta = new Vector2(w, height);
                slice.color = catalog != null && catalog.TryGet(i + 1, out var look) ? look.color : Color.white;
                x += w;
            }
        }

        // largest remainder: integer parts of 'total' that add up exactly to it
        static void Split(float[] shares, int count, int total, int[] into, bool atLeastOne)
        {
            int used = 0;
            for (int i = 0; i < count; i++)
            {
                into[i] = Mathf.FloorToInt(shares[i] * total);
                if (atLeastOne && shares[i] > 0f && into[i] == 0) into[i] = 1;
                used += into[i];
            }
            while (used < total)
            {
                int best = -1;
                float bestRest = -1f;
                for (int i = 0; i < count; i++)
                {
                    if (shares[i] <= 0f) continue;
                    float rest = shares[i] * total - into[i];
                    if (rest > bestRest) { bestRest = rest; best = i; }
                }
                if (best < 0) break;
                into[best]++;
                used++;
            }
            while (used > total)   // the 1-pixel minimums overflowed: take from the biggest
            {
                int biggest = 0;
                for (int i = 1; i < count; i++) if (into[i] > into[biggest]) biggest = i;
                into[biggest]--;
                used--;
            }
        }
    }
}
