using System.Collections.Generic;

using ScoopBattle.Core;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Keyword tooltip (UI_Tooltip, dark 9-slice panel with a tail): one block per status with
    /// icon, colored name, curve glyph, NEW badge, the rule and a concrete forecast in numbers.
    /// Placed beside a target rect (left or right, the tail points at it), kept inside the canvas
    /// and moved away from an optional rect it must not cover (e.g. the hovered scoop).
    /// Layout is computed in code (pixel-snapped), so the blocks only need their children placed top-left.
    /// Never blocks raycasts.
    /// </summary>
    /// <example>
    /// <code>
    /// tooltip.Clear();
    /// tooltip.Add(StatusType.Voracity, 6, config);
    /// tooltip.ShowBeside(cardPanel, StatusTooltipView.Side.Left, hoveredScoop, StatusDiscovery.Context.Shop);
    /// tooltip.Hide();
    /// </code>
    /// </example>
    [RequireComponent(typeof(RectTransform))]
    public class StatusTooltipView : MonoBehaviour
    {
        public enum Side { Left, Right, Auto }

        [System.Serializable]
        public struct Block
        {
            public RectTransform root;
            public Image icon;
            public TMP_Text nameLabel;
            public Image newBadge;
            public Image curve;
            public TMP_Text rule;
            public TMP_Text forecast;
        }

        [SerializeField] StatusIconCatalog catalog;
        [Tooltip("Dark 9-slice panel, pivot top-left")]
        [SerializeField] RectTransform panel;
        [SerializeField] RectTransform tailLeft;
        [SerializeField] RectTransform tailRight;
        [Tooltip("Inactive template block, cloned for each status")]
        [SerializeField] Block template;
        [Tooltip("Optional reminder under the blocks (e.g. statuses stay on the judge)")]
        [SerializeField] TMP_Text footer;

        [Header("Layout (pixels)")]
        [SerializeField] float width = 96f;
        [SerializeField] float padding = 5f;
        [SerializeField] float headerHeight = 9f;
        [SerializeField] float blockSpacing = 5f;
        [SerializeField] float lineGap = 2f;
        [Tooltip("Distance between the panel and the target (room for the 7px tail)")]
        [SerializeField] float gap = 5f;
        [Tooltip("Tails overlap the panel border by this many pixels")]
        [SerializeField] float tailOverlap = 2f;
        [SerializeField] int sortingOrder = 200;

        [Header("New keywords")]
        [Tooltip("Seconds the tooltip must stay open before its statuses count as read (NEW badge removed)")]
        [SerializeField] float readTime = 0.6f;

        struct Line
        {
            public bool isStatus;
            public StatusType status;
            // keyword blocks (not a status): everything given by the caller
            public string name;
            public Color color;
            public Sprite icon;
            public string rule;
            public string forecast;
        }

        readonly List<Line> lines = new List<Line>(4);
        readonly List<Block> blocks = new List<Block>(4);
        readonly Vector3[] corners = new Vector3[4];
        RectTransform root;
        Canvas canvas;
        BattleConfig config;
        float shownAt = -1f;
        bool markSeen;
        StatusDiscovery.Context seenContext;

        public bool IsVisible => panel != null && panel.gameObject.activeSelf;

        void Awake()
        {
            root = (RectTransform)transform;
            template.root.gameObject.SetActive(false);
            blocks.Add(template);
            canvas = GetComponent<Canvas>();
            foreach (var g in GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            panel.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            if (canvas == null) return;
            canvas.overrideSorting = true;
            canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            canvas.sortingOrder = sortingOrder;
        }

        /// <summary>Removes the blocks (call before adding the new ones). Statuses shown long enough count as read.</summary>
        public void Clear()
        {
            CommitSeen();
            lines.Clear();
        }

        /// <summary>Adds a status block. The forecast line is computed from the effective amount (0 = no forecast).</summary>
        public void Add(StatusType status, int effectiveAmount, BattleConfig battleConfig)
        {
            config = battleConfig;
            lines.Add(new Line { isStatus = true, status = status, forecast = StatusText.Forecast(status, effectiveAmount, battleConfig) });
        }

        /// <summary>Adds a status block with a custom second line (e.g. the current stacks of a judge).</summary>
        public void Add(StatusType status, string forecast, BattleConfig battleConfig)
        {
            config = battleConfig;
            lines.Add(new Line { isStatus = true, status = status, forecast = forecast });
        }

        /// <summary>Adds a keyword block that is not a status (e.g. an effect trigger or action): name in its color and its rule.</summary>
        /// <example><code>tooltip.AddKeyword("HURRY", hurryColor, "Those scoops are licked right away.");</code></example>
        public void AddKeyword(string keyword, Color color, string rule, string forecast = null, Sprite icon = null)
        {
            lines.Add(new Line { name = keyword, color = color, rule = rule, forecast = forecast, icon = icon });
        }

        /// <summary>
        /// Shows the added blocks beside <paramref name="target"/>. <paramref name="avoid"/> (optional) is never covered.
        /// With <paramref name="seenIn"/>, the statuses count as read after <see cref="readTime"/> seconds.
        /// </summary>
        public void ShowBeside(RectTransform target, Side side, RectTransform avoid = null,
                               StatusDiscovery.Context? seenIn = null, bool showFooter = false,
                               RectTransform pointAt = null)
        {
            if (lines.Count == 0 || target == null)
            {
                Hide();
                return;
            }

            markSeen = seenIn.HasValue;
            if (markSeen) seenContext = seenIn.Value;
            shownAt = Time.unscaledTime;

            panel.gameObject.SetActive(true);
            float height = Build(showFooter && footer != null, seenIn);
            Place(target, side, avoid, height, pointAt);
        }

        public void Hide()
        {
            if (!IsVisible) return;
            CommitSeen();
            panel.gameObject.SetActive(false);
        }

        void OnDisable() => CommitSeen();

        // the statuses shown long enough count as read: their NEW badges go away
        void CommitSeen()
        {
            if (!markSeen || shownAt < 0f) return;
            bool read = Time.unscaledTime - shownAt >= readTime;
            markSeen = false;
            shownAt = -1f;
            if (!read) return;
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].isStatus) StatusDiscovery.MarkSeen(lines[i].status, seenContext);
        }

        // ---------- Layout ----------

        float Build(bool withFooter, StatusDiscovery.Context? newIn)
        {
            float inner = width - 2f * padding;
            float y = -padding;

            for (int i = 0; i < lines.Count; i++)
            {
                Block b = BlockAt(i);
                Line line = lines[i];
                b.root.gameObject.SetActive(true);
                b.root.anchoredPosition = new Vector2(padding, Mathf.Round(y));

                Sprite icon = !line.isStatus ? line.icon : catalog != null ? catalog.IconFor(line.status) : null;
                b.icon.sprite = icon;
                b.icon.enabled = icon != null;
                float nameX = icon != null ? 12f : 0f;

                if (line.isStatus)
                {
                    b.nameLabel.text = catalog != null ? catalog.NameFor(line.status).ToUpperInvariant() : line.status.ToString();
                    b.nameLabel.color = catalog != null ? catalog.ColorFor(line.status) : Color.white;
                }
                else
                {
                    b.nameLabel.text = line.name.ToUpperInvariant();
                    b.nameLabel.color = line.color;
                }
                float nameWidth = Mathf.Ceil(b.nameLabel.GetPreferredValues(b.nameLabel.text).x);
                SetRect(b.nameLabel.rectTransform, nameX, -2f, nameWidth + 1f, 5f);

                if (b.newBadge != null)
                {
                    bool isNew = line.isStatus && newIn.HasValue && StatusDiscovery.IsNew(line.status, newIn.Value);
                    b.newBadge.gameObject.SetActive(isNew);
                    if (isNew) SetRect(b.newBadge.rectTransform, nameX + nameWidth + 3f, 0f, 9f, 9f);
                }

                Sprite curve = line.isStatus && catalog != null ? catalog.CurveFor(line.status) : null;
                if (b.curve != null)
                {
                    b.curve.sprite = curve;
                    b.curve.gameObject.SetActive(curve != null);
                    if (curve != null) SetRect(b.curve.rectTransform, inner - curve.rect.width, -1f, curve.rect.width, curve.rect.height);
                }

                float by = -headerHeight - lineGap;
                by -= SetText(b.rule, line.isStatus ? StatusText.Rule(catalog, line.status, config) : line.rule, by, inner);
                if (!string.IsNullOrEmpty(line.forecast))
                {
                    by -= lineGap;
                    by -= SetText(b.forecast, line.forecast, by, inner);
                }
                else b.forecast.gameObject.SetActive(false);

                y += by;
                if (i < lines.Count - 1) y -= blockSpacing;
            }
            for (int i = lines.Count; i < blocks.Count; i++) blocks[i].root.gameObject.SetActive(false);

            if (footer != null)
            {
                footer.gameObject.SetActive(withFooter);
                if (withFooter)
                {
                    y -= blockSpacing;
                    float h = Mathf.Ceil(footer.GetPreferredValues(footer.text, inner, 0f).y);
                    SetRect(footer.rectTransform, padding, Mathf.Round(y), inner, h);
                    y -= h;
                }
            }

            float height = Mathf.Ceil(-y + padding);
            panel.sizeDelta = new Vector2(width, height);
            return height;
        }

        float SetText(TMP_Text label, string text, float y, float w)
        {
            bool has = !string.IsNullOrEmpty(text);
            label.gameObject.SetActive(has);
            if (!has) return 0f;
            label.text = text;
            float h = Mathf.Ceil(label.GetPreferredValues(text, w, 0f).y);
            SetRect(label.rectTransform, 0f, Mathf.Round(y), w, h);
            return h;
        }

        static void SetRect(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        Block BlockAt(int index)
        {
            while (blocks.Count <= index)
            {
                var clone = Instantiate(template.root, template.root.parent);
                clone.name = template.root.name + blocks.Count;
                blocks.Add(new Block
                {
                    root = clone,
                    icon = Find<Image>(clone, template.icon),
                    nameLabel = Find<TMP_Text>(clone, template.nameLabel),
                    newBadge = Find<Image>(clone, template.newBadge),
                    curve = Find<Image>(clone, template.curve),
                    rule = Find<TMP_Text>(clone, template.rule),
                    forecast = Find<TMP_Text>(clone, template.forecast),
                });
            }
            return blocks[index];
        }

        // same child (by name) inside a clone of the template
        static T Find<T>(Transform clone, Component original) where T : Component
        {
            if (original == null) return null;
            var t = clone.Find(original.name);
            return t != null ? t.GetComponent<T>() : null;
        }

        // ---------- Placement (in this object's local space = canvas space) ----------

        void Place(RectTransform target, Side side, RectTransform avoid, float height, RectTransform pointAt)
        {
            Rect bounds = root.rect;
            Rect t = LocalRect(target);
            // the tail points at this height (e.g. a row inside the target card)
            float pointY = pointAt != null ? LocalRect(pointAt).center.y : t.center.y;

            bool fitsLeft = t.xMin - gap - width >= bounds.xMin;
            bool fitsRight = t.xMax + gap + width <= bounds.xMax;
            bool left = side == Side.Left ? fitsLeft || !fitsRight
                      : side == Side.Right ? !(fitsRight || !fitsLeft)
                      : fitsLeft;
            float x = left ? t.xMin - gap - width : t.xMax + gap;

            // tail near the top: the panel top sits a little above the target center
            float top = pointY + 7f;
            top = Mathf.Clamp(top, bounds.yMin + height, bounds.yMax);

            if (avoid != null)
            {
                Rect a = LocalRect(avoid);
                var r = new Rect(x, top - height, width, height);
                if (r.Overlaps(a))
                {
                    float below = a.yMin - 2f;          // panel top under the avoided rect
                    float above = a.yMax + 2f + height; // panel bottom over it
                    if (below - height >= bounds.yMin) top = below;
                    else if (above <= bounds.yMax) top = above;
                }
            }

            x = Mathf.Round(x);
            top = Mathf.Round(top);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0f, 1f);
            panel.anchoredPosition = new Vector2(x, top) - root.rect.center;

            // tail at the height of the target center, if that is along the panel side
            float tailY = Mathf.Round(pointY - (top - height));
            bool tailFits = tailY >= 6f && tailY <= height - 6f;
            SetTail(tailLeft, !left && tailFits, -7f + tailOverlap, tailY);
            SetTail(tailRight, left && tailFits, width - tailOverlap, tailY);
        }

        void SetTail(RectTransform tail, bool show, float x, float yFromBottom)
        {
            if (tail == null) return;
            tail.gameObject.SetActive(show);
            if (!show) return;
            tail.anchorMin = tail.anchorMax = Vector2.zero;
            tail.pivot = new Vector2(0f, 0.5f);
            tail.sizeDelta = new Vector2(7f, 7f);
            tail.anchoredPosition = new Vector2(x, yFromBottom);
        }

        Rect LocalRect(RectTransform rt)
        {
            rt.GetWorldCorners(corners);
            Vector2 min = root.InverseTransformPoint(corners[0]);
            Vector2 max = root.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
