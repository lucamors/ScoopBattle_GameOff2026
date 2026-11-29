using System.Collections.Generic;

using ScoopBattle.Core;

using TMPro;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// The statuses on the judge sitting at one seat: one pill (icon + stacks) per status, hidden at 0.
    /// Freeze shows its progress to the threshold ("3/10"). A pill punches when a status icon lands on it
    /// (<see cref="Punch"/>), and hovering it opens the keyword tooltip.
    /// </summary>
    public class StatusRowView : MonoBehaviour
    {
        static readonly StatusType[] Shown =
        {
            StatusType.Voracity, StatusType.Tastiness, StatusType.Freeze, StatusType.Astringency
        };

        [SerializeField] GameObject pillTemplate;
        [SerializeField] StatusIconCatalog icons;
        [Tooltip("Count shown on the Freeze pill while the judge is frozen")]
        [SerializeField] string frozenText = "!";
        [Tooltip("Optional: keyword tooltip opened when hovering a pill")]
        [SerializeField] StatusTooltipView tooltip;

        [Header("Punch (a status lands on the pill)")]
        [SerializeField] float punchScale = 1.4f;
        [SerializeField] float punchDuration = 0.25f;

        class Pill
        {
            public StatusType status;
            public GameObject root;
            public RectTransform rect;
            public TMP_Text count;
            public float punch = -1f;
            public int shownValue = int.MinValue;
            public bool shownFrozen;
            public float baseWidth;
            public float countX;
        }

        readonly Dictionary<StatusType, Pill> pills = new Dictionary<StatusType, Pill>();
        BattleConfig config;
        Judge shownJudge;
        Pill hovered;

        void Awake()
        {
            pillTemplate.SetActive(false);
            foreach (var status in Shown)
            {
                var go = Instantiate(pillTemplate, pillTemplate.transform.parent);
                go.name = "Pill_" + status;
                var icon = go.transform.Find("Icon")?.GetComponent<Image>();
                if (icon != null && icons != null && icons.IconFor(status) != null) icon.sprite = icons.IconFor(status);
                var pill = new Pill
                {
                    status = status,
                    root = go,
                    rect = (RectTransform)go.transform,
                    count = go.GetComponentInChildren<TMP_Text>(true),
                };
                pill.baseWidth = pill.rect.sizeDelta.x;
                if (pill.count != null) pill.countX = pill.count.rectTransform.anchoredPosition.x;
                pills[status] = pill;

                if (tooltip == null) continue;
                // the pill background receives the pointer (icon and count stay transparent to it)
                foreach (var g in go.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
                var bg = go.GetComponent<Graphic>();
                if (bg != null) bg.raycastTarget = true;
                go.AddComponent<Hover>().Init(this, pill);
            }
        }

        /// <summary>Config used for the Freeze threshold and the tooltip texts.</summary>
        public void Bind(BattleConfig battleConfig) => config = battleConfig;

        public void Show(Judge judge)
        {
            shownJudge = judge;
            foreach (var status in Shown)
            {
                var pill = pills[status];
                int value = judge != null ? judge.Get(status) : 0;
                bool frozen = status == StatusType.Freeze && judge != null && judge.IsFrozen;
                bool visible = value > 0 || frozen;
                if (pill.root.activeSelf != visible) pill.root.SetActive(visible);
                if (visible && pill.count != null && (value != pill.shownValue || frozen != pill.shownFrozen))
                {
                    pill.shownValue = value;
                    pill.shownFrozen = frozen;
                    pill.count.text = frozen ? frozenText : StatusText.PillCount(status, value, config);
                    FitWidth(pill);
                }
                if (!visible && hovered == pill) HideTooltip(pill);
            }
            // keep the "now" line up to date (rebuilt only when the stacks change)
            if (hovered != null && TooltipState(hovered) != hoveredState) ShowTooltip(hovered);
        }

        // longer counts ("3/10") widen the pill instead of overflowing it
        static void FitWidth(Pill pill)
        {
            const float rightPadding = 2f;
            var countRect = pill.count.rectTransform;
            float textWidth = Mathf.Ceil(pill.count.GetPreferredValues(pill.count.text).x);
            float countWidth = Mathf.Max(pill.baseWidth - pill.countX - 1f, textWidth);
            countRect.sizeDelta = new Vector2(countWidth, countRect.sizeDelta.y);
            float width = Mathf.Max(pill.baseWidth, pill.countX + countWidth + rightPadding);
            if (!Mathf.Approximately(pill.rect.sizeDelta.x, width))
                pill.rect.sizeDelta = new Vector2(width, pill.rect.sizeDelta.y);
        }

        int hoveredState;
        int TooltipState(Pill pill) =>
            shownJudge == null ? 0 : (shownJudge.Get(pill.status) + 1) * (pill.status == StatusType.Freeze && shownJudge.IsFrozen ? -1 : 1);

        /// <summary>The pill of a status (it may be hidden until the judge has stacks of it).</summary>
        public RectTransform PillRect(StatusType status) => pills.TryGetValue(status, out var p) ? p.rect : null;

        /// <summary>Scale punch on the pill of a status (e.g. when a flying status icon reaches it).</summary>
        public void Punch(StatusType status)
        {
            if (pills.TryGetValue(status, out var p)) p.punch = 0f;
        }

        /// <summary><see cref="Punch"/> by status index: cache it as an Action&lt;int&gt; for BattleFx.Fly.</summary>
        public void PunchIndex(int status) => Punch((StatusType)status);

        void Update()
        {
            foreach (var status in Shown)
            {
                var p = pills[status];
                if (p.punch < 0f) continue;
                p.punch += Time.deltaTime;
                float t = Mathf.Clamp01(p.punch / punchDuration);
                float s = 1f + (punchScale - 1f) * Mathf.Sin(t * Mathf.PI) * (1f - t * 0.5f);
                p.rect.localScale = new Vector3(s, s, 1f);
                if (t >= 1f)
                {
                    p.rect.localScale = Vector3.one;
                    p.punch = -1f;
                }
            }
        }

        // ---------- Tooltip ----------

        void ShowTooltip(Pill pill)
        {
            if (tooltip == null) return;
            hovered = pill;
            hoveredState = TooltipState(pill);
            int stacks = shownJudge != null ? shownJudge.Get(pill.status) : 0;
            string now = pill.status == StatusType.Freeze && shownJudge != null && shownJudge.IsFrozen
                ? "Now: FROZEN!"
                : "Now: " + StatusText.PillCount(pill.status, stacks, config);
            tooltip.Clear();
            tooltip.Add(pill.status, now, config);
            tooltip.ShowBeside(pill.rect, StatusTooltipView.Side.Auto);
        }

        void HideTooltip(Pill pill)
        {
            if (hovered != pill) return;
            hovered = null;
            if (tooltip != null) tooltip.Hide();
        }

        void OnDisable() => HideTooltip(hovered);

        class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            StatusRowView row;
            Pill pill;

            public void Init(StatusRowView owner, Pill target)
            {
                row = owner;
                pill = target;
            }

            public void OnPointerEnter(PointerEventData eventData) => row.ShowTooltip(pill);
            public void OnPointerExit(PointerEventData eventData) => row.HideTooltip(pill);
            void OnDisable() => row.HideTooltip(pill);
        }
    }
}
