using System;
using System.Collections.Generic;

using DG.Tweening;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>What today's front page is about.</summary>
    public enum NewspaperStory
    {
        /// <summary>Battle won: one more star for the gelateria.</summary>
        StarEarned,
        /// <summary>Battle lost: one milk bottle less.</summary>
        MilkLost,
        /// <summary>Nobody won: stars and milk unchanged.</summary>
        Draw,
        /// <summary>Last milk bottle lost: the run is over.</summary>
        Closed,
        /// <summary>All stars earned: the run is won.</summary>
        Champion
    }

    /// <summary>Everything the front page shows. The view never reads game state: the caller fills this.</summary>
    [Serializable]
    public struct NewspaperData
    {
        public NewspaperStory story;
        public string playerName;
        [Tooltip("Optional: today's opponent")]
        public string rivalName;
        public int day;
        [Tooltip("Stars after today's battle (the new one included)")]
        public int stars;
        public int maxStars;
        [Tooltip("Milk bottles left after today's battle (the lost one excluded)")]
        public int milk;
        public int maxMilk;
        [Header("Scoop of the day (optional)")]
        public Sprite scoopSprite;
        public Color scoopTint;
        public string scoopName;
        public int scoopLike;
    }

    /// <summary>
    /// End of day front page ("The Daily Scoop"): spins in like an old movie newspaper, then
    /// stamps the day's change (a new star, a lost milk bottle) and the extras (EXTRA! burst,
    /// best-gelateria seal, CLOSED sign). Self-contained overlay canvas: instantiate the prefab
    /// and call <see cref="Show"/>.
    /// <code>
    /// var page = Instantiate(newspaperPrefab);
    /// page.Show(new NewspaperData { story = NewspaperStory.StarEarned, playerName = "Player0000001",
    ///                               day = 3, stars = 3, maxStars = 10, milk = 5, maxMilk = 5 },
    ///           () => session.Continue(nextStep));
    /// </code>
    /// Animations ignore the time scale (the battle may end in slow motion).
    /// </summary>
    public class NewspaperView : MonoBehaviour
    {
        [SerializeField] Graphic dim;
        [Tooltip("Page root: spins and scales in")]
        [SerializeField] RectTransform paper;

        [Header("Texts")]
        [SerializeField] TMP_Text masthead;
        [SerializeField] TMP_Text dateLabel;
        [SerializeField] TMP_Text editionLabel;
        [SerializeField] TMP_Text headline;
        [SerializeField] TMP_Text subhead;
        [SerializeField] TMP_Text statLabel;
        [SerializeField] TMP_Text statCount;
        [SerializeField] TMP_Text captionTitle;
        [SerializeField] TMP_Text captionName;

        [Header("Scoop photo")]
        [SerializeField] Image scoop;
        [SerializeField] RectTransform likeBadge;
        [SerializeField] TMP_Text likeCount;

        [Header("Stars / milk row")]
        [Tooltip("Top-left anchored box the icons are centered in")]
        [SerializeField] RectTransform statRow;
        [Tooltip("Disabled Image cloned for every icon")]
        [SerializeField] Image iconTemplate;
        [SerializeField] Sprite starFull;
        [SerializeField] Sprite starEmpty;
        [SerializeField] Sprite milkFull;
        [SerializeField] Sprite milkEmpty;
        [SerializeField] Sprite sparkle;
        [SerializeField] Sprite drop;
        [Tooltip("Tint of the milk drops (the BT_NewsMilkDrop sprite is already milk coloured)")]
        [SerializeField] Color milkColor = Color.white;

        [Header("Stickers")]
        [SerializeField] RectTransform extra;
        [SerializeField] RectTransform seal;
        [SerializeField] RectTransform sign;

        [Header("Button")]
        [SerializeField] Button button;
        [SerializeField] TMP_Text buttonLabel;

        [Header("Copy ({player} {rival} {day} {stars} {maxStars} {milk} {maxMilk} {bottles})")]
        [SerializeField] string mastheadText = "THE DAILY SCOOP";
        [SerializeField] string dateText = "DAY {day}";
        [SerializeField] string editionText = "MORNING EDITION";
        [SerializeField] string starHeadline = "{player} EARNS ANOTHER STAR!";
        [SerializeField] string starSubhead = "Judges are raving: after beating {rival}, the gelateria now shines with {stars} of {maxStars} stars.";
        [SerializeField] string milkHeadline = "NO QUALITY MILK FOR {player}!";
        [SerializeField] string milkSubhead = "The delivery never came after the loss to {rival}. Only {bottles} left in the fridge.";
        [SerializeField] string drawHeadline = "STALEMATE AT {player}'S COUNTER";
        [SerializeField] string drawSubhead = "Neither {player} nor {rival} won the judges over. No star, but the milk is safe.";
        [SerializeField] string closedHeadline = "{player} FORCED TO CLOSE!";
        [SerializeField] string closedSubhead = "Not a drop of quality milk left: the shutters come down. Time to try again!";
        [SerializeField] string championHeadline = "{player}: AMONG THE BEST GELATERIAS IN TOWN!";
        [SerializeField] string championSubhead = "{stars} stars out of {maxStars}! The whole neighbourhood lines up for a scoop.";
        [SerializeField] string noRivalText = "the rival";
        [SerializeField] string starsLabel = "STARS";
        [SerializeField] string milkLabel = "QUALITY MILK";
        [SerializeField] string bestScoopTitle = "STAR OF THE DAY";
        [SerializeField] string bravestScoopTitle = "BRAVEST SCOOP";
        [SerializeField] string nextDayButton = "NEXT DAY";
        [SerializeField] string closedButton = "TRY AGAIN";
        [SerializeField] string championButton = "MENU";
        [Tooltip("Colour of the player's name inside the headline")]
        [SerializeField] Color nameColor = new Color32(181, 45, 73, 255);

        [Header("Timing")]
        [SerializeField] float spinDuration = 0.75f;
        [Tooltip("Full turns the page makes before landing")]
        [SerializeField] int spinTurns = 2;
        [SerializeField] float iconStep = 0.05f;
        [Tooltip("Pause after the page lands before the day's change is stamped")]
        [SerializeField] float changeDelay = 0.35f;
        [SerializeField] float likeCountDuration = 0.7f;
        [SerializeField] float buttonDelay = 0.3f;

        const int StarGap = 1;
        const int MilkGap = 2;

        readonly List<Image> icons = new List<Image>();
        Action onContinue;
        float dimAlpha = 0.75f;
        Vector3 paperHome;
        bool clicked;

        void Awake()
        {
            if (dim != null) dimAlpha = dim.color.a;
            if (paper != null) paperHome = paper.localPosition;
            if (iconTemplate != null) iconTemplate.gameObject.SetActive(false);
            if (button != null) button.onClick.AddListener(Click);
        }

        void Click()
        {
            if (clicked) return;
            clicked = true;
            button.interactable = false;
            button.transform.DOPunchScale(new Vector3(-0.15f, -0.15f, 0f), 0.2f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
            onContinue?.Invoke();
        }

        public void Show(NewspaperData data, Action continueClicked)
        {
            onContinue = continueClicked;
            clicked = false;
            gameObject.SetActive(true);
            Fill(data);
            Animate(data);
        }

        // ---------- Content ----------

        void Fill(NewspaperData d)
        {
            bool won = d.story == NewspaperStory.StarEarned || d.story == NewspaperStory.Champion;
            bool usesMilk = d.story == NewspaperStory.MilkLost || d.story == NewspaperStory.Closed;

            Set(masthead, Format(mastheadText, d, false));
            Set(dateLabel, Format(dateText, d, false));
            Set(editionLabel, Format(editionText, d, false));
            Set(headline, Format(Pick(d.story, starHeadline, milkHeadline, drawHeadline, closedHeadline, championHeadline), d, true));
            Set(subhead, Format(Pick(d.story, starSubhead, milkSubhead, drawSubhead, closedSubhead, championSubhead), d, false));

            Set(statLabel, usesMilk ? milkLabel : starsLabel);
            Set(statCount, usesMilk ? $"{Mathf.Max(0, d.milk)}/{d.maxMilk}" : $"{Mathf.Max(0, d.stars)}/{d.maxStars}");

            bool hasScoop = d.scoopSprite != null || !string.IsNullOrEmpty(d.scoopName);
            if (scoop != null)
            {
                scoop.sprite = d.scoopSprite;
                scoop.color = d.scoopSprite != null ? Color.white : d.scoopTint;
                scoop.enabled = hasScoop;
            }
            if (likeBadge != null) likeBadge.gameObject.SetActive(hasScoop);
            Set(likeCount, "+0");
            Set(captionTitle, hasScoop ? (won ? bestScoopTitle : bravestScoopTitle) : "");
            Set(captionName, hasScoop ? Clean(d.scoopName) : "");

            if (buttonLabel != null)
                buttonLabel.text = d.story == NewspaperStory.Closed ? closedButton
                                 : d.story == NewspaperStory.Champion ? championButton
                                 : nextDayButton;

            if (extra != null) extra.gameObject.SetActive(false);
            if (seal != null) seal.gameObject.SetActive(false);
            if (sign != null) sign.gameObject.SetActive(false);
            BuildRow(d);
        }

        static string Pick(NewspaperStory s, string star, string milk, string draw, string closed, string champion)
        {
            switch (s)
            {
                case NewspaperStory.StarEarned: return star;
                case NewspaperStory.MilkLost: return milk;
                case NewspaperStory.Closed: return closed;
                case NewspaperStory.Champion: return champion;
                default: return draw;
            }
        }

        string Format(string template, NewspaperData d, bool highlightName)
        {
            string player = Clean(d.playerName);
            if (string.IsNullOrEmpty(player)) player = "PLAYER";
            if (highlightName) player = $"<color=#{ColorUtility.ToHtmlStringRGB(nameColor)}>{player}</color>";
            string rival = Clean(d.rivalName);
            if (string.IsNullOrEmpty(rival)) rival = noRivalText;
            int milk = Mathf.Max(0, d.milk);
            return (template ?? "")
                .Replace("{player}", player)
                .Replace("{rival}", rival)
                .Replace("{day}", d.day.ToString())
                .Replace("{stars}", Mathf.Max(0, d.stars).ToString())
                .Replace("{maxStars}", d.maxStars.ToString())
                .Replace("{milk}", milk.ToString())
                .Replace("{maxMilk}", d.maxMilk.ToString())
                .Replace("{bottles}", milk == 1 ? "1 bottle" : $"{milk} bottles");
        }

        /// <summary>Names come from other players: no rich text tags.</summary>
        static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "").Replace(">", "").Trim();

        static void Set(TMP_Text label, string text)
        {
            if (label != null) label.text = text;
        }

        // ---------- Stars / milk row ----------

        /// <summary>Index of the icon that changes today (-1 = none).</summary>
        int changedIcon;

        void BuildRow(NewspaperData d)
        {
            foreach (var img in icons)
                if (img != null) Destroy(img.gameObject);
            icons.Clear();
            changedIcon = -1;
            if (statRow == null || iconTemplate == null) return;

            bool usesMilk = d.story == NewspaperStory.MilkLost || d.story == NewspaperStory.Closed;
            int total = Mathf.Max(0, usesMilk ? d.maxMilk : d.maxStars);
            int filled = Mathf.Clamp(usesMilk ? d.milk : d.stars, 0, total);
            Sprite full = usesMilk ? milkFull : starFull;
            Sprite empty = usesMilk ? milkEmpty : starEmpty;
            if (total == 0 || full == null) return;

            if (d.story == NewspaperStory.StarEarned || d.story == NewspaperStory.Champion)
                changedIcon = filled - 1;           // the star earned today
            else if (usesMilk && filled < total)
                changedIcon = filled;               // the bottle lost today

            int w = Mathf.RoundToInt(full.rect.width), h = Mathf.RoundToInt(full.rect.height);
            int step = w + (usesMilk ? MilkGap : StarGap);
            int rowW = total * step - (step - w);
            Vector2 box = statRow.rect.size;
            int left = Mathf.FloorToInt((box.x - rowW) / 2f);
            int top = Mathf.FloorToInt((box.y - h) / 2f);
            for (int i = 0; i < total; i++)
            {
                Image img = Instantiate(iconTemplate, statRow);
                img.gameObject.SetActive(true);
                img.name = (usesMilk ? "Milk" : "Star") + (i + 1);
                // the changing icon starts in yesterday's state
                bool on = i < filled;
                if (i == changedIcon) on = usesMilk;
                img.sprite = on ? full : empty;
                var rt = img.rectTransform;
                rt.sizeDelta = new Vector2(w, h);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                // bottles pivot on their base (they wobble); stars on their centre. Edges stay on whole pixels.
                rt.pivot = usesMilk ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(left + i * step + w / 2f, usesMilk ? -(top + h) : -(top + h / 2f));
                rt.localScale = Vector3.zero;
                icons.Add(img);
            }
        }

        // ---------- Animation ----------

        void Animate(NewspaperData d)
        {
            DOTween.Kill(this);
            var seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).SetTarget(this);

            if (dim != null)
            {
                var c = dim.color;
                c.a = 0f;
                dim.color = c;
                c.a = dimAlpha;
                seq.Insert(0f, DOTween.To(() => dim.color, v => dim.color = v, c, 0.3f));
            }
            if (button != null)
            {
                button.interactable = false;
                button.transform.localScale = Vector3.zero;
            }

            // 1. the page spins in and slams flat
            if (paper != null)
            {
                paper.localScale = Vector3.one * 0.08f;
                paper.localEulerAngles = new Vector3(0f, 0f, 360f * spinTurns + 25f);
                seq.Insert(0f, paper.DOScale(1f, spinDuration).SetEase(Ease.OutCubic));
                seq.Insert(0f, paper.DOLocalRotate(Vector3.zero, spinDuration, RotateMode.FastBeyond360).SetEase(Ease.OutCubic));
                seq.Insert(spinDuration, paper.DOPunchScale(new Vector3(0.06f, 0.06f, 0f), 0.25f, 6, 0.6f));
                seq.InsertCallback(spinDuration, () => Shake(0.25f, 3f));
            }
            float t = spinDuration + 0.1f;

            // 2. the stars / bottles line up
            for (int i = 0; i < icons.Count; i++)
            {
                seq.Insert(t, icons[i].rectTransform.DOScale(1f, 0.22f).SetEase(Ease.OutBack, 2.5f));
                t += iconStep;
            }
            t += 0.2f;

            // 3. today's change
            t += changeDelay;
            if (changedIcon >= 0 && changedIcon < icons.Count)
            {
                if (d.story == NewspaperStory.MilkLost || d.story == NewspaperStory.Closed) LoseBottle(seq, t, icons[changedIcon]);
                else EarnStar(seq, t, icons[changedIcon]);
                t += 0.55f;
            }

            // 4. stickers
            if (d.story == NewspaperStory.StarEarned && extra != null) { Stamp(seq, t, extra, 2.2f); t += 0.3f; }
            if (d.story == NewspaperStory.Champion && seal != null) { Stamp(seq, t, seal, 3f); t += 0.4f; }
            if (d.story == NewspaperStory.Closed && sign != null) { HangSign(seq, t); t += 0.5f; }

            // 5. the scoop of the day counts its Like
            if (likeBadge != null && likeBadge.gameObject.activeSelf)
            {
                int counted = 0;
                likeBadge.localScale = Vector3.zero;
                seq.Insert(t, likeBadge.DOScale(1f, 0.25f).SetEase(Ease.OutBack, 2f));
                if (likeCount != null)
                {
                    seq.Insert(t + 0.1f, DOTween.To(() => counted, v =>
                    {
                        counted = v;
                        likeCount.text = "+" + v;
                    }, Mathf.Max(0, d.scoopLike), likeCountDuration).SetEase(Ease.OutCubic));
                    seq.Insert(t + 0.1f + likeCountDuration, likeCount.transform.DOPunchScale(new Vector3(0.4f, 0.4f, 0f), 0.3f, 6, 0.5f));
                }
                t += 0.4f;
            }

            // 6. the button
            if (button != null)
            {
                t += buttonDelay;
                seq.Insert(t, button.transform.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2f));
                seq.InsertCallback(t + 0.15f, () => button.interactable = !clicked);
            }

            // idle: the EXTRA! sticker keeps wiggling
            if (d.story == NewspaperStory.StarEarned && extra != null)
                seq.OnComplete(() => extra.DOLocalRotate(new Vector3(0f, 0f, 6f), 0.5f).From(new Vector3(0f, 0f, -6f))
                                          .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject));
        }

        void EarnStar(Sequence seq, float t, Image star)
        {
            var rt = star.rectTransform;
            seq.InsertCallback(t, () =>
            {
                star.sprite = starFull;
                rt.localScale = Vector3.one * 3f;
                Burst(rt, sparkle, Color.white, 7, 14f, false);
                Shake(0.2f, 2f);
            });
            seq.Insert(t, rt.DOScale(1f, 0.3f).SetEase(Ease.InQuad));
            seq.Insert(t + 0.3f, rt.DOPunchScale(new Vector3(0.5f, 0.5f, 0f), 0.3f, 7, 0.5f));
        }

        void LoseBottle(Sequence seq, float t, Image bottle)
        {
            var rt = bottle.rectTransform;
            seq.Insert(t, rt.DOPunchRotation(new Vector3(0f, 0f, 25f), 0.35f, 8, 0.6f));
            seq.InsertCallback(t + 0.35f, () =>
            {
                bottle.sprite = milkEmpty;
                Burst(rt, drop, milkColor, 5, 10f, true);
            });
            seq.Insert(t + 0.35f, rt.DOPunchScale(new Vector3(0.35f, -0.3f, 0f), 0.3f, 6, 0.5f));
        }

        void Stamp(Sequence seq, float t, RectTransform sticker, float from)
        {
            seq.InsertCallback(t, () =>
            {
                sticker.gameObject.SetActive(true);
                sticker.localScale = Vector3.one * from;
                sticker.localEulerAngles = Vector3.zero;
            });
            seq.Insert(t, sticker.DOScale(1f, 0.22f).SetEase(Ease.InQuad));
            seq.InsertCallback(t + 0.22f, () =>
            {
                Shake(0.22f, 3f);
                Burst(sticker, sparkle, Color.white, 6, 22f, false);
            });
            seq.Insert(t + 0.22f, sticker.DOPunchScale(new Vector3(0.15f, 0.15f, 0f), 0.25f, 6, 0.5f));
        }

        void HangSign(Sequence seq, float t)
        {
            Vector2 home = sign.anchoredPosition;
            seq.InsertCallback(t, () =>
            {
                sign.gameObject.SetActive(true);
                sign.anchoredPosition = home + new Vector2(0f, 70f);
                sign.localEulerAngles = new Vector3(0f, 0f, 20f);
            });
            seq.Insert(t, DOTween.To(() => sign.anchoredPosition, v => sign.anchoredPosition = v, home, 0.3f).SetEase(Ease.InQuad));
            // pendulum: swings on its nail and settles
            seq.Insert(t + 0.3f, sign.DOLocalRotate(Vector3.zero, 1.1f).SetEase(Ease.OutElastic, 1.2f, 0.35f));
            seq.InsertCallback(t + 0.3f, () =>
            {
                Shake(0.2f, 2f);
            });
        }

        /// <summary>Shakes the page; overlapping shakes always end back on its resting place.</summary>
        void Shake(float duration, float strength)
        {
            if (paper == null) return;
            paper.DOKill(true);
            paper.localPosition = paperHome;
            paper.DOShakePosition(duration, new Vector3(strength, strength, 0f), 20, 90f, true)
                 .SetUpdate(true).SetLink(gameObject).OnComplete(() => paper.localPosition = paperHome);
        }

        /// <summary>Little bits (sparkles or milk drops) flying out of a point of the page.</summary>
        void Burst(RectTransform at, Sprite sprite, Color tint, int count, float radius, bool fall)
        {
            if (sprite == null || paper == null) return;
            Vector3 centre = paper.InverseTransformPoint(at.TransformPoint(at.rect.center));
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Bit", typeof(RectTransform), typeof(Image));
                var img = go.GetComponent<Image>();
                img.sprite = sprite;
                img.color = tint;
                img.raycastTarget = false;
                var rt = (RectTransform)go.transform;
                rt.SetParent(paper, false);
                // NOTE: sized from the sprite, not SetNativeSize(): before it has a canvas it assumes 100 px per unit (100x too big)
                rt.sizeDelta = sprite.rect.size;
                rt.localPosition = centre;
                float a = (i + 0.5f) / count * Mathf.PI * 2f + UnityEngine.Random.Range(-0.3f, 0.3f);
                Vector3 to = centre + new Vector3(Mathf.Cos(a), fall ? Mathf.Abs(Mathf.Sin(a)) * 0.5f : Mathf.Sin(a), 0f) * radius;
                if (fall) to += new Vector3(0f, -radius * 1.4f, 0f);
                float dur = fall ? 0.55f : 0.45f;
                var s = DOTween.Sequence().SetUpdate(true).SetLink(go);
                s.Append(rt.DOLocalMove(to, dur).SetEase(fall ? Ease.InQuad : Ease.OutCubic));
                s.Join(DOTween.To(() => img.color, v => img.color = v, new Color(tint.r, tint.g, tint.b, 0f), dur).SetEase(Ease.InQuad));
                s.OnComplete(() => Destroy(go));
            }
        }
    }
}
