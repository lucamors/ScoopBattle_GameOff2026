using System;

using DG.Tweening;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// A team's like bar: the ghost jumps to the new value, the fill catches up after a delay.
    /// Juice: the numbers fly into its tip (<see cref="IFxTarget"/>), <see cref="Punch"/> flashes the fill and bumps the label,
    /// milestone ticks (25/50/75%) light up when the fill passes them, and a crown rides the tip while the team leads.
    /// </summary>
    public class LikeBarView : MonoBehaviour, IFxTarget
    {
        [SerializeField] Image fill;
        [Tooltip("Optional: shows the new value immediately, behind the fill")]
        [SerializeField] Image ghost;
        [SerializeField] TMP_Text label;
        [Tooltip("Color of the score label (light, for contrast over the fill)")]
        [SerializeField] Color labelColor = Color.white;
        [Tooltip("The opponent bar grows from the right edge")]
        [SerializeField] bool fillFromRight;
        [Tooltip("Seconds the fill waits before following the ghost")]
        [SerializeField] float ghostDelay = 0.25f;
        [Tooltip("Bar fractions per second the fill moves to catch up")]
        [SerializeField] float catchUpSpeed = 0.8f;

        [Header("Juice")]
        [Tooltip("Alpha of the white flash over the fill when points land")]
        [Range(0f, 1f)][SerializeField] float flashAlpha = 0.7f;
        [SerializeField] float flashDuration = 0.18f;
        [Tooltip("Milestones as fractions of the target: a tick lights up when the fill passes each one")]
        [SerializeField] float[] milestones = { 0.25f, 0.5f, 0.75f };
        [SerializeField] Sprite tickOff;
        [SerializeField] Sprite tickOn;
        [Tooltip("Rides the tip of the fill while this team leads (BT_Crown)")]
        [SerializeField] Sprite crown;

        /// <summary>The fill passed a milestone: (bar, milestone index, world position of its tick).</summary>
        public event Action<LikeBarView, int, Vector3> MilestoneReached;

        float shown;
        float target;
        float delay;
        Image flash;
        Image[] ticks;
        bool[] reached;
        Image crownImage;
        bool leading;
        int shownLabelScore = -1;
        int shownLabelMax = -1;

        void Awake()
        {
            Setup(fill);
            Setup(ghost);
            CreateFlash();
            CreateTicks();
            CreateCrown();
            if (label != null) label.color = labelColor;
            Set(0f, 1, true);
        }

        void Setup(Image image)
        {
            if (image == null) return;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = fillFromRight ? (int)Image.OriginHorizontal.Right : (int)Image.OriginHorizontal.Left;
        }

        public void Set(float score, int max, bool instant = false)
        {
            float fraction = max > 0 ? Mathf.Clamp01(score / max) : 0f;
            if (fraction > target + 0.0001f) delay = ghostDelay;
            target = fraction;
            if (instant)
            {
                shown = target;
                ResetMilestones();
            }
            if (ghost != null) ghost.fillAmount = target;
            // the winning lick can overshoot the target: the label stops at the target, like the bar
            int s = Mathf.FloorToInt(score);
            if (max > 0) s = Mathf.Clamp(s, 0, max);
            if (label != null && (s != shownLabelScore || max != shownLabelMax))
            {
                shownLabelScore = s;
                shownLabelMax = max;
                label.text = $"{s} / {max}";
            }
            ApplyShown();
        }

        void Update()
        {
            if (!Mathf.Approximately(shown, target))
            {
                if (delay > 0f) delay -= Time.deltaTime;
                else
                {
                    shown = Mathf.MoveTowards(shown, target, catchUpSpeed * Time.deltaTime);
                    ApplyShown();
                }
            }
            if (crownImage != null && crownImage.gameObject.activeSelf) PlaceCrown();
        }

        void ApplyShown()
        {
            if (fill != null) fill.fillAmount = shown;
            if (flash != null) flash.fillAmount = shown;
            CheckMilestones();
        }

        // ---------- Tip (numbers fly here) ----------

        /// <summary>World point at the end of the bar's value (where the points land).</summary>
        public Vector3 FxTargetPoint => TipPoint(target);

        Vector3 TipPoint(float fraction)
        {
            var area = (fill != null ? fill : ghost).rectTransform;
            Rect r = area.rect;
            float x = fillFromRight ? r.xMax - r.width * fraction : r.xMin + r.width * fraction;
            return area.TransformPoint(new Vector3(x, r.center.y, 0f));
        }

        // ---------- Punch ----------

        /// <summary>Points landed: the fill flashes white and the score label bumps.</summary>
        public void Punch()
        {
            if (flash != null)
            {
                flash.DOKill();
                var c = flash.color;
                c.a = flashAlpha;
                flash.color = c;
                c.a = 0f;
                DOTween.To(() => flash.color, v => flash.color = v, c, flashDuration).SetTarget(flash).SetLink(gameObject);
            }
            if (label != null)
            {
                var t = label.rectTransform;
                t.DOKill(true);
                t.localScale = Vector3.one;
                t.DOPunchScale(new Vector3(0.25f, 0.35f, 0f), 0.22f, 6, 0.6f).SetLink(gameObject);
            }
        }

        void CreateFlash()
        {
            if (fill == null) return;
            var go = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(fill.rectTransform.parent, false);
            rt.SetSiblingIndex(fill.rectTransform.GetSiblingIndex() + 1);
            CopyRect(fill.rectTransform, rt);
            flash = go.GetComponent<Image>();
            flash.raycastTarget = false;
            // same sprite as the fill, drawn white: the flash keeps the bar's pixel shape
            flash.sprite = fill.sprite;
            flash.material = WhiteMaterial;
            flash.color = new Color(1f, 1f, 1f, 0f);
            Setup(flash);
        }

        static Material whiteMaterial;
        // UI material that paints any sprite pixel white (keeping its alpha)
        static Material WhiteMaterial
        {
            get
            {
                if (whiteMaterial == null)
                {
                    var shader = Shader.Find("GUI/Text Shader");
                    if (shader != null) whiteMaterial = new Material(shader) { name = "LikeBarFlash (white)" };
                }
                return whiteMaterial;
            }
        }

        static void CopyRect(RectTransform from, RectTransform to)
        {
            to.anchorMin = from.anchorMin;
            to.anchorMax = from.anchorMax;
            to.pivot = from.pivot;
            to.anchoredPosition = from.anchoredPosition;
            to.sizeDelta = from.sizeDelta;
        }

        // ---------- Milestones ----------

        void CreateTicks()
        {
            if (tickOff == null || fill == null || milestones == null) return;
            ticks = new Image[milestones.Length];
            reached = new bool[milestones.Length];
            var area = fill.rectTransform;
            for (int i = 0; i < milestones.Length; i++)
            {
                var go = new GameObject("Tick" + i, typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(area.parent, false);
                rt.SetSiblingIndex(area.GetSiblingIndex() + 2);
                // hangs from the top edge of the fill, at the milestone (never over the score label)
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchorMin = rt.anchorMax = area.anchorMin;
                rt.sizeDelta = new Vector2(tickOff.rect.width, tickOff.rect.height);
                Vector3 local = area.parent.InverseTransformPoint(TipPoint(milestones[i]));
                float top = area.localPosition.y + area.rect.yMax + 1f;
                rt.localPosition = new Vector3(Mathf.Round(local.x), Mathf.Round(top), 0f);
                var image = go.GetComponent<Image>();
                image.sprite = tickOff;
                image.raycastTarget = false;
                ticks[i] = image;
            }
        }

        void ResetMilestones()
        {
            if (ticks == null) return;
            for (int i = 0; i < ticks.Length; i++)
            {
                reached[i] = shown >= milestones[i];
                ticks[i].sprite = reached[i] && tickOn != null ? tickOn : tickOff;
            }
        }

        void CheckMilestones()
        {
            if (ticks == null) return;
            for (int i = 0; i < ticks.Length; i++)
            {
                if (reached[i] || shown < milestones[i]) continue;
                reached[i] = true;
                if (tickOn != null) ticks[i].sprite = tickOn;
                var t = ticks[i].rectTransform;
                t.DOKill(true);
                t.localScale = Vector3.one;
                t.DOPunchScale(new Vector3(0.6f, 0.4f, 0f), 0.35f, 8, 0.5f).SetLink(gameObject);
                MilestoneReached?.Invoke(this, i, t.position);
            }
        }

        // ---------- Crown ----------

        void CreateCrown()
        {
            if (crown == null || fill == null) return;
            var go = new GameObject("Crown", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(fill.rectTransform.parent, false);
            rt.SetAsLastSibling();
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(crown.rect.width, crown.rect.height);
            crownImage = go.GetComponent<Image>();
            crownImage.sprite = crown;
            crownImage.raycastTarget = false;
            go.SetActive(false);
        }

        /// <summary>This team took (true) or lost (false) the lead: the crown pops on or off its tip.</summary>
        public void SetLeading(bool lead)
        {
            if (crownImage == null || lead == leading) return;
            leading = lead;
            var t = crownImage.rectTransform;
            t.DOKill();
            if (lead)
            {
                crownImage.gameObject.SetActive(true);
                PlaceCrown();
                t.localScale = Vector3.zero;
                t.DOScale(1f, 0.35f).SetEase(Ease.OutBack, 3f).SetLink(gameObject);
            }
            else
            {
                t.DOScale(0f, 0.15f).SetEase(Ease.InBack).SetLink(gameObject)
                 .OnComplete(() => crownImage.gameObject.SetActive(false));
            }
        }

        // sits on top of the fill, at its tip (the bar frame is above the fill)
        void PlaceCrown()
        {
            var rt = crownImage.rectTransform;
            Vector3 tip = rt.parent.InverseTransformPoint(TipPoint(Mathf.Max(shown, 0.04f)));
            float top = fill.rectTransform.localPosition.y + fill.rectTransform.rect.yMax;
            rt.localPosition = new Vector3(Mathf.Round(tip.x), Mathf.Round(top - 1f), 0f);
        }
    }
}
