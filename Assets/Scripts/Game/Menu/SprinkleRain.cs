using System.Collections.Generic;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Sprinkles tumbling down over a full-screen rect (title screen). Each one is a small white sprite
    /// tinted with a palette color, flipping between flat and upright as it falls, on whole pixels.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class SprinkleRain : MonoBehaviour
    {
        [SerializeField] Sprite sprinkle;
        [SerializeField] Color[] colors =
        {
            new Color32(0xe8, 0x4e, 0x68, 0xff), new Color32(0xf2, 0x98, 0xa6, 0xff), new Color32(0x45, 0xba, 0x8a, 0xff),
            new Color32(0xfa, 0xd8, 0x7d, 0xff), new Color32(0x8c, 0xd0, 0xe6, 0xff), new Color32(0xfc, 0xf6, 0xe5, 0xff),
        };
        [Tooltip("Sprinkles per second")]
        [SerializeField] float rate = 5f;
        [Tooltip("Fall speed range, pixels per second")]
        [SerializeField] Vector2 fallSpeed = new Vector2(16f, 30f);
        [Tooltip("Side to side sway, pixels")]
        [SerializeField] float sway = 6f;
        [Tooltip("Seconds between two flips while falling")]
        [SerializeField] Vector2 flipEvery = new Vector2(0.15f, 0.35f);
        [SerializeField] bool playOnEnable;

        struct Bit
        {
            public RectTransform rect;
            public float x, y, speed, phase, flipTimer, flipEvery;
            public bool upright;
        }

        readonly List<Bit> bits = new List<Bit>();
        readonly Stack<RectTransform> pool = new Stack<RectTransform>();
        RectTransform area;
        float spawnTimer;
        bool raining;

        void Awake() => area = (RectTransform)transform;

        void OnEnable()
        {
            if (playOnEnable) raining = true;
        }

        public void StartRain() => raining = true;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Rect r = area.rect;
            if (raining && rate > 0f && sprinkle != null)
            {
                spawnTimer -= dt;
                while (spawnTimer <= 0f)
                {
                    spawnTimer += 1f / rate;
                    Spawn(r);
                }
            }

            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.y -= b.speed * dt;
                b.phase += dt;
                b.flipTimer -= dt;
                if (b.flipTimer <= 0f)
                {
                    b.flipTimer += b.flipEvery;
                    b.upright = !b.upright;
                    b.rect.localEulerAngles = new Vector3(0f, 0f, b.upright ? 90f : 0f);
                }
                if (b.y < r.yMin - 6f)
                {
                    b.rect.gameObject.SetActive(false);
                    pool.Push(b.rect);
                    bits.RemoveAt(i);
                    continue;
                }
                float x = b.x + Mathf.Sin(b.phase * 1.7f) * sway;
                b.rect.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(b.y));
                bits[i] = b;
            }
        }

        void Spawn(Rect r)
        {
            RectTransform rt = pool.Count > 0 ? pool.Pop() : Create();
            rt.gameObject.SetActive(true);
            rt.GetComponent<Image>().color = colors.Length > 0 ? colors[Random.Range(0, colors.Length)] : Color.white;
            bits.Add(new Bit
            {
                rect = rt,
                x = Random.Range(r.xMin, r.xMax),
                y = r.yMax + 4f,
                speed = Random.Range(fallSpeed.x, fallSpeed.y),
                phase = Random.Range(0f, 6f),
                flipEvery = Random.Range(flipEvery.x, flipEvery.y),
                flipTimer = Random.Range(0f, flipEvery.y),
                upright = Random.value < 0.5f,
            });
        }

        RectTransform Create()
        {
            var go = new GameObject("Sprinkle", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(area, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sprinkle.rect.size;
            var image = go.GetComponent<Image>();
            image.sprite = sprinkle;
            image.raycastTarget = false;
            return rt;
        }
    }
}
