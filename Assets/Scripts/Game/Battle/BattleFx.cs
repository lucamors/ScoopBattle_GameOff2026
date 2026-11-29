using System;
using System.Collections.Generic;

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Battle effects layer: sprite clips, floating texts and status icon flights (this file);
    /// numbers flying into the bars, callouts and confetti (BattleFx.Juice.cs).
    /// </summary>
    public partial class BattleFx : MonoBehaviour
    {
        [Serializable]
        public class Clip
        {
            public Sprite[] frames;
            [Min(1f)] public float fps = 10f;
            [Min(0.05f)] public float lifetime = 0.5f;
            [Tooltip("Movement in canvas pixels per second (e.g. up for rising hearts)")]
            public Vector2 velocity;
            public bool fadeOut = true;
        }

        [SerializeField] RectTransform layer;
        [Tooltip("Inactive text used as template for the floating numbers")]
        [SerializeField] TMP_Text textTemplate;
        [SerializeField] float textLifetime = 0.8f;
        [SerializeField] float textRise = 14f;
        [Tooltip("Sorting order of the on-top texts (scoop effects): above the winning cone lifted in the finale (5), " +
                 "below the confetti and the callouts")]
        [SerializeField] int topTextSortingOrder = 110;

        [Header("Clips")]
        public Clip bite;
        public Clip heart;
        public Clip snow;
        public Clip drop;
        public Clip sparkle;
        public Clip swoosh;

        class Live
        {
            public RectTransform rect;
            public Image image;
            public TMP_Text text;
            public Clip clip;
            public float age;
            public float lifetime;
            public Vector2 velocity;
            public bool fade;
            public Color color;
        }

        class Flight
        {
            public RectTransform rect;
            public Image image;
            public Vector3 from;
            public RectTransform target;
            public float age;
            public float duration;
            public float arc;
            public Action<int> onArrive;
            public int arg;
        }

        readonly List<Live> live = new List<Live>();
        readonly Stack<Live> freeImages = new Stack<Live>();
        readonly Stack<Live> freeTexts = new Stack<Live>();
        readonly List<Flight> flights = new List<Flight>();
        readonly Stack<Flight> freeFlights = new Stack<Flight>();

        void Awake()
        {
            if (layer == null) layer = (RectTransform)transform;
            if (textTemplate != null) textTemplate.gameObject.SetActive(false);
        }

        /// <summary>
        /// Flies a sprite (e.g. a status icon) from a point to the center of a target rect along an arc,
        /// accelerating into it, then calls <paramref name="onArrive"/>(<paramref name="arg"/>).
        /// The target is followed while it moves (e.g. a pill appearing in a layout).
        /// Pass a cached delegate to avoid allocations: <c>fx.Fly(icon, spot, pill, 0.35f, 10f, punch, (int)status)</c>.
        /// </summary>
        public void Fly(Sprite sprite, Vector3 from, RectTransform target, float duration, float arc,
                        Action<int> onArrive = null, int arg = 0)
        {
            if (sprite == null || target == null) return;
            Flight f = freeFlights.Count > 0 ? freeFlights.Pop() : CreateFlight();
            f.from = from;
            f.target = target;
            f.age = 0f;
            f.duration = Mathf.Max(0.05f, duration);
            f.arc = arc;
            f.onArrive = onArrive;
            f.arg = arg;
            f.image.sprite = sprite;
            f.image.SetNativeSize();
            f.image.color = Color.white;
            f.rect.localScale = Vector3.one;
            f.rect.gameObject.SetActive(true);
            f.rect.SetAsLastSibling();
            f.rect.position = from;
            flights.Add(f);
        }

        Flight CreateFlight()
        {
            var go = new GameObject("FxFlight", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(layer, false);
            var rect = (RectTransform)go.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return new Flight { rect = rect, image = image };
        }

        void UpdateFlights(float dt)
        {
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                Flight f = flights[i];
                f.age += dt;
                float t = Mathf.Clamp01(f.age / f.duration);
                Vector3 to = f.target.TransformPoint(f.target.rect.center);
                float eased = t * t; // accelerates into the target
                Vector3 pos = Vector3.Lerp(f.from, to, eased);
                pos.y += Mathf.Sin(t * Mathf.PI) * f.arc;
                // pixel art: stay on whole pixels of the canvas
                f.rect.position = pos;
                Vector3 local = f.rect.localPosition;
                f.rect.localPosition = new Vector3(Mathf.Round(local.x), Mathf.Round(local.y), local.z);
                float s = 1f + 0.3f * Mathf.Sin(t * Mathf.PI);
                f.rect.localScale = new Vector3(s, s, 1f);
                if (t < 1f) continue;

                f.rect.gameObject.SetActive(false);
                flights.RemoveAt(i);
                freeFlights.Push(f);
                f.onArrive?.Invoke(f.arg);
            }
        }

        public void Play(Clip clip, Vector3 worldPosition)
        {
            if (clip == null || clip.frames == null || clip.frames.Length == 0) return;
            Live fx = freeImages.Count > 0 ? freeImages.Pop() : CreateImage();
            fx.clip = clip;
            fx.age = 0f;
            fx.lifetime = clip.lifetime;
            fx.velocity = clip.velocity;
            fx.fade = clip.fadeOut;
            fx.color = Color.white;
            fx.image.sprite = clip.frames[0];
            fx.image.SetNativeSize();
            fx.image.color = Color.white;
            Place(fx, worldPosition);
        }

        public void Text(string value, Color color, Vector3 worldPosition) => Text(value, color, worldPosition, false);

        /// <summary>
        /// Floating text. <paramref name="onTop"/>: on its own layer over every scoop, also over the winning cone
        /// lifted above the dim in the finale (e.g. the scoop effects).
        /// </summary>
        /// <example><code>fx.Text("BOOST!", boostColor, scoopSpot + Vector3.up * 12f, true);</code></example>
        public void Text(string value, Color color, Vector3 worldPosition, bool onTop)
        {
            if (textTemplate == null) return;
            Live fx = freeTexts.Count > 0 ? freeTexts.Pop() : CreateText();
            RectTransform parent = onTop ? TopTextLayer : layer;
            if (fx.rect.parent != parent) fx.rect.SetParent(parent, false);
            fx.clip = null;
            fx.age = 0f;
            fx.lifetime = textLifetime;
            fx.velocity = new Vector2(0f, textRise / Mathf.Max(0.05f, textLifetime));
            fx.fade = true;
            fx.color = color;
            fx.text.text = value;
            fx.text.color = color;
            Place(fx, worldPosition);
        }

        void Place(Live fx, Vector3 worldPosition)
        {
            fx.rect.gameObject.SetActive(true);
            fx.rect.SetAsLastSibling();
            fx.rect.position = worldPosition;
            live.Add(fx);
        }

        Live CreateImage()
        {
            var go = new GameObject("Fx", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(layer, false);
            var rect = (RectTransform)go.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return new Live { rect = rect, image = image };
        }

        Live CreateText()
        {
            var text = Instantiate(textTemplate, layer);
            text.raycastTarget = false;
            var rect = text.rectTransform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            return new Live { rect = rect, text = text };
        }

        void Update()
        {
            float dt = Time.deltaTime;
            UpdateFlights(dt);
            UpdateConfetti(dt);
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Live fx = live[i];
                fx.age += dt;
                if (fx.age >= fx.lifetime)
                {
                    fx.rect.gameObject.SetActive(false);
                    live.RemoveAt(i);
                    (fx.text != null ? freeTexts : freeImages).Push(fx);
                    continue;
                }

                fx.rect.position += (Vector3)(fx.velocity * dt);
                float alpha = fx.fade ? 1f - Mathf.Clamp01((fx.age / fx.lifetime - 0.5f) * 2f) : 1f;
                Color c = fx.color;
                c.a *= alpha;

                if (fx.image != null)
                {
                    int frame = Mathf.Min(fx.clip.frames.Length - 1, Mathf.FloorToInt(fx.age * fx.clip.fps));
                    if (fx.image.sprite != fx.clip.frames[frame]) fx.image.sprite = fx.clip.frames[frame];
                    fx.image.color = c;
                }
                else
                {
                    fx.text.color = c;
                }
            }
        }
    }
}
