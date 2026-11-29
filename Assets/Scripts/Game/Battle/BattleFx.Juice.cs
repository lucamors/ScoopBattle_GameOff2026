using System;
using System.Collections.Generic;

using DG.Tweening;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>Something numbers can fly into (e.g. the tip of a like bar), followed while it moves.</summary>
    public interface IFxTarget
    {
        Vector3 FxTargetPoint { get; }
    }

    /// <summary>
    /// Reward effects: numbers that pop and fly into a bar, big callouts ("LEAD!") and confetti.
    /// Tweens use DOTween and are linked to this object (killed with the scene).
    /// </summary>
    public partial class BattleFx
    {
        [Header("Flying numbers")]
        [Tooltip("Seconds a number stays where it popped before flying")]
        [SerializeField] float numberHang = 0.2f;
        [SerializeField] float numberRise = 7f;
        [SerializeField] float numberFlyDuration = 0.32f;
        [Tooltip("Scale of the pop when a number appears")]
        [SerializeField] float numberPopScale = 1.7f;

        [Header("Callouts")]
        [SerializeField] float calloutHold = 0.7f;
        [Tooltip("Sorting order of the callout layer: above the lifted winning cone and the confetti, below the hover card")]
        [SerializeField] int calloutSortingOrder = 130;

        [Header("Confetti")]
        [Tooltip("White confetti frames (BT_FxConfetti_spin_*), tinted with the colors below")]
        public Sprite[] confettiFrames;
        public Color[] confettiColors =
        {
            new Color32(0xfa, 0xd8, 0x7d, 0xff), new Color32(0xf2, 0x98, 0xa6, 0xff), new Color32(0x9a, 0xe3, 0xa8, 0xff),
            new Color32(0x8c, 0xd0, 0xe6, 0xff), new Color32(0xe8, 0x4e, 0x68, 0xff), new Color32(0xfc, 0xf6, 0xe5, 0xff),
        };
        [Tooltip("Low gravity + drag = confetti that float down slowly (terminal speed = gravity / drag)")]
        [SerializeField] float confettiGravity = 70f;
        [SerializeField] float confettiDrag = 1.9f;
        [Tooltip("Seconds a confetto lives at most (it also disappears below the screen)")]
        [SerializeField] float confettiLifetime = 8f;
        [Tooltip("Sideways flutter while falling (pixels per second)")]
        [SerializeField] float confettiFlutter = 14f;
        [Tooltip("Sorting order of the confetti layer: above the result panel, below the hover card and tooltip")]
        [SerializeField] int confettiSortingOrder = 120;

        RectTransform confettiLayer;

        class Bit
        {
            public RectTransform rect;
            public Image image;
            public Vector2 velocity;
            public float age;
            public float life;
            public float fps;
            public int frame0;
            public Color color;
        }

        readonly Stack<TMP_Text> freeNumbers = new Stack<TMP_Text>();
        readonly List<Bit> bits = new List<Bit>();
        readonly Stack<Bit> freeBits = new Stack<Bit>();

        // ---------- Numbers ----------

        /// <summary>
        /// A number pops at <paramref name="from"/>, rises a little, then flies into <paramref name="target"/>
        /// and calls <paramref name="onArrive"/>(<paramref name="arg"/>) (e.g. the bar takes the points and flashes).
        /// </summary>
        public void FlyNumber(string text, Color color, float fontSize, Vector3 from, IFxTarget target,
                              Action<int> onArrive = null, int arg = 0)
        {
            TMP_Text label = TakeNumber(text, color, fontSize);
            var rect = label.rectTransform;
            rect.position = from;
            rect.localScale = Vector3.zero;
            Vector3 hang = from + Vector3.up * numberRise;
            float progress = 0f;

            var seq = DOTween.Sequence().SetLink(gameObject);
            seq.Append(rect.DOScale(numberPopScale, 0.07f).SetEase(Ease.OutQuad));
            seq.Append(rect.DOScale(1f, 0.16f).SetEase(Ease.OutBack));
            seq.Insert(0f, rect.DOMove(hang, numberHang).SetEase(Ease.OutCubic));
            seq.AppendInterval(Mathf.Max(0f, numberHang - 0.23f) + 0.06f);
            seq.Append(DOTween.To(() => progress, v =>
            {
                progress = v;
                Vector3 to = target != null ? target.FxTargetPoint : hang;
                rect.position = Vector3.Lerp(hang, to, v) + Vector3.up * (Mathf.Sin(v * Mathf.PI) * 6f);
            }, 1f, numberFlyDuration).SetEase(Ease.InQuad));
            seq.Join(rect.DOScale(0.5f, numberFlyDuration).SetEase(Ease.InQuad));
            seq.OnComplete(() =>
            {
                ReturnNumber(label);
                onArrive?.Invoke(arg);
            });
            seq.OnKill(() => { if (label != null && label.gameObject.activeSelf) ReturnNumber(label); });
        }

        /// <summary>Big text that pops with overshoot, holds, then floats up and fades (e.g. "LEAD!").</summary>
        public void Callout(string text, Color color, float fontSize, Vector3 position, bool unscaled = false)
        {
            Callout(text, color, fontSize, position, unscaled, null, null);
        }

        /// <summary>
        /// Same, but the whole text (its pop and its float up included) stays inside <paramref name="keepInside"/>
        /// (world-space rect, e.g. the camera view at the end of a zoom).
        /// </summary>
        public void Callout(string text, Color color, float fontSize, Vector3 position, bool unscaled, Rect? keepInside)
        {
            Callout(text, color, fontSize, position, unscaled, keepInside, null);
        }

        /// <summary>
        /// Same, and the text also keeps off <paramref name="avoid"/> (world-space rect, e.g. the scoops of a cone):
        /// it goes above, beside (towards the middle of <paramref name="keepInside"/>) or below it, whichever fits.
        /// Callouts are drawn on their own layer, over everything but the hover card.
        /// <c>fx.Callout("FINAL LICK!", gold, 9f, spot + Vector3.up * 20f, true, cameraView, cone.ScoopsBounds())</c>
        /// </summary>
        public void Callout(string text, Color color, float fontSize, Vector3 position, bool unscaled, Rect? keepInside, Rect? avoid)
        {
            const float popScale = 1.5f, rise = 8f;
            TMP_Text label = TakeNumber(text, color, fontSize, CalloutLayer, freeCallouts);
            var rect = label.rectTransform;
            if (keepInside.HasValue)
            {
                const float margin = 3f;
                // measured at the pop (the biggest the text gets), in world units of the layer
                Vector2 size = label.GetPreferredValues(text);
                Vector3 scale = rect.parent.lossyScale;
                Vector2 half = new Vector2(size.x * 0.5f * popScale * Mathf.Abs(scale.x) + margin,
                                           size.y * 0.5f * popScale * Mathf.Abs(scale.y) + margin);
                position = FitCallout(position, half, rise, keepInside.Value, avoid);
            }
            // pixel art: start on whole pixels
            position.x = Mathf.Round(position.x);
            position.y = Mathf.Round(position.y);
            rect.position = position;
            rect.localScale = Vector3.zero;
            Color clear = new Color(color.r, color.g, color.b, 0f);

            var seq = DOTween.Sequence().SetLink(gameObject).SetUpdate(unscaled);
            seq.Append(rect.DOScale(popScale, 0.1f).SetEase(Ease.OutQuad));
            seq.Append(rect.DOScale(1f, 0.25f).SetEase(Ease.OutElastic));
            seq.AppendInterval(calloutHold);
            seq.Append(rect.DOMove(position + Vector3.up * rise, 0.35f).SetEase(Ease.InQuad));
            seq.Join(DOTween.To(() => label.color, c => label.color = c, clear, 0.35f));
            seq.OnComplete(() => ReturnCallout(label));
            seq.OnKill(() => { if (label != null && label.gameObject.activeSelf) ReturnCallout(label); });
        }

        // center of a text box of half size `half` that rises by `rise`: inside `inside`, off `avoid` when possible
        static Vector3 FitCallout(Vector3 wanted, Vector2 half, float rise, Rect inside, Rect? avoid)
        {
            float minX = inside.xMin + half.x, maxX = inside.xMax - half.x;
            float minY = inside.yMin + half.y, maxY = inside.yMax - half.y - rise;
            Vector3 Clamp(float x, float y) => new Vector3(
                minX <= maxX ? Mathf.Clamp(x, minX, maxX) : inside.center.x,
                minY <= maxY ? Mathf.Clamp(y, minY, maxY) : inside.center.y - rise * 0.5f,
                wanted.z);

            Vector3 plain = Clamp(wanted.x, wanted.y);
            if (!avoid.HasValue) return plain;

            const float gap = 4f;   // also covers the winning scoop swelling while it charges up
            Rect a = avoid.Value;
            bool Clear(Vector3 p) => p.x + half.x <= a.xMin - gap || p.x - half.x >= a.xMax + gap
                                  || p.y + half.y + rise <= a.yMin - gap || p.y - half.y >= a.yMax + gap;
            if (Clear(plain)) return plain;

            // towards the middle of the view first: there is room between the two cones
            bool rightFirst = a.center.x < inside.center.x;
            float right = a.xMax + gap + half.x, left = a.xMin - gap - half.x;
            Vector3 above = Clamp(wanted.x, a.yMax + gap + half.y);
            Vector3 inward = Clamp(rightFirst ? right : left, a.center.y);
            Vector3 below = Clamp(wanted.x, a.yMin - gap - half.y - rise);
            Vector3 outward = Clamp(rightFirst ? left : right, a.center.y);
            if (Clear(above)) return above;
            if (Clear(inward)) return inward;
            if (Clear(below)) return below;
            if (Clear(outward)) return outward;
            return plain;   // no room anywhere: at least inside the view, drawn over the scoops
        }

        readonly Stack<TMP_Text> freeCallouts = new Stack<TMP_Text>();
        RectTransform calloutLayer;

        // own layer on top of the root canvas: over the winning cone lifted above the dim, and over the confetti
        RectTransform CalloutLayer => calloutLayer != null ? calloutLayer : calloutLayer = CreateOverlay("CalloutLayer", calloutSortingOrder);

        void ReturnCallout(TMP_Text label)
        {
            if (label == null) return;
            label.gameObject.SetActive(false);
            freeCallouts.Push(label);
        }

        TMP_Text TakeNumber(string text, Color color, float fontSize) => TakeNumber(text, color, fontSize, layer, freeNumbers);

        TMP_Text TakeNumber(string text, Color color, float fontSize, RectTransform parent, Stack<TMP_Text> pool)
        {
            TMP_Text label;
            if (pool.Count > 0) label = pool.Pop();
            else
            {
                label = Instantiate(textTemplate, parent);
                label.raycastTarget = false;
                label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                label.textWrappingMode = TextWrappingModes.NoWrap;
            }
            label.gameObject.SetActive(true);
            label.rectTransform.SetAsLastSibling();
            label.text = text;
            label.color = color;
            label.fontSize = fontSize;
            label.richText = true;
            return label;
        }

        void ReturnNumber(TMP_Text label)
        {
            if (label == null) return;
            label.gameObject.SetActive(false);
            freeNumbers.Push(label);
        }

        // ---------- Confetti ----------

        /// <summary>
        /// Bursts confetti from a point: <paramref name="spread"/> = horizontal speed range (pixels/s),
        /// <paramref name="up"/> = upward speed range. They fall with gravity, spin and fade.
        /// </summary>
        public void Confetti(Vector3 origin, int count, Vector2 spread, Vector2 up)
        {
            if (confettiFrames == null || confettiFrames.Length == 0) return;
            for (int i = 0; i < count; i++)
            {
                Bit b = freeBits.Count > 0 ? freeBits.Pop() : CreateBit();
                b.velocity = new Vector2(UnityEngine.Random.Range(spread.x, spread.y), UnityEngine.Random.Range(up.x, up.y));
                b.age = 0f;
                b.life = confettiLifetime * UnityEngine.Random.Range(0.75f, 1.15f);
                b.fps = UnityEngine.Random.Range(8f, 16f);
                b.frame0 = UnityEngine.Random.Range(0, confettiFrames.Length);
                b.color = confettiColors.Length > 0 ? confettiColors[UnityEngine.Random.Range(0, confettiColors.Length)] : Color.white;
                b.image.color = b.color;
                b.image.sprite = confettiFrames[b.frame0];
                b.rect.gameObject.SetActive(true);
                b.rect.SetAsLastSibling();
                b.rect.position = origin + new Vector3(UnityEngine.Random.Range(-3f, 3f), UnityEngine.Random.Range(-2f, 2f), 0f);
                bits.Add(b);
            }
        }

        /// <summary>Confetti raining from the whole top edge of the screen.</summary>
        public void ConfettiRain(int count)
        {
            if (confettiFrames == null || confettiFrames.Length == 0) return;
            RectTransform area = ConfettiLayer;
            Rect r = area.rect;
            for (int i = 0; i < count; i++)
            {
                Vector3 local = new Vector3(Mathf.Lerp(r.xMin, r.xMax, UnityEngine.Random.value), r.yMax + UnityEngine.Random.Range(0f, 40f), 0f);
                Confetti(area.TransformPoint(local), 1, new Vector2(-20f, 20f), new Vector2(-20f, 5f));
            }
        }

        /// <summary>A steady rain of confetti from the top for <paramref name="duration"/> seconds (real time).</summary>
        public void ConfettiStream(float duration, float perSecond)
        {
            if (streamRoutine != null) StopCoroutine(streamRoutine);
            streamRoutine = StartCoroutine(Stream(duration, perSecond));
        }

        Coroutine streamRoutine;

        System.Collections.IEnumerator Stream(float duration, float perSecond)
        {
            float pending = 0f;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                pending += perSecond * Time.unscaledDeltaTime;
                int n = Mathf.FloorToInt(pending);
                if (n > 0)
                {
                    pending -= n;
                    ConfettiRain(n);
                }
                yield return null;
            }
            streamRoutine = null;
        }

        RectTransform topTextLayer;

        // own layer on top of the root canvas: texts over the scoops, also over the winning cone lifted in the finale
        RectTransform TopTextLayer => topTextLayer != null ? topTextLayer : topTextLayer = CreateOverlay("TopTextLayer", topTextSortingOrder);

        // own layer on top of the root canvas, so the confetti also fall over the result panel
        RectTransform ConfettiLayer => confettiLayer != null ? confettiLayer : confettiLayer = CreateOverlay("ConfettiLayer", confettiSortingOrder);

        // full-screen child of the root canvas with its own sorting order
        RectTransform CreateOverlay(string name, int sortingOrder)
        {
            var root = layer.GetComponentInParent<Canvas>().rootCanvas.transform;
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            var rect = (RectTransform)go.transform;
            rect.SetParent(root, false);
            rect.SetAsLastSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            go.layer = layer.gameObject.layer;
            var canvas = go.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerID = root.GetComponent<Canvas>().sortingLayerID;
            canvas.sortingOrder = sortingOrder;
            return rect;
        }

        Bit CreateBit()
        {
            var go = new GameObject("Confetti", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(ConfettiLayer, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(3f, 3f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return new Bit { rect = rect, image = image };
        }

        void UpdateConfetti(float dt)
        {
            float bottom = bits.Count > 0 ? ConfettiLayer.TransformPoint(new Vector3(0f, ConfettiLayer.rect.yMin - 6f, 0f)).y : 0f;
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                Bit b = bits[i];
                b.age += dt;
                if (b.age >= b.life || b.rect.position.y < bottom)
                {
                    b.rect.gameObject.SetActive(false);
                    bits.RemoveAt(i);
                    freeBits.Push(b);
                    continue;
                }
                b.velocity.y -= confettiGravity * dt;
                b.velocity *= Mathf.Max(0f, 1f - confettiDrag * dt);
                // flutter: a little sideways wobble while falling
                float wobble = Mathf.Sin((b.age + b.frame0) * 5f + b.fps) * confettiFlutter;
                b.rect.position += new Vector3((b.velocity.x + wobble) * dt, b.velocity.y * dt, 0f);
                int frame = (b.frame0 + Mathf.FloorToInt(b.age * b.fps)) % confettiFrames.Length;
                if (b.image.sprite != confettiFrames[frame]) b.image.sprite = confettiFrames[frame];
                float fade = Mathf.Clamp01((b.life - b.age) / 1f);
                Color c = b.color;
                c.a *= fade;
                b.image.color = c;
            }
        }
    }
}
