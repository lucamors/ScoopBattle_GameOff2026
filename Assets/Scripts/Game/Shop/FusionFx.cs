using System.Collections.Generic;

using DG.Tweening;

using ScoopBattle.Audio;
using ScoopBattle.Core;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Shop fusion show. For each fusion of a purchase (chains play one after the other):
    /// 1. the merged copies appear as round scoops on their slots (the bought one at the case or drop point),
    ///    hop and fly in a curve into the target, leaving sparkles; every arrival pops with a rising note;
    /// 2. a short hold, then the IMPACT: star flash, two shockwaves, a burst of sparkles and flavor confetti,
    ///    camera shake, the new scoop bounces in and a "LV 2!" label pops above it.
    /// Everything lives on <see cref="layer"/> (its own canvas, above the scoops, never blocks the pointer);
    /// templates and sprites are set in the scene. Tweens use DOTween, linked to this object.
    /// </summary>
    /// <example>
    /// <code>
    /// fusionFx.Init(controller);              // once (ShopController.Awake)
    /// fusionFx.SetBuyOrigin(caseWorldPos, target);   // right before ShopService.Buy
    /// service.Fused += fusionFx.Enqueue;      // plays at the end of the frame, after the slots repaint
    /// </code>
    /// </example>
    public class FusionFx : MonoBehaviour
    {
        [Header("Scene")]
        [Tooltip("Full-canvas layer holding every effect (Canvas with override sorting, CanvasGroup that ignores the pointer)")]
        [SerializeField] RectTransform layer;
        [Tooltip("Inactive 20x20 Image, cloned for the flying scoops")]
        [SerializeField] Image ghostTemplate;
        [Tooltip("Inactive Image, cloned for sparkles and confetti")]
        [SerializeField] Image bitTemplate;
        [Tooltip("Inactive 39x39 Image, cloned for the shockwaves and the flash")]
        [SerializeField] Image waveTemplate;
        [Tooltip("Inactive label for \"LV 2!\"")]
        [SerializeField] TMP_Text levelLabelTemplate;
        [SerializeField] int sortingOrder = 90;

        [Header("Sprites")]
        [SerializeField] Sprite[] ringFrames;
        [SerializeField] Sprite[] flashFrames;
        [Tooltip("Gold sparkle frames (BT_FxSparkle_twinkle_*), not tinted")]
        [SerializeField] Sprite[] sparkleFrames;
        [Tooltip("White confetti frames (BT_FxConfetti_spin_*), tinted with the flavor and the palette")]
        [SerializeField] Sprite[] confettiFrames;
        [Tooltip("Round scoop used when a flavor has no sprite (tinted with the flavor color)")]
        [SerializeField] Sprite fallbackScoop;

        [Header("Colors")]
        [SerializeField] Color gold = new Color32(0xfa, 0xd8, 0x7d, 0xff);
        [SerializeField] Color panna = new Color32(0xfc, 0xf6, 0xe5, 0xff);
        [SerializeField] Color pink = new Color32(0xf2, 0x98, 0xa6, 0xff);

        [Header("Gather")]
        [SerializeField] float appearDuration = 0.14f;
        [Tooltip("Pixels the copies hop up before flying")]
        [SerializeField] float hop = 5f;
        [SerializeField] float hopDuration = 0.12f;
        [SerializeField] float flyDuration = 0.36f;
        [Tooltip("Seconds between two copies taking off")]
        [SerializeField] float flyStagger = 0.09f;
        [Tooltip("Sideways bend of the flight (pixels at mid-way)")]
        [SerializeField] float curve = 14f;
        [SerializeField] float trailInterval = 0.035f;

        [Header("Impact")]
        [Tooltip("Tiny pause before the impact (it reads as a hit)")]
        [SerializeField] float hitPause = 0.07f;
        [SerializeField] int burstBits = 14;
        [Tooltip("Extra bits for each level above 2")]
        [SerializeField] int burstBitsPerLevel = 8;
        [SerializeField] Vector2 burstSpeed = new Vector2(55f, 120f);
        [SerializeField] float bitGravity = 140f;
        [SerializeField] float bitDrag = 3.2f;
        [SerializeField] Vector2 bitLife = new Vector2(0.45f, 0.8f);
        [SerializeField] float ringFrameTime = 0.055f;
        [SerializeField] float cardPopScale = 1.5f;
        [SerializeField] float shakeStrength = 1.5f;
        [SerializeField] float labelRise = 9f;
        [SerializeField] float labelHold = 0.55f;
        [Tooltip("Pause after an impact before the next chained fusion starts")]
        [SerializeField] float chainPause = 0.25f;

        [Header("Audio (optional)")]
        [SerializeField] AudioSource audioSource;
        [Tooltip("Played on each arrival, pitch rising")]
        [SerializeField] AudioClip arriveClip;
        [SerializeField] AudioClip impactClip;
        [SerializeField] float arrivePitchStep = 0.12f;

        // ---------- state ----------

        class Bit
        {
            public RectTransform rect;
            public Image image;
            public Vector2 pos;
            public Vector2 velocity;
            public float age, life, fps;
            public Sprite[] frames;
            public int frame0;
            public float spin;
        }

        ShopController controller;
        readonly List<FusionEvent> pending = new List<FusionEvent>(4);
        readonly Dictionary<SlotRef, Image> held = new Dictionary<SlotRef, Image>();
        readonly Dictionary<Transform, Vector3> cardScales = new Dictionary<Transform, Vector3>();
        readonly Stack<Image> freeGhosts = new Stack<Image>();
        readonly Stack<Image> freeWaves = new Stack<Image>();
        readonly Stack<TMP_Text> freeLabels = new Stack<TMP_Text>();
        readonly List<Bit> bits = new List<Bit>(64);
        readonly Stack<Bit> freeBits = new Stack<Bit>(64);
        readonly Vector3[] corners = new Vector3[4];
        Vector3? buyOrigin;
        Sequence show;
        Sequence labelShow;
        Tween shake;
        Vector3 cameraRest;
        Transform shakenCamera;

        public bool IsPlaying => show != null && show.IsActive();

        void Awake()
        {
            ghostTemplate.gameObject.SetActive(false);
            bitTemplate.gameObject.SetActive(false);
            waveTemplate.gameObject.SetActive(false);
            levelLabelTemplate.gameObject.SetActive(false);
            foreach (var g in layer.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }

        void OnEnable()
        {
            var canvas = layer.GetComponent<Canvas>();
            if (canvas == null) return;
            canvas.overrideSorting = true;
            canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            canvas.sortingOrder = sortingOrder;
        }

        void OnDisable()
        {
            show?.Kill(true);
            StopShake();
        }

        public void Init(ShopController owner) => controller = owner;

        /// <summary>
        /// Where the copy being bought comes from (shop case, or the drop point of a drag) and the slot it is bought into.
        /// Call right before ShopService.Buy: if the copy gets placed and then fused, it flies from there.
        /// </summary>
        public void SetBuyOrigin(Vector3 world, SlotRef target)
        {
            buyOrigin = world;
            placedSlot = target;
        }

        SlotRef? placedSlot;

        public void Enqueue(FusionEvent e) => pending.Add(e);

        // the state already changed and the slots were repainted: play what this purchase fused
        void LateUpdate()
        {
            if (pending.Count > 0) Play();
            UpdateBits(Time.deltaTime);
        }

        // ---------- Show ----------

        void Play()
        {
            // a new purchase while a show runs: finish it at once (cards back to normal)
            if (IsPlaying) show.Complete(true);
            ClearHeld();

            var events = new List<FusionEvent>(pending);
            pending.Clear();
            Vector3? origin = buyOrigin;
            SlotRef? placed = placedSlot;
            buyOrigin = null;
            placedSlot = null;

            // hide the final scoops of every target: they appear at their impact
            for (int i = 0; i < events.Count; i++) HideCard(events[i].Target);

            // copies that existed before the purchase stand on their slots right away
            // (their cards vanished with the repaint); the copy just placed comes from the buy origin
            for (int k = 0; k < events.Count; k++)
            {
                var e = events[k];
                for (int j = 0; j < e.Consumed.Count; j++)
                {
                    SlotRef s = e.Consumed[j];
                    if (held.ContainsKey(s) || IsEarlierTarget(events, k, s)) continue;
                    bool justPlaced = k == 0 && !e.IncludesBoughtCopy && origin.HasValue && placed.HasValue && s == placed.Value;
                    var ghost = TakeGhost(e.Result.Data);
                    held[s] = ghost;
                    if (justPlaced) ghost.rectTransform.anchoredPosition = Snap(ToLayer(origin.Value));
                    else ghost.rectTransform.anchoredPosition = SlotPos(s);
                }
            }

            show = DOTween.Sequence().SetLink(gameObject);
            for (int k = 0; k < events.Count; k++)
            {
                bool last = k == events.Count - 1;
                AppendFusion(show, events[k], k == 0 ? origin : null, NeededLater(events, k), last);
                if (!last) show.AppendInterval(chainPause);
            }
            show.OnKill(() =>
            {
                ClearHeld();
                RestoreCards();
            });
        }

        void AppendFusion(Sequence seq, FusionEvent e, Vector3? origin, bool resultNeededLater, bool last)
        {
            Vector2 target = SlotPos(e.Target);
            var flyers = new List<Image>(e.Consumed.Count + 1);
            Image receiver = null;
            for (int j = 0; j < e.Consumed.Count; j++)
            {
                if (!held.TryGetValue(e.Consumed[j], out var g)) continue;
                held.Remove(e.Consumed[j]);
                if (e.Consumed[j] == e.Target && !IsAway(g, target)) receiver = g;
                else flyers.Add(g);
            }
            if (e.IncludesBoughtCopy)
            {
                var bought = TakeGhost(e.Result.Data);
                bought.rectTransform.anchoredPosition = origin.HasValue ? Snap(ToLayer(origin.Value)) : target;
                bought.rectTransform.localScale = Vector3.zero;
                flyers.Add(bought);
            }

            float start = seq.Duration();

            // everyone pops in (the bought copy grows from nothing, the others squash a little)
            foreach (var g in flyers) AppendAppear(seq, g, start);
            if (receiver != null) AppendAppear(seq, receiver, start);

            // hop + curved flight into the target, staggered; each arrival punches the receiver
            float t0 = start + appearDuration;
            Tween receiverPunch = null;
            for (int i = 0; i < flyers.Count; i++)
            {
                var g = flyers[i];
                float t = t0 + i * flyStagger;
                var rt = g.rectTransform;
                Vector2 from = Vector2.zero;
                seq.InsertCallback(t, () => from = rt.anchoredPosition);
                seq.Insert(t, rt.DOLocalMoveY(hop, hopDuration).SetRelative().SetEase(Ease.OutQuad));
                float side = (i % 2 == 0 ? 1f : -1f) * curve;
                float progress = 0f;
                float nextTrail = 0f;
                seq.Insert(t + hopDuration, DOTween.To(() => progress, v =>
                {
                    progress = v;
                    Vector2 a = from + Vector2.up * hop;
                    Vector2 dir = target - a;
                    Vector2 normal = new Vector2(-dir.y, dir.x).normalized;
                    Vector2 p = Vector2.Lerp(a, target, v) + normal * (Mathf.Sin(v * Mathf.PI) * side);
                    rt.anchoredPosition = Snap(p);
                    rt.localEulerAngles = new Vector3(0f, 0f, -side * 1.6f * Mathf.Sin(v * Mathf.PI));
                    rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, v);
                    if (v >= nextTrail)
                    {
                        nextTrail = v + trailInterval / flyDuration;
                        SpawnTrail(p);
                    }
                }, 1f, flyDuration).SetEase(Ease.InCubic));
                int note = i;
                seq.InsertCallback(t + hopDuration + flyDuration, () =>
                {
                    ReturnGhost(g);
                    Play(arriveClip, 1f + note * arrivePitchStep, 0.8f);
                    SpawnSparkles(target, 3, 25f, 55f);
                    if (receiver != null)
                    {
                        // the receiver swells a bit more with every copy it swallows
                        receiverPunch?.Kill();
                        receiver.rectTransform.localScale = Vector3.one * (1.15f + 0.07f * note);
                        receiverPunch = receiver.rectTransform.DOScale(1.03f + 0.07f * note, 0.12f)
                            .SetEase(Ease.OutQuad).SetLink(gameObject);
                    }
                });
            }

            // a beat of tension (the receiver trembles), then the impact
            float arrived = flyers.Count > 0 ? t0 + (flyers.Count - 1) * flyStagger + hopDuration + flyDuration : t0;
            if (receiver != null)
                seq.Insert(arrived, receiver.rectTransform.DOShakeRotation(hitPause, new Vector3(0f, 0f, 14f), 30, 90f, false));
            float impact = arrived + hitPause;
            seq.InsertCallback(impact, () =>
            {
                if (receiver != null) ReturnGhost(receiver);
                Impact(e, target, resultNeededLater);
            });
            // the sequence lasts until the label is gone (only the last fusion waits for it)
            seq.InsertCallback(impact + (last ? appearDuration + labelHold + 0.4f : 0.05f), () => { });
        }

        void AppendAppear(Sequence seq, Image g, float at)
        {
            var rt = g.rectTransform;
            if (rt.localScale.x < 0.01f)
                seq.Insert(at, rt.DOScale(1f, appearDuration).SetEase(Ease.OutBack));
            else
                seq.Insert(at, rt.DOPunchScale(new Vector3(0.25f, -0.2f, 0f), appearDuration, 6, 0.5f));
        }

        void Impact(FusionEvent e, Vector2 at, bool resultNeededLater)
        {
            int level = e.Result.Level;
            Color flavor = e.Result.Data.color;
            Color light = Color.Lerp(flavor, Color.white, 0.45f);

            Play(impactClip, level >= 3 ? 0.95f : 1.1f, 1f);
            Wave(flashFrames, at, Color.white, 0f, ringFrameTime * 1.2f);
            Wave(ringFrames, at, light, 0f, ringFrameTime);
            Wave(ringFrames, at, gold, ringFrameTime * 1.5f, ringFrameTime * 1.2f);
            if (level >= 3) Wave(ringFrames, at, pink, ringFrameTime * 3f, ringFrameTime * 1.4f);

            int count = burstBits + Mathf.Max(0, level - 2) * burstBitsPerLevel;
            for (int i = 0; i < count; i++)
            {
                bool sparkle = i % 3 == 0;
                var frames = sparkle ? sparkleFrames : confettiFrames;
                Color c = sparkle ? Color.white : PickConfetti(i, flavor, light);
                float angle = (i + Random.value * 0.6f) / count * Mathf.PI * 2f;
                float speed = Random.Range(burstSpeed.x, burstSpeed.y) * (level >= 3 ? 1.2f : 1f);
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                SpawnBit(frames, c, at + dir * 4f, dir * speed + Vector2.up * 30f, Random.Range(bitLife.x, bitLife.y));
            }

            Shake(level >= 3 ? shakeStrength * 1.8f : shakeStrength);

            if (resultNeededLater)
            {
                // the result takes part in the next fusion of the chain: it waits on its slot as a round scoop
                var g = TakeGhost(e.Result.Data);
                g.rectTransform.anchoredPosition = at;
                g.rectTransform.localScale = Vector3.zero;
                g.rectTransform.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetLink(gameObject);
                held[e.Target] = g;
            }
            else PopCard(e.Target);

            Label($"LV {level}!", level >= 3 ? pink : gold, at + Vector2.up * 12f);
        }

        Color PickConfetti(int i, Color flavor, Color light)
        {
            switch (i % 4)
            {
                case 0: return flavor;
                case 1: return light;
                case 2: return gold;
                default: return panna;
            }
        }

        // ---------- Cards ----------

        void HideCard(SlotRef slot)
        {
            var card = controller != null ? controller.CardAt(slot) : null;
            if (card == null) return;
            var t = card.transform;
            if (!cardScales.ContainsKey(t)) cardScales[t] = t.localScale;
            t.DOKill();
            t.localScale = Vector3.zero;
        }

        void PopCard(SlotRef slot)
        {
            var card = controller != null ? controller.CardAt(slot) : null;
            if (card == null) return;
            var t = card.transform;
            Vector3 rest = cardScales.TryGetValue(t, out var s) ? s : Vector3.one;
            cardScales.Remove(t);
            t.DOKill();
            t.localScale = rest * 0.2f;
            DOTween.Sequence().SetLink(card.gameObject)
                .Append(t.DOScale(rest * cardPopScale, 0.08f).SetEase(Ease.OutQuad))
                .Append(t.DOScale(rest, 0.45f).SetEase(Ease.OutElastic))
                .OnKill(() => { if (t != null) t.localScale = rest; });
        }

        void RestoreCards()
        {
            foreach (var pair in cardScales)
                if (pair.Key != null)
                {
                    pair.Key.DOKill();
                    pair.Key.localScale = pair.Value;
                }
            cardScales.Clear();
        }

        // ---------- Pieces ----------

        Image TakeGhost(ScoopData data)
        {
            var g = freeGhosts.Count > 0 ? freeGhosts.Pop() : Instantiate(ghostTemplate, layer);
            g.sprite = data.sprite != null ? data.sprite : fallbackScoop;
            g.color = data.sprite != null ? Color.white : data.color;
            var rt = g.rectTransform;
            rt.localScale = Vector3.one;
            rt.localEulerAngles = Vector3.zero;
            rt.SetAsLastSibling();
            g.gameObject.SetActive(true);
            return g;
        }

        void ReturnGhost(Image g)
        {
            if (g == null || !g.gameObject.activeSelf) return;
            g.rectTransform.DOKill();
            g.gameObject.SetActive(false);
            freeGhosts.Push(g);
        }

        void ClearHeld()
        {
            foreach (var g in held.Values) ReturnGhost(g);
            held.Clear();
        }

        // flipbook of a 39x39 sprite set (shockwave, flash) centered on a point
        void Wave(Sprite[] frames, Vector2 at, Color color, float delay, float frameTime)
        {
            if (frames == null || frames.Length == 0) return;
            var w = freeWaves.Count > 0 ? freeWaves.Pop() : Instantiate(waveTemplate, layer);
            w.rectTransform.anchoredPosition = at;
            w.rectTransform.SetAsLastSibling();
            w.color = color;
            w.sprite = frames[0];
            w.gameObject.SetActive(false);
            int frame = -1;
            DOTween.To(() => frame, v =>
            {
                if (v == frame) return;
                frame = v;
                if (v >= frames.Length)
                {
                    w.gameObject.SetActive(false);
                    return;
                }
                w.sprite = frames[v];
                w.gameObject.SetActive(true);
            }, frames.Length, frameTime * frames.Length).SetEase(Ease.Linear).SetDelay(delay).SetLink(gameObject)
                .OnKill(() =>
                {
                    if (w == null) return;
                    w.gameObject.SetActive(false);
                    freeWaves.Push(w);
                });
        }

        void Label(string text, Color color, Vector2 at)
        {
            // a chained fusion: the previous label makes room for the new one
            if (labelShow != null && labelShow.IsActive()) labelShow.Kill();
            var l = freeLabels.Count > 0 ? freeLabels.Pop() : Instantiate(levelLabelTemplate, layer);
            l.text = text;
            l.color = color;
            var rt = l.rectTransform;
            rt.anchoredPosition = Snap(at);
            rt.localScale = Vector3.zero;
            rt.SetAsLastSibling();
            l.alpha = 1f;
            l.gameObject.SetActive(true);
            labelShow = DOTween.Sequence().SetLink(gameObject)
                .Append(rt.DOScale(1.6f, 0.08f).SetEase(Ease.OutQuad))
                .Append(rt.DOScale(1f, 0.3f).SetEase(Ease.OutElastic))
                .Join(rt.DOPunchRotation(new Vector3(0f, 0f, 12f), 0.35f, 8, 0.6f))
                .AppendInterval(labelHold)
                .Append(rt.DOLocalMoveY(labelRise, 0.4f).SetRelative().SetEase(Ease.InQuad))
                .Join(DOTween.To(() => l.alpha, a => l.alpha = a, 0f, 0.4f).SetEase(Ease.InQuad))
                .OnKill(() =>
                {
                    if (l == null) return;
                    l.gameObject.SetActive(false);
                    rt.localEulerAngles = Vector3.zero;
                    freeLabels.Push(l);
                });
        }

        void SpawnTrail(Vector2 at)
        {
            var jitter = new Vector2(Random.Range(-3f, 3f), Random.Range(-3f, 3f));
            SpawnBit(sparkleFrames, Color.white, at + jitter, new Vector2(Random.Range(-10f, 10f), Random.Range(5f, 20f)),
                     Random.Range(0.25f, 0.4f));
        }

        void SpawnSparkles(Vector2 at, int count, float minSpeed, float maxSpeed)
        {
            for (int i = 0; i < count; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                var v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(minSpeed, maxSpeed);
                SpawnBit(sparkleFrames, Color.white, at, v, Random.Range(0.25f, 0.4f));
            }
        }

        // ---------- Bits (sparkles, confetti): pooled, simulated by hand ----------

        void SpawnBit(Sprite[] frames, Color color, Vector2 pos, Vector2 velocity, float life)
        {
            if (frames == null || frames.Length == 0) return;
            Bit b;
            if (freeBits.Count > 0) b = freeBits.Pop();
            else
            {
                var img = Instantiate(bitTemplate, layer);
                b = new Bit { image = img, rect = img.rectTransform };
            }
            b.frames = frames;
            b.frame0 = Random.Range(0, frames.Length);
            b.fps = Random.Range(10f, 16f);
            b.pos = pos;
            b.velocity = velocity;
            b.age = 0f;
            b.life = life;
            b.spin = Random.value < 0.5f ? -1f : 1f;
            b.image.color = color;
            b.image.sprite = frames[b.frame0];
            b.image.SetNativeSize();
            b.rect.anchoredPosition = Snap(pos);
            b.rect.localScale = Vector3.one;
            b.rect.SetAsLastSibling();
            b.image.gameObject.SetActive(true);
            bits.Add(b);
        }

        void UpdateBits(float dt)
        {
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.age += dt;
                if (b.age >= b.life)
                {
                    b.image.gameObject.SetActive(false);
                    bits.RemoveAt(i);
                    freeBits.Push(b);
                    continue;
                }
                b.velocity *= Mathf.Max(0f, 1f - bitDrag * dt);
                b.velocity.y -= bitGravity * dt;
                b.pos += b.velocity * dt;
                b.rect.anchoredPosition = Snap(b.pos);
                int f = (b.frame0 + (int)(b.age * b.fps)) % b.frames.Length;
                b.image.sprite = b.frames[f];
                // shrink away in the last third of the life
                float k = Mathf.Clamp01((b.life - b.age) / (b.life * 0.33f));
                b.rect.localScale = new Vector3(k, k, 1f);
            }
        }

        // ---------- Camera shake ----------

        void Shake(float strength)
        {
            var cam = Camera.main;
            if (cam == null || strength <= 0f) return;
            StopShake();
            shakenCamera = cam.transform;
            cameraRest = shakenCamera.localPosition;
            shake = shakenCamera.DOShakePosition(0.25f, new Vector3(strength, strength, 0f), 24, 90f, true, true)
                .SetLink(gameObject)
                .OnKill(() => { if (shakenCamera != null) shakenCamera.localPosition = cameraRest; });
        }

        void StopShake()
        {
            if (shake != null && shake.IsActive()) shake.Kill();
            shake = null;
        }

        // ---------- Helpers ----------

        void Play(AudioClip clip, float pitch, float volume)
        {
            if (audioSource == null || clip == null) return;
            audioSource.pitch = pitch;
            audioSource.PlayOneShot(clip, volume * AudioVolumes.SfxGain);
        }

        Vector2 SlotPos(SlotRef slot)
        {
            var card = controller != null ? controller.CardAt(slot) : null;
            if (card == null) return Vector2.zero;
            ((RectTransform)card.transform).GetWorldCorners(corners);
            return Snap(ToLayer((corners[0] + corners[2]) * 0.5f));
        }

        Vector2 ToLayer(Vector3 world) => layer.InverseTransformPoint(world);

        static Vector2 Snap(Vector2 p) => new Vector2(Mathf.Round(p.x), Mathf.Round(p.y));

        static bool IsAway(Image g, Vector2 target) => (g.rectTransform.anchoredPosition - target).sqrMagnitude > 4f;

        static bool IsEarlierTarget(List<FusionEvent> events, int k, SlotRef s)
        {
            for (int j = 0; j < k; j++) if (events[j].Target == s) return true;
            return false;
        }

        static bool NeededLater(List<FusionEvent> events, int k)
        {
            for (int j = k + 1; j < events.Count; j++)
                for (int i = 0; i < events[j].Consumed.Count; i++)
                    if (events[j].Consumed[i] == events[k].Target) return true;
            return false;
        }

    }
}
