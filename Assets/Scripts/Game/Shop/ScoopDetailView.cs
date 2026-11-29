using System.Globalization;

using ScoopBattle.Core;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Info card (UI_ScoopCard, 74x94 pixels at scale 1) built from icons, no scoop picture:
    /// frame and name bands in the color of the flavor tier (UI_ScoopCardTier_*);
    /// name band = flavor name; under it family icon + tier name on the left, 3 level pips on the right
    /// (shop offers are level 1); then a centered Like / Cooldown row, a centered row of status chips (icon + amount),
    /// and the effects grouped by trigger (bold "On ..." line, actions below), centered and shrunk to fit;
    /// footer = level progress on the left, sell value or price on the right.
    /// Either docked in a fixed spot (showing an empty state when nothing is hovered)
    /// or floating next to the hovered scoop. Never blocks raycasts.
    /// </summary>
    public class ScoopDetailView : MonoBehaviour
    {
        [System.Serializable]
        public struct IconRow
        {
            public GameObject root;
            public Image icon;
            public TMP_Text label;
        }

        [SerializeField] RectTransform panel;
        [Tooltip("Rebuilt after the content changes (the centered rows with a horizontal layout)")]
        [SerializeField] RectTransform[] layoutRoots;

        [Header("Header")]
        [SerializeField] TMP_Text nameLabel;
        [Tooltip("Icon of the flavor family (above the pips). Hidden when the family has no icon in the catalog.")]
        [SerializeField] Image familyIcon;
        [SerializeField] ScoopFamilyCatalog families;
        [Tooltip("3 pips: filled up to the scoop level (shop offers are level 1)")]
        [SerializeField] Image[] pips;
        [SerializeField] Sprite levelPip;
        [Range(0f, 1f)][SerializeField] float emptyPipAlpha = 0.25f;

        [Header("Tier")]
        [Tooltip("Card frame, name color... of each tier. Empty = the card keeps its own frame and shows no tier.")]
        [SerializeField] ScoopTierCatalog tiers;
        [Tooltip("Image of the card frame (swapped for the tier frame)")]
        [SerializeField] Image frameImage;
        [Tooltip("Tier name (e.g. RARE), in the tier color")]
        [SerializeField] TMP_Text tierLabel;

        [Header("Body")]
        [SerializeField] GameObject statsRow;
        [SerializeField] TMP_Text likeLabel;
        [SerializeField] TMP_Text cooldownLabel;
        [Tooltip("One chip (icon + amount) per status the flavor applies (extra statuses are not shown)")]
        [SerializeField] IconRow[] statusRows;
        [Tooltip("Icon and name of each status (shared with badges, tooltips and battle)")]
        [SerializeField] StatusIconCatalog statusCatalog;
        [Tooltip("Keyword tooltip opened beside the card, explaining the statuses of the shown scoop")]
        [SerializeField] StatusTooltipView statusTooltip;
        [Tooltip("Effects text, centered in its box")]
        [SerializeField] TMP_Text descriptionLabel;
        [Tooltip("Font size of the effects text; long texts that would overflow the box use Description Min Size")]
        [SerializeField] float descriptionSize = 4f;
        [SerializeField] float descriptionMinSize = 3f;
        [Tooltip("Triggers of the effects text (ON VICTORY...), in bold caps")]
        [SerializeField] Color triggerColor = new Color32(0x22, 0x18, 0x28, 0xff);
        [Tooltip("Between two triggers of the effects text (a half-height empty line)")]
        [SerializeField] string effectGroupSeparator = "\n<size=50%>\n</size>";

        [Header("Footer")]
        [SerializeField] GameObject footer;
        [SerializeField] TMP_Text footerLeftLabel;
        [SerializeField] IconRow footerValue;
        [SerializeField] Sprite coinIcon;
        [SerializeField] Sprite sellIcon;
        [Tooltip("Battle: icon of the Like scored so far by the scoop (footer right)")]
        [SerializeField] Sprite scoredIcon;

        [Header("Empty state (no scoop hovered)")]
        [Tooltip("On = the docked card stays visible with the hint below when nothing is hovered. Off = the card is hidden.")]
        [SerializeField] bool showEmptyState = true;
        [SerializeField] string emptyTitle = "Scoop info";
        [TextArea][SerializeField] string emptyHint = "Hover a scoop to see its details";

        [Header("Placement")]
        [Tooltip("Move the card next to the hovered scoop and hide it when nothing is hovered. " +
                 "Off = the card stays where it is placed in the scene and shows the empty state.")]
        [SerializeField] bool followAnchor;
        [SerializeField] float gap = 16f;

        RectTransform area;
        Sprite defaultFrame;
        BattleConfig battleConfig;
        ShopConfig shopConfig;
        readonly Vector3[] corners = new Vector3[4];
        bool lastShown;
        bool notifiedOnce;

        /// <summary>
        /// Raised when the card appears (true) or disappears (false), e.g. the shop odds panel takes its place
        /// while no scoop is hovered: <c>detail.VisibilityChanged += shown => odds.SetVisible(!shown);</c>
        /// </summary>
        public event System.Action<bool> VisibilityChanged;

        /// <summary>Whether a scoop is shown (false while hidden or showing the empty state).</summary>
        public bool IsShowingScoop => lastShown;

        void Awake()
        {
            area = (RectTransform)transform;
            if (frameImage != null) defaultFrame = frameImage.sprite;
            var session = Flow.GameSession.Instance;
            if (session != null && session.Settings != null)
            {
                battleConfig = session.Settings.battleConfig;
                shopConfig = session.Settings.shopConfig;
            }
            Hide();
        }

        void NotifyVisibility(bool shown)
        {
            if (notifiedOnce && shown == lastShown) return;
            notifiedOnce = true;
            lastShown = shown;
            VisibilityChanged?.Invoke(shown);
        }

        public void ShowOffer(ShopOffer offer, int cost, int owned, ShopConfig config, RectTransform anchor)
        {
            System.Array.Clear(bonusBuffer, 0, bonusBuffer.Length);
            Show(offer.Data, offer.Data.like, offer.Data.cooldown, levelPip, 1, 1, anchor);
            footerLeftLabel.text = offer.Frozen ? "Frozen"
                : owned > 0 ? $"Owned {owned}/{config.FuseCountFor(1)}"
                : string.Empty;
            SetFooterValue(coinIcon, cost);
            Rebuild(anchor);
        }

        public void ShowScoop(ScoopInstance scoop, ShopConfig config, int owned, int sellValue, RectTransform anchor)
        {
            for (int i = 0; i < bonusBuffer.Length; i++) bonusBuffer[i] = scoop.Growth((ScoopStat)i);
            Show(scoop.Data, scoop.Like, scoop.Cooldown, levelPip, scoop.Level, scoop.Level, anchor);
            footerLeftLabel.text = scoop.Level >= config.MaxLevel
                ? "MAX"
                : $"{owned}/{config.FuseCountFor(scoop.Level)} to Lv{scoop.Level + 1}";
            SetFooterValue(sellIcon, sellValue);
            Rebuild(anchor);
        }

        /// <summary>Battle: a scoop of a cone, with its licks and the Like it scored so far in the footer.</summary>
        /// <remarks>
        /// With <paramref name="column"/> (e.g. the scoop's cone) the card docks at the bottom of the screen under it,
        /// so it never covers the cones or the judges; otherwise it follows the placement settings.
        /// </remarks>
        public void ShowBattleScoop(BattleScoop scoop, float scored, RectTransform anchor, RectTransform column = null)
        {
            dockColumn = column;
            // Grow brought from the run + Boost and Grow of this battle
            for (int i = 0; i < bonusBuffer.Length; i++) bonusBuffer[i] = scoop.Bonus((ScoopStat)i);
            Show(scoop.Data, scoop.Like, scoop.Cooldown, levelPip, scoop.Level, scoop.Level, anchor);
            footerLeftLabel.text = scoop.Licks == 1 ? "1 lick" : $"{scoop.Licks} licks";
            SetFooterValue(scoredIcon != null ? scoredIcon : coinIcon, Mathf.FloorToInt(scored));
            Rebuild(anchor);
        }

        RectTransform dockColumn;

        // bottom of the screen, horizontally centered under the column (kept inside the screen)
        void DockUnder(RectTransform column)
        {
            column.GetWorldCorners(corners);
            float centerX = (ToAreaSpace(column, corners[0]).x + ToAreaSpace(column, corners[2]).x) * 0.5f;
            Vector2 size = panel.rect.size;
            Rect bounds = area.rect;
            float x = Mathf.Clamp(Mathf.Round(centerX - size.x * 0.5f), bounds.xMin + 2f, bounds.xMax - 2f - size.x);
            float y = bounds.yMin + 2f + size.y;
            panel.localPosition = new Vector3(x, y, 0f);
        }

        /// <summary>No scoop hovered: the docked card shows the empty state (if enabled), otherwise the card disappears.</summary>
        public void Hide()
        {
            statusTooltipOpen = false;
            tooltipLines = 0;
            if (statusTooltip != null) statusTooltip.Hide();
            NotifyVisibility(false);
            if (followAnchor || !showEmptyState)
            {
                panel.gameObject.SetActive(false);
                return;
            }

            panel.gameObject.SetActive(true);
            ApplyTier(0);
            nameLabel.text = emptyTitle;
            if (familyIcon != null) familyIcon.gameObject.SetActive(false);
            foreach (var pip in pips) pip.gameObject.SetActive(false);
            statsRow.SetActive(false);
            foreach (var row in statusRows) row.root.SetActive(false);
            footer.SetActive(false);
            SetDescription(emptyHint);
            RebuildLayouts();
        }

        void RebuildLayouts()
        {
            if (layoutRoots == null) return;
            foreach (var root in layoutRoots)
                if (root != null) LayoutRebuilder.ForceRebuildLayoutImmediate(root);
        }

        // centered effects text: the normal size, or the min size when it would overflow the box
        void SetDescription(string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            descriptionLabel.gameObject.SetActive(show);
            descriptionLabel.text = text;
            if (!show) return;
            var box = descriptionLabel.rectTransform.rect.size;
            descriptionLabel.fontSize = descriptionSize;
            if (descriptionMinSize < descriptionSize && descriptionLabel.GetPreferredValues(text, box.x, 0f).y > box.y)
                descriptionLabel.fontSize = descriptionMinSize;
        }

        readonly System.Collections.Generic.List<EffectKeyword> keywords = new System.Collections.Generic.List<EffectKeyword>(8);
        // stat bonuses of the shown scoop (Grow, + Boost in battle), indexed by ScoopStat; zero for shop offers
        readonly int[] bonusBuffer = new int[ScoopEffects.StatCount];
        readonly bool[] listed = new bool[System.Enum.GetValues(typeof(StatusType)).Length];
        static readonly StatusType[] Stackable =
            { StatusType.Voracity, StatusType.Tastiness, StatusType.Freeze, StatusType.Astringency };

        [Header("Changed stats")]
        [Tooltip("Value raised by Boost / Grow (Like, status amounts, a shorter cooldown)")]
        [SerializeField] Color buffedColor = new Color32(0x1f, 0x9a, 0x44, 0xff);
        [Tooltip("Value lowered by Boost / Grow")]
        [SerializeField] Color nerfedColor = new Color32(0xc0, 0x30, 0x4a, 0xff);

        // the value in the buffed / nerfed color when a bonus changed it (higherIsBetter = false for the cooldown)
        string Tinted(string value, int bonus, bool higherIsBetter = true)
        {
            if (bonus == 0) return value;
            bool better = higherIsBetter ? bonus > 0 : bonus < 0;
            return "<color=#" + ColorUtility.ToHtmlStringRGB(better ? buffedColor : nerfedColor) + ">" + value + "</color>";
        }

        int Bonus(ScoopStat stat) => bonusBuffer[(int)stat];

        int StatusBonus(StatusType status)
        {
            ScoopStat? stat = ScoopEffects.StatOf(status);
            return stat.HasValue ? bonusBuffer[(int)stat.Value] : 0;
        }

        void Show(ScoopData data, int like, float cooldown, Sprite pipSprite, int rank, int level, RectTransform anchor)
        {
            panel.gameObject.SetActive(true);
            NotifyVisibility(true);
            ApplyTier(data.tier);
            nameLabel.text = data.displayName;

            if (familyIcon != null)
            {
                Sprite icon = families != null ? families.IconFor(data.family) : null;
                familyIcon.sprite = icon;
                familyIcon.gameObject.SetActive(icon != null);
            }

            for (int i = 0; i < pips.Length; i++)
            {
                pips[i].gameObject.SetActive(pipSprite != null);
                pips[i].sprite = pipSprite;
                pips[i].color = new Color(1f, 1f, 1f, i < rank ? 1f : emptyPipAlpha);
            }

            statsRow.SetActive(true);
            // the values with every bonus, in color when a Boost / Grow changed them
            likeLabel.text = Tinted(like.ToString(), Bonus(ScoopStat.Like));
            cooldownLabel.text = Tinted(cooldown.ToString(cooldown < 1f ? "0.##" : "0.#", CultureInfo.InvariantCulture) + "s",
                                        Bonus(ScoopStat.Cooldown), higherIsBetter: false);

            // status rows: the flavor statuses, then the ones only a bonus gave (e.g. Boost Voracity on Fior di Latte)
            if (statusTooltip != null)
            {
                statusTooltip.Clear();
                tooltipLines = 0;
            }
            System.Array.Clear(listed, 0, listed.Length);
            int row = 0;
            foreach (var s in data.onLickStatuses)
                if (s.amount > 0) AddStatusRow(data, s.status, level, ref row);
            foreach (var status in Stackable)
                if (StatusBonus(status) > 0) AddStatusRow(data, status, level, ref row);
            for (int i = row; i < statusRows.Length; i++) statusRows[i].root.SetActive(false);
            if (statusTooltip != null)
            {
                statusLines = tooltipLines;
                // then the keywords of the effects (On Lick, Hurry, Touching...)
                EffectText.Keywords(data, keywords);
                foreach (var k in keywords)
                {
                    statusTooltip.AddKeyword(EffectText.NameOf(k), EffectText.ColorOf(k), EffectText.Rule(k, battleConfig));
                    tooltipLines++;
                }
                tooltipAnchor = anchor;
                tooltipRow = statusRows.Length > 0 && row > 0 ? statusRows[0].icon.rectTransform
                           : keywords.Count > 0 ? descriptionLabel.rectTransform : null;
                // opened (if requested) by Rebuild, once the card is in its final place
            }

            // the effects explain themselves with keywords (the flavor description is not shown on the card)
            SetDescription(EffectText.DescribeByTrigger(data, level, battleConfig, triggerColor, effectGroupSeparator));
            footer.SetActive(true);
        }

        // one row (and one tooltip block) per status, with the amount a lick really applies
        void AddStatusRow(ScoopData data, StatusType status, int level, ref int row)
        {
            if (listed[(int)status]) return;
            listed[(int)status] = true;
            int bonus = StatusBonus(status);
            int amount = ScoopEffects.StatusAmount(data, status, level, bonus, battleConfig);
            if (amount <= 0) return;
            if (statusTooltip != null)
            {
                statusTooltip.Add(status, amount, battleConfig);
                tooltipLines++;
            }
            if (row >= statusRows.Length) return;   // more statuses than rows: the tooltip still explains them
            statusRows[row].root.SetActive(true);
            statusRows[row].icon.sprite = statusCatalog != null ? statusCatalog.IconFor(status) : null;
            // just the amount: the icon names the status, the keyword tooltip explains it
            statusRows[row].label.text = Tinted(amount.ToString(CultureInfo.InvariantCulture), bonus);
            row++;
        }

        // frame and name of the tier; tier 0 (or no catalog entry) = the card's own frame, no name
        void ApplyTier(int tier)
        {
            ScoopTierCatalog.Entry look = default;
            bool known = tiers != null && tiers.TryGet(tier, out look);
            if (frameImage != null) frameImage.sprite = known && look.card != null ? look.card : defaultFrame;
            if (tierLabel == null) return;
            tierLabel.gameObject.SetActive(known);
            if (!known) return;
            tierLabel.text = shopConfig != null ? shopConfig.TierName(tier) : "Tier " + tier;
            tierLabel.color = look.textColor;
        }

        // ---------- Status tooltip (on demand: right button held on a case or a scoop) ----------

        bool statusTooltipOpen;
        int tooltipLines;
        int statusLines;   // the footer (statuses stay on the judge) only makes sense with statuses
        RectTransform tooltipAnchor;
        RectTransform tooltipRow;

        /// <summary>
        /// Whether the keyword tooltip is open beside the card. Closed by default: the controller opens it
        /// while the right button is held on a scoop, and it closes on release, on another scoop or when the card hides.
        /// </summary>
        public bool StatusTooltipOpen
        {
            get => statusTooltipOpen;
            set
            {
                statusTooltipOpen = value;
                RefreshStatusTooltip();
            }
        }

        /// <summary>Whether the shown scoop has statuses to explain.</summary>
        public bool HasStatusTooltip => statusTooltip != null && tooltipLines > 0 && panel.gameObject.activeSelf;

        void RefreshStatusTooltip()
        {
            if (statusTooltip == null) return;
            if (statusTooltipOpen && HasStatusTooltip)
            {
                // beside the card, never over the hovered scoop; read = no more NEW badge on the cases.
                // A card that follows the scoop pushes the tooltip on its far side.
                var side = StatusTooltipView.Side.Left;
                if (followAnchor || dockColumn != null)
                {
                    // toward the middle of the screen, away from the screen edge the card is on
                    float panelCenter = panel.localPosition.x + panel.rect.width * (0.5f - panel.pivot.x);
                    if (panelCenter < area.rect.center.x) side = StatusTooltipView.Side.Right;
                }
                statusTooltip.ShowBeside(panel, side, tooltipAnchor, StatusDiscovery.Context.Shop, statusLines > 0, tooltipRow);
            }
            else
                statusTooltip.Hide();
        }

        void SetFooterValue(Sprite icon, int value)
        {
            footerValue.icon.sprite = icon;
            footerValue.label.text = value.ToString();
        }

        void Rebuild(RectTransform anchor)
        {
            RebuildLayouts();
            if (dockColumn != null) DockUnder(dockColumn);
            else if (followAnchor) PlaceNear(anchor);
            RefreshStatusTooltip();
        }

        void PlaceNear(RectTransform anchor)
        {
            anchor.GetWorldCorners(corners);
            Vector2 min = ToAreaSpace(anchor, corners[0]);
            Vector2 max = ToAreaSpace(anchor, corners[2]);
            Vector2 size = panel.rect.size;
            Rect bounds = area.rect;

            float x = max.x + gap;
            if (x + size.x > bounds.xMax) x = min.x - gap - size.x;
            // vertically centered on the anchor, kept inside the screen
            float y = Mathf.Clamp((min.y + max.y) * 0.5f + size.y * 0.5f, bounds.yMin + size.y, bounds.yMax);

            panel.localPosition = new Vector3(x, y, 0f);
        }

        /// <summary>Converts a world point of the anchor (any canvas mode) into this overlay's local space.</summary>
        Vector2 ToAreaSpace(RectTransform anchor, Vector3 world)
        {
            var anchorCanvas = anchor.GetComponentInParent<Canvas>().rootCanvas;
            var anchorCamera = anchorCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : anchorCanvas.worldCamera;
            var areaCanvas = area.GetComponentInParent<Canvas>().rootCanvas;
            var areaCamera = areaCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : areaCanvas.worldCamera;
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(anchorCamera, world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, areaCamera, out var local);
            return local;
        }
    }
}
