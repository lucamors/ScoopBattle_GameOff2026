using System.Collections.Generic;
using System.Globalization;
using System.Text;

using ScoopBattle.Core;
using ScoopBattle.Flow;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// The recipe book: every flavor of the game on the left page (tiles in the tier color, by tier then price),
    /// the chosen flavor on the right page: name, tier, family, price, description and a table with its stats
    /// at each level (Like, lick interval, statuses, sell value). Hovering a row of the table explains that stat
    /// in a tooltip next to it.
    /// </summary>
    public class RecipeBookPanel : MenuPanel
    {
        [Header("Left page")]
        [SerializeField] RectTransform grid;
        [Tooltip("Inactive template, copied for each flavor")]
        [SerializeField] RecipeTile tileTemplate;
        [SerializeField] int columns = 5;
        [SerializeField] int rows = 4;
        [Tooltip("Distance between two tiles")]
        [SerializeField] Vector2 step = new Vector2(26f, 26f);
        [Tooltip("Tile of each tier (index 0 = tier 1)")]
        [SerializeField] Sprite[] tierTiles;
        [Tooltip("Corners around the chosen tile")]
        [SerializeField] RectTransform selectFrame;
        [SerializeField] TMP_Text countLabel;
        [SerializeField] string countFormat = "{0} flavors - pick one";
        [SerializeField] Button previousPage;
        [SerializeField] Button nextPage;
        [SerializeField] TMP_Text pageLabel;

        [Header("Right page")]
        [SerializeField] Image scoopImage;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] TMP_Text tierLabel;
        [SerializeField] Image familyIcon;
        [SerializeField] TMP_Text familyLabel;
        [SerializeField] TMP_Text priceLabel;
        [SerializeField] TMP_Text descriptionLabel;
        [Tooltip("Level column headers (LV1, LV2, LV3): extra ones are hidden")]
        [SerializeField] TMP_Text[] levelHeaders;
        [Tooltip("Inactive template, copied for each stat")]
        [SerializeField] RecipeRow rowTemplate;
        [SerializeField] float rowStep = 9f;

        [Header("Stat tooltip (hover a row)")]
        [SerializeField] RectTransform tooltip;
        [SerializeField] TMP_Text tooltipText;
        [Tooltip("Pixels of frame around the tooltip text")]
        [SerializeField] Vector2 tooltipPadding = new Vector2(4f, 3f);
        [Tooltip("Lowest pixel of the page (from the top of the book): the tooltip goes above the row when it would pass it")]
        [SerializeField] float pageBottom = 157f;
        [TextArea][SerializeField] string likeHelp = "Points the judge gives for each lick. Grows a lot with the level.";
        [TextArea][SerializeField] string cooldownHelp = "Seconds between two licks of this scoop. Lower is faster.";
        [TextArea][SerializeField] string sellHelp = "Coins you get back when you sell this scoop at the register.";

        [Header("Icons and names")]
        [SerializeField] ScoopFamilyCatalog families;
        [SerializeField] ScoopTierCatalog tiers;
        [SerializeField] StatusIconCatalog statusCatalog;
        [SerializeField] Sprite fallbackScoop;
        [SerializeField] Sprite likeIcon;
        [SerializeField] Sprite cooldownIcon;
        [SerializeField] Sprite sellIcon;
        [SerializeField] string likeName = "Like";
        [SerializeField] string cooldownName = "Lick every";
        [SerializeField] string sellName = "Sells for";

        static string lastId;   // the book opens on the last flavor read

        readonly List<ScoopData> flavors = new List<ScoopData>();
        readonly List<RecipeTile> tiles = new List<RecipeTile>();
        readonly List<RecipeRow> rowViews = new List<RecipeRow>();
        readonly List<string> rowHelp = new List<string>();
        readonly StringBuilder sb = new StringBuilder(256);
        ShopConfig shop;
        BattleConfig battle;
        int page;
        int selected = -1;
        Vector2 rowHome;

        int PerPage => Mathf.Max(1, columns * rows);
        int PageCount => Mathf.Max(1, (flavors.Count + PerPage - 1) / PerPage);

        protected override void Awake()
        {
            base.Awake();
            tileTemplate.gameObject.SetActive(false);
            rowTemplate.gameObject.SetActive(false);
            rowHome = ((RectTransform)rowTemplate.transform).anchoredPosition;
            if (previousPage != null) previousPage.onClick.AddListener(() => ShowPage(page - 1));
            if (nextPage != null) nextPage.onClick.AddListener(() => ShowPage(page + 1));
            if (tooltip != null) tooltip.gameObject.SetActive(false);
        }

        protected override void OnClosing() => HideTooltip();

        protected override void OnOpening()
        {
            LoadFlavors();
            int index = Mathf.Max(0, flavors.FindIndex(f => f.id == lastId));
            page = index / PerPage;
            Select(index);
        }

        void LoadFlavors()
        {
            var settings = GameSession.Instance.Settings;
            shop = settings != null ? settings.shopConfig : null;
            battle = settings != null ? settings.battleConfig : null;
            flavors.Clear();
            if (settings != null && settings.scoopDatabase != null)
                foreach (var s in settings.scoopDatabase.scoops)
                    if (s != null) flavors.Add(s);
            flavors.Sort((a, b) =>
            {
                int c = a.tier.CompareTo(b.tier);
                if (c == 0) c = a.cost.CompareTo(b.cost);
                return c != 0 ? c : string.CompareOrdinal(a.displayName, b.displayName);
            });
            if (countLabel != null) countLabel.text = string.Format(CultureInfo.InvariantCulture, countFormat, flavors.Count);
        }

        // ---------- Left page ----------

        void ShowPage(int index)
        {
            page = Mathf.Clamp(index, 0, PageCount - 1);
            int first = page * PerPage;
            int count = Mathf.Min(PerPage, flavors.Count - first);
            while (tiles.Count < count)
            {
                var tile = Instantiate(tileTemplate, grid);
                tile.gameObject.SetActive(true);
                tiles.Add(tile);
            }
            var home = ((RectTransform)tileTemplate.transform).anchoredPosition;
            for (int i = 0; i < tiles.Count; i++)
            {
                bool used = i < count;
                tiles[i].gameObject.SetActive(used);
                if (!used) continue;
                ScoopData data = flavors[first + i];
                var rt = (RectTransform)tiles[i].transform;
                rt.anchoredPosition = home + new Vector2((i % columns) * step.x, -(i / columns) * step.y);
                tiles[i].Bind(first + i, TileFor(data.tier), SpriteOf(data), TintOf(data), t => Select(t.Index));
            }

            bool paged = PageCount > 1;
            if (previousPage != null) previousPage.gameObject.SetActive(paged && page > 0);
            if (nextPage != null) nextPage.gameObject.SetActive(paged && page < PageCount - 1);
            if (pageLabel != null)
            {
                pageLabel.gameObject.SetActive(paged);
                pageLabel.text = $"{page + 1}/{PageCount}";
            }
            PlaceSelectFrame();
        }

        void PlaceSelectFrame()
        {
            if (selectFrame == null) return;
            int slot = selected - page * PerPage;
            bool visible = slot >= 0 && slot < PerPage && slot < tiles.Count && tiles[slot].gameObject.activeSelf;
            selectFrame.gameObject.SetActive(visible);
            if (visible)
            {
                selectFrame.SetAsLastSibling();
                selectFrame.anchoredPosition = ((RectTransform)tiles[slot].transform).anchoredPosition;
            }
        }

        Sprite TileFor(int tier) =>
            tierTiles != null && tierTiles.Length > 0 ? tierTiles[Mathf.Clamp(tier - 1, 0, tierTiles.Length - 1)] : null;

        Sprite SpriteOf(ScoopData data) => data.sprite != null ? data.sprite : fallbackScoop;
        static Color TintOf(ScoopData data) => data.sprite != null ? Color.white : data.color;

        // ---------- Right page ----------

        void Select(int index)
        {
            if (flavors.Count == 0)
            {
                selected = -1;
                ShowPage(0);
                return;
            }
            selected = Mathf.Clamp(index, 0, flavors.Count - 1);
            ScoopData data = flavors[selected];
            lastId = data.id;
            if (selected / PerPage != page || tiles.Count == 0) ShowPage(selected / PerPage);
            else PlaceSelectFrame();

            scoopImage.sprite = SpriteOf(data);
            scoopImage.color = TintOf(data);
            nameLabel.text = data.displayName;
            if (tierLabel != null)
            {
                tierLabel.text = (shop != null ? shop.TierName(data.tier) : "Tier " + data.tier).ToUpperInvariant();
                if (tiers != null) tierLabel.color = tiers.TextColor(data.tier, tierLabel.color);
            }
            if (familyIcon != null)
            {
                Sprite icon = families != null ? families.IconFor(data.family) : null;
                familyIcon.sprite = icon;
                familyIcon.enabled = icon != null;
            }
            if (familyLabel != null) familyLabel.text = data.family.ToString();
            if (priceLabel != null) priceLabel.text = data.cost.ToString(CultureInfo.InvariantCulture);
            if (descriptionLabel != null)
            {
                string effects = EffectText.Describe(data, 1, battle);
                descriptionLabel.text = string.IsNullOrEmpty(effects) ? data.description
                    : string.IsNullOrEmpty(data.description) ? effects : effects + "\n" + data.description;
            }

            FillTable(data);
        }

        void FillTable(ScoopData data)
        {
            HideTooltip();
            int levels = shop != null ? Mathf.Max(1, shop.MaxLevel) : 3;
            for (int i = 0; levelHeaders != null && i < levelHeaders.Length; i++)
            {
                levelHeaders[i].gameObject.SetActive(i < levels);
                levelHeaders[i].text = "LV" + (i + 1);
            }

            int row = 0;
            AddRow(row++, likeIcon, likeName, likeHelp, levels,
                   lv => (shop != null ? shop.LikeAt(data, lv) : data.like * lv).ToString(CultureInfo.InvariantCulture));
            string every = data.cooldown.ToString("0.#", CultureInfo.InvariantCulture) + "s";
            AddRow(row++, cooldownIcon, cooldownName, cooldownHelp, levels, lv => every);
            foreach (var s in data.onLickStatuses)
            {
                var status = s;
                AddRow(row++, statusCatalog != null ? statusCatalog.IconFor(status.status) : null, NameOf(status.status), StatusHelp(status.status), levels,
                       lv => StatusText.EffectiveAmount(status.status, status.amount, lv, battle).ToString(CultureInfo.InvariantCulture));
            }
            int perLevel = shop != null ? shop.sellValuePerLevel : 1;
            AddRow(row++, sellIcon, sellName, sellHelp, levels, lv => (perLevel * lv).ToString(CultureInfo.InvariantCulture));
            for (int i = row; i < rowViews.Count; i++) rowViews[i].gameObject.SetActive(false);
        }

        // what a status does, its name in its color
        string StatusHelp(StatusType status)
        {
            string rule = StatusText.Rule(statusCatalog, status, battle);
            Color c = statusCatalog != null ? statusCatalog.ColorFor(status) : Color.black;
            sb.Clear().Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append("><b>")
              .Append(NameOf(status)).Append("</b></color>: ").Append(rule);
            return sb.ToString();
        }

        // ---------- Stat tooltip ----------

        void OnRowHovered(RecipeRow row, bool entered)
        {
            int index = rowViews.IndexOf(row);
            if (!entered || index < 0 || index >= rowHelp.Count || string.IsNullOrEmpty(rowHelp[index]))
            {
                HideTooltip();
                return;
            }
            if (tooltip == null || tooltipText == null) return;

            tooltipText.text = rowHelp[index];
            tooltip.gameObject.SetActive(true);
            float textWidth = tooltip.sizeDelta.x - tooltipPadding.x * 2f;
            float height = Mathf.Ceil(tooltipText.GetPreferredValues(rowHelp[index], textWidth, 0f).y + tooltipPadding.y * 2f);
            tooltip.sizeDelta = new Vector2(tooltip.sizeDelta.x, height);

            // under the row, or above it when it would leave the page (same parent as the rows, top-left pivot)
            var rt = (RectTransform)row.transform;
            float top = -rt.anchoredPosition.y;
            float y = top + rt.sizeDelta.y + 1f;
            if (y + height > pageBottom) y = top - 1f - height;
            tooltip.anchoredPosition = new Vector2(rt.anchoredPosition.x, -y);
            tooltip.SetAsLastSibling();
        }

        void HideTooltip()
        {
            if (tooltip != null) tooltip.gameObject.SetActive(false);
        }

        string NameOf(StatusType status) => statusCatalog != null ? statusCatalog.NameFor(status) : status.ToString();

        void AddRow(int index, Sprite icon, string label, string help, int levels, System.Func<int, string> value)
        {
            while (rowViews.Count <= index)
            {
                var view = Instantiate(rowTemplate, rowTemplate.transform.parent);
                view.Hovered += OnRowHovered;
                rowViews.Add(view);
            }
            while (rowHelp.Count <= index) rowHelp.Add(null);
            rowHelp[index] = help;
            var r = rowViews[index];
            r.gameObject.SetActive(true);
            ((RectTransform)r.transform).anchoredPosition = rowHome + Vector2.down * (index * rowStep);
            if (r.icon != null)
            {
                r.icon.sprite = icon;
                r.icon.enabled = icon != null;
            }
            r.nameLabel.text = label;
            for (int i = 0; i < r.values.Length; i++)
            {
                bool used = i < levels;
                r.values[i].gameObject.SetActive(used);
                if (used) r.values[i].text = value(i + 1);
            }
        }
    }
}
