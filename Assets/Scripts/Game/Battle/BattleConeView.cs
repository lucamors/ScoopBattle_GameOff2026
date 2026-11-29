using System;

using ScoopBattle.Core;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    public class BattleConeView : MonoBehaviour, IEffectArrowCone
    {
        [Serializable]
        public struct ScoopSpot
        {
            public Image scoop;
            [Tooltip("Filled image showing the time to the next lick")]
            public Image cooldown;
            [Tooltip("Background of the ring")]
            public GameObject cooldownTrack;
            [Tooltip("Element i is shown from level i + 2, like in the shop (sprinkles at Lv2, cherry at Lv3)")]
            public GameObject[] levelDecorations;
        }

        [Tooltip("Index = cone slot: 0-2 bottom row (left to right), 3-4 middle, 5 top")]
        [SerializeField] ScoopSpot[] spots = new ScoopSpot[6];
        [Tooltip("Generic scoop sprite tinted with the flavor color when a flavor has no art")]
        [SerializeField] Sprite fallbackScoop;
        [Tooltip("Pop of the scoop when it is licked (on top of the squash and stretch)")]
        [SerializeField] float pulseScale = 1.25f;
        [Tooltip("The scoops receive the pointer: hover = stats card, right button held = status explanations")]
        [SerializeField] bool hoverable = true;

        [Header("Juice")]
        [Tooltip("Lick: the scoop squashes wide, then stretches tall, then settles (amount of the wobble)")]
        [SerializeField] float squash = 0.28f;
        [Tooltip("Seconds of the squash and stretch wobble")]
        [SerializeField] float squashDuration = 0.32f;
        [Tooltip("From this cooldown progress the scoop shivers and swells, about to be licked")]
        [Range(0f, 1f)][SerializeField] float anticipationStart = 0.8f;
        [SerializeField] float anticipationSwell = 0.08f;
        [Tooltip("Shiver steps per second (1 pixel left / right)")]
        [SerializeField] float shiverRate = 24f;
        [Tooltip("The cooldown ring flashes this color when it closes")]
        [SerializeField] Color ringFlashColor = new Color32(0xfa, 0xd8, 0x7d, 0xff);
        [SerializeField] float ringFlashDuration = 0.25f;

        [Header("Victory")]
        [Tooltip("Pixels each scoop jumps when the cone wins")]
        [SerializeField] float celebrateHop = 4f;
        [Tooltip("Hops of each scoop")]
        [SerializeField] int celebrateHops = 3;
        [Tooltip("Seconds of the hops of one scoop")]
        [SerializeField] float celebrateDuration = 0.9f;
        [Tooltip("Delay between one scoop and the next (the wave goes from the bottom row to the top)")]
        [SerializeField] float celebrateStagger = 0.07f;

        /// <summary>
        /// No anticipation shiver (e.g. the judge in front of the cone is frozen: cooldowns are paused,
        /// or the battle is over and the scoops must stay still).
        /// </summary>
        public bool Paused { get; set; }

        /// <summary>Extra scale of one scoop on top of its animations (e.g. the winning scoop charging up in the finale).</summary>
        public void SetHighlight(int slot, float scale)
        {
            if (highlight != null && slot >= 0 && slot < highlight.Length) highlight[slot] = scale;
        }

        /// <summary>The pointer entered (true) or left (false) the scoop of a slot.</summary>
        public event Action<BattleConeView, int, bool> ScoopHovered;
        /// <summary>The right button was pressed (true) or released (false) on the scoop of a slot.</summary>
        public event Action<BattleConeView, int, bool> ScoopPressed;

        BattleScoop[] bySlot;
        float[] pulseTimers;
        float[] ringFlash;
        Vector3[] baseScales;
        Vector2[] basePositions;
        Color[] ringColors;
        float[] highlight;

        public BattleScoop ScoopAt(int slot) => bySlot != null && slot >= 0 && slot < bySlot.Length ? bySlot[slot] : null;

        void Awake()
        {
            bySlot = new BattleScoop[spots.Length];
            pulseTimers = new float[spots.Length];
            ringFlash = new float[spots.Length];
            baseScales = new Vector3[spots.Length];
            basePositions = new Vector2[spots.Length];
            ringColors = new Color[spots.Length];
            highlight = new float[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                highlight[i] = 1f;
                if (spots[i].scoop != null)
                {
                    baseScales[i] = spots[i].scoop.rectTransform.localScale;
                    basePositions[i] = spots[i].scoop.rectTransform.anchoredPosition;
                }
                if (spots[i].cooldown != null) ringColors[i] = spots[i].cooldown.color;
                if (hoverable && spots[i].scoop != null)
                {
                    spots[i].scoop.raycastTarget = true;
                    spots[i].scoop.gameObject.AddComponent<SpotPointer>().Init(this, i);
                }
                var ring = spots[i].cooldown;
                if (ring == null) continue;
                ring.type = Image.Type.Filled;
                ring.fillMethod = Image.FillMethod.Radial360;
                ring.fillOrigin = (int)Image.Origin360.Top;
                ring.fillClockwise = true;
            }
        }

        public void Show(BattleTeam team)
        {
            Array.Clear(bySlot, 0, bySlot.Length);
            foreach (var s in team.Scoops)
                if (s.Slot >= 0 && s.Slot < bySlot.Length) bySlot[s.Slot] = s;

            for (int i = 0; i < spots.Length; i++)
            {
                BattleScoop scoop = bySlot[i];
                var spot = spots[i];
                if (spot.scoop == null) continue;
                spot.scoop.gameObject.SetActive(scoop != null);
                if (spot.cooldownTrack != null) spot.cooldownTrack.SetActive(scoop != null);
                if (scoop == null) continue;

                if (spot.levelDecorations != null)
                    for (int d = 0; d < spot.levelDecorations.Length; d++)
                        if (spot.levelDecorations[d] != null) spot.levelDecorations[d].SetActive(scoop.Level >= d + 2);

                bool hasArt = scoop.Data.sprite != null;
                spot.scoop.sprite = hasArt ? scoop.Data.sprite : fallbackScoop;
                spot.scoop.color = hasArt ? Color.white : scoop.Data.color;
                if (spot.cooldown != null) spot.cooldown.fillAmount = 0f;
            }
        }

        public RectTransform GetSpot(int slot)
        {
            if (slot >= 0 && slot < spots.Length && spots[slot].scoop != null) return spots[slot].scoop.rectTransform;
            return (RectTransform)transform;
        }

        /// <summary>The bottom-middle spot (slot 1): horizontally centered on the cone, even when empty.</summary>
        public RectTransform CenterSpot => GetSpot(1);

        static readonly Vector3[] cornerBuffer = new Vector3[4];

        /// <summary>
        /// World-space box around every scoop spot of the cone (empty ones too, at their rest pose),
        /// e.g. to keep a callout off the scoops:
        /// <c>fx.Callout("FINAL LICK!", gold, 9f, spot, true, view, cone.ScoopsBounds())</c>.
        /// </summary>
        public Rect ScoopsBounds()
        {
            bool any = false;
            Vector2 min = Vector2.zero, max = Vector2.zero;
            for (int i = 0; i < spots.Length; i++)
            {
                if (spots[i].scoop == null) continue;
                spots[i].scoop.rectTransform.GetWorldCorners(cornerBuffer);
                Vector2 a = cornerBuffer[0], b = cornerBuffer[2];
                if (!any)
                {
                    min = Vector2.Min(a, b);
                    max = Vector2.Max(a, b);
                    any = true;
                }
                else
                {
                    min = Vector2.Min(min, Vector2.Min(a, b));
                    max = Vector2.Max(max, Vector2.Max(a, b));
                }
            }
            if (!any)
            {
                ((RectTransform)transform).GetWorldCorners(cornerBuffer);
                min = cornerBuffer[0];
                max = cornerBuffer[2];
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public Vector3 GetSpotCenter(int slot)
        {
            RectTransform rt = GetSpot(slot);
            return rt.TransformPoint(rt.rect.center);
        }

        // ---------- Effect arrows ----------

        int IEffectArrowCone.SlotCount => spots.Length;
        bool IEffectArrowCone.IsOccupied(int slot) => ScoopAt(slot) != null;
        Transform IEffectArrowCone.ArrowParent => transform;

        // the center at rest: without the lick pop, the shiver and the victory hops
        Vector3 IEffectArrowCone.ScoopCenter(int slot)
        {
            RectTransform rt = GetSpot(slot);
            Vector3 center = rt.TransformPoint(rt.rect.center);
            if (rt == transform || basePositions == null || rt.parent == null) return center;
            Vector2 offset = rt.anchoredPosition - basePositions[slot];
            return center - rt.parent.TransformVector(offset);
        }

        /// <summary>The scoop of a slot was licked: squash and stretch, and its cooldown ring flashes.</summary>
        public void Pulse(int slot)
        {
            if (slot < 0 || slot >= pulseTimers.Length) return;
            pulseTimers[slot] = squashDuration;
            ringFlash[slot] = ringFlashDuration;
        }

        float celebrateTime = -1f;

        /// <summary>This cone won: its scoops hop for joy, one after another from the bottom row up.</summary>
        public void Celebrate() => celebrateTime = 0f;

        // hop of the scoop of a slot during the victory wave: (pixels up, stretch)
        Vector2 CelebrateHop(int slot)
        {
            if (celebrateTime < 0f || celebrateDuration <= 0f) return Vector2.zero;
            float local = celebrateTime - slot * celebrateStagger;
            if (local <= 0f || local >= celebrateDuration) return Vector2.zero;
            float p = local / celebrateDuration * Mathf.Max(1, celebrateHops);
            float arc = Mathf.Sin((p - Mathf.Floor(p)) * Mathf.PI);
            return new Vector2(Mathf.Round(arc * celebrateHop), arc * 0.12f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (celebrateTime >= 0f)
            {
                celebrateTime += dt;
                if (celebrateTime > celebrateDuration + celebrateStagger * spots.Length) celebrateTime = -1f;
            }
            for (int i = 0; i < spots.Length; i++)
            {
                BattleScoop scoop = bySlot[i];
                if (scoop == null || spots[i].scoop == null) continue;
                float progress = scoop.CooldownProgress;

                var ring = spots[i].cooldown;
                if (ring != null)
                {
                    if (ringFlash[i] > 0f)
                    {
                        // the ring stays full and fades from the flash color back to its own
                        ringFlash[i] -= dt;
                        ring.fillAmount = 1f;
                        ring.color = Color.Lerp(ringColors[i], ringFlashColor, Mathf.Clamp01(ringFlash[i] / ringFlashDuration));
                    }
                    else
                    {
                        ring.fillAmount = progress;
                        if (ring.color != ringColors[i]) ring.color = ringColors[i];
                    }
                }

                var rt = spots[i].scoop.rectTransform;
                Vector2 offset = Vector2.zero;
                Vector3 scale = Vector3.one;
                if (pulseTimers[i] > 0f)
                {
                    // lick: pop + squash wide, stretch tall, settle
                    pulseTimers[i] -= dt;
                    float t = 1f - Mathf.Clamp01(pulseTimers[i] / squashDuration);
                    float pop = 1f + (pulseScale - 1f) * Mathf.Sin(Mathf.Min(1f, t * 2f) * Mathf.PI);
                    float wobble = Mathf.Sin(t * Mathf.PI * 2f) * (1f - t) * squash;
                    scale = new Vector3(pop * (1f + wobble), pop * (1f - wobble), 1f);
                }
                else if (!Paused && progress >= anticipationStart)
                {
                    // about to be licked: swells and shivers one pixel left/right, faster near the end
                    float k = Mathf.InverseLerp(anticipationStart, 1f, progress);
                    float swell = 1f + anticipationSwell * k;
                    scale = new Vector3(swell, swell, 1f);
                    int step = Mathf.FloorToInt(Time.time * shiverRate * (0.6f + k));
                    offset.x = (step & 1) == 0 ? 1f : -1f;
                }
                Vector2 hop = CelebrateHop(i);
                if (hop.x > 0f || hop.y > 0f)
                {
                    offset.y += hop.x;
                    scale = new Vector3(scale.x * (1f - hop.y * 0.5f), scale.y * (1f + hop.y), 1f);
                }
                rt.localScale = Vector3.Scale(baseScales[i], scale) * highlight[i];
                rt.anchoredPosition = basePositions[i] + offset;
            }
        }

        // pointer events of one scoop image, forwarded with its slot
        class SpotPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
        {
            BattleConeView cone;
            int slot;

            public void Init(BattleConeView owner, int index)
            {
                cone = owner;
                slot = index;
            }

            public void OnPointerEnter(PointerEventData e) => cone.ScoopHovered?.Invoke(cone, slot, true);
            public void OnPointerExit(PointerEventData e) => cone.ScoopHovered?.Invoke(cone, slot, false);

            // right button, like in the shop
            public void OnPointerDown(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Right) cone.ScoopPressed?.Invoke(cone, slot, true);
            }

            public void OnPointerUp(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Right) cone.ScoopPressed?.Invoke(cone, slot, false);
            }
        }
    }
}
