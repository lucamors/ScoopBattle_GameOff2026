using System;
using System.Collections.Generic;

using ScoopBattle.Core;

using UnityEngine;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>The cone slots the effect arrows point between (the shop cone, a battle cone).</summary>
    public interface IEffectArrowCone
    {
        int SlotCount { get; }
        /// <summary>World position of the scoop center of a slot at rest, also when the slot is empty.</summary>
        Vector3 ScoopCenter(int slot);
        bool IsOccupied(int slot);
        /// <summary>Where the arrow layer is created (a transform of the cone's canvas).</summary>
        Transform ArrowParent { get; }
    }

    /// <summary>
    /// Small arrows (tinted with the action color) on the edge between a scoop and every cone slot its
    /// positional effects reach, pointing at the reached scoop and nudging 1 px toward it.
    /// Shared by the shop (hover / drag on the cone) and the battle (hover).
    /// </summary>
    /// <example><code>
    /// arrows.Show(scoop.Data, slot, cone);   // on hover
    /// arrows.Clear();                        // on exit
    /// arrows.Nudge();                        // every frame (LateUpdate)
    /// </code></example>
    [Serializable]
    public class EffectArrows
    {
        [Tooltip("Small arrow pointing RIGHT (white, tinted with the action color): toward a Front / Behind scoop " +
                 "(mirrored for the left)")]
        [SerializeField] Sprite side;
        [Tooltip("Small arrow pointing UP: toward a scoop Above (mirrored for Below)")]
        [SerializeField] Sprite up;
        [Tooltip("Where the arrow sits between the two scoop centers (0 = on the source scoop, 1 = on the reached one)")]
        [Range(0f, 1f)][SerializeField] float distance = 0.7f;
        [Tooltip("Steps per second of the 1 px nudge toward the reached scoop (0 = still)")]
        [SerializeField] float nudge = 2f;
        [Tooltip("Sorting order of the arrows: above the scoops, below the cards and tooltips")]
        [SerializeField] int sortingOrder = 45;
        [Tooltip("Alpha of the arrows toward empty slots (the effect would reach nobody there yet)")]
        [Range(0f, 1f)][SerializeField] float emptyAlpha = 0.5f;

        readonly List<int> targets = new List<int>(6);
        readonly List<Image> arrows = new List<Image>(6);
        Vector3[] basePositions = new Vector3[0];   // local position of each shown arrow
        Vector3[] steps = new Vector3[0];           // 1 px toward the reached scoop
        bool[] marked = new bool[0];
        int count;
        RectTransform layer;

        /// <summary>Whether the sprites are set (no arrows otherwise).</summary>
        public bool IsReady => side != null && up != null;

        /// <summary>
        /// Shows the arrows from <paramref name="sourceSlot"/> to the slots the positional effects of
        /// <paramref name="data"/> reach. One arrow per slot: the first effect gives the color.
        /// </summary>
        public void Show(ScoopData data, int sourceSlot, IEffectArrowCone cone)
        {
            Clear();
            if (!IsReady || data == null || cone == null || !ScoopEffects.HasPositional(data)) return;
            int slots = cone.SlotCount;
            if (marked.Length < slots)
            {
                marked = new bool[slots];
                basePositions = new Vector3[slots];
                steps = new Vector3[slots];
            }
            foreach (var e in data.effects)
            {
                if (!ScoopEffects.IsValid(e) || !ScoopEffects.IsPositional(e)) continue;
                ConeLayout.Targets(sourceSlot, e.target, targets, slots);
                Color color = EffectText.ColorOf(EffectText.KeywordOf(e.action));
                foreach (int s in targets)
                {
                    if (s == sourceSlot || marked[s]) continue;
                    marked[s] = true;
                    Color c = color;
                    if (!cone.IsOccupied(s)) c.a *= emptyAlpha;
                    Add(cone, sourceSlot, s, c);
                }
            }
            Nudge();
        }

        public void Clear()
        {
            for (int i = 0; i < count; i++)
                if (arrows[i] != null) arrows[i].gameObject.SetActive(false);
            count = 0;
            Array.Clear(marked, 0, marked.Length);
        }

        /// <summary>The arrows step 1 px toward the scoop they point at, and back. Call every frame.</summary>
        public void Nudge()
        {
            if (count == 0) return;
            float step = nudge > 0f && Mathf.Repeat(Time.unscaledTime * nudge, 1f) >= 0.5f ? 1f : 0f;
            for (int i = 0; i < count; i++)
                arrows[i].rectTransform.localPosition = basePositions[i] + steps[i] * step;
        }

        void Add(IEffectArrowCone cone, int from, int to, Color color)
        {
            RectTransform l = Layer(cone.ArrowParent);
            Vector3 a = l.InverseTransformPoint(cone.ScoopCenter(from));
            Vector3 b = l.InverseTransformPoint(cone.ScoopCenter(to));
            Vector3 d = b - a;
            bool sideways = Mathf.Abs(d.y) < Mathf.Abs(d.x) * 0.5f;   // same row: Front / Behind

            if (count == arrows.Count) arrows.Add(CreateArrow(l));
            Image arrow = arrows[count];
            arrow.sprite = sideways ? side : up;
            arrow.SetNativeSize();
            arrow.color = color;
            arrow.rectTransform.localScale = sideways
                ? new Vector3(d.x < 0f ? -1f : 1f, 1f, 1f)
                : new Vector3(1f, d.y < 0f ? -1f : 1f, 1f);
            arrow.gameObject.SetActive(true);

            // on the pixel grid: an odd-sized sprite has its center on a half pixel
            Vector3 p = Vector3.Lerp(a, b, distance);
            Vector2 size = arrow.rectTransform.sizeDelta;
            p.x = PixelCenter(p.x, size.x);
            p.y = PixelCenter(p.y, size.y);
            basePositions[count] = p;
            steps[count] = sideways ? new Vector3(Mathf.Sign(d.x), 0f, 0f) : new Vector3(0f, Mathf.Sign(d.y), 0f);
            count++;
        }

        static float PixelCenter(float v, float size) =>
            Mathf.RoundToInt(size) % 2 == 1 ? Mathf.Round(v - 0.5f) + 0.5f : Mathf.Round(v);

        RectTransform Layer(Transform parent)
        {
            if (layer == null || layer.parent != parent)
            {
                if (layer != null) UnityEngine.Object.Destroy(layer.gameObject);
                arrows.Clear();
                var go = new GameObject("EffectArrows", typeof(RectTransform), typeof(Canvas));
                layer = (RectTransform)go.transform;
                layer.SetParent(parent, false);
                layer.anchorMin = layer.anchorMax = new Vector2(0.5f, 0.5f);
                layer.sizeDelta = Vector2.zero;
            }
            // a Canvas loses its sorting override while inactive: set it every time the arrows appear
            var canvas = layer.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            canvas.sortingOrder = sortingOrder;
            return layer;
        }

        static Image CreateArrow(RectTransform layer)
        {
            var go = new GameObject("EffectArrow", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(layer, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }
    }
}
