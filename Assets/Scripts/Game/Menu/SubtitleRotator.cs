using System.Collections;
using System.Collections.Generic;

using TMPro;

using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Cycles a text through a list of lines (e.g. the title screen subtitle). Lines change with a
    /// per-letter animation: Pop (letters drop in with a bounce and shrink away), Typewriter
    /// (typed and erased) or a plain Fade. The first line is shown first.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class SubtitleRotator : MonoBehaviour
    {
        public enum Transition
        {
            Pop,
            Typewriter,
            Fade
        }

        [Tooltip("Lines to show, the first one at start. Keep them short enough to fit the sign")]
        [SerializeField] List<string> lines = new List<string>();
        [Tooltip("Seconds each line stays fully visible")]
        [Min(0.5f)] [SerializeField] float interval = 3.5f;
        [Tooltip("Random order after the first line (never the same line twice in a row)")]
        [SerializeField] bool shuffle = true;

        [Header("Animation")]
        [SerializeField] Transition transition = Transition.Pop;
        [Tooltip("Seconds one letter takes to appear or disappear")]
        [Min(0.01f)] [SerializeField] float letterDuration = 0.28f;
        [Tooltip("Delay between two letters when a line appears")]
        [Min(0f)] [SerializeField] float inStagger = 0.03f;
        [Tooltip("Delay between two letters when a line disappears")]
        [Min(0f)] [SerializeField] float outStagger = 0.015f;
        [Tooltip("How far letters fall, in letter heights")]
        [Min(0f)] [SerializeField] float dropHeight = 0.6f;
        [Tooltip("Animate the first line too when the screen opens")]
        [SerializeField] bool animateFirstLine = true;

        TMP_Text label;
        int current;
        TMP_MeshInfo[] restMesh;   // vertices of the fully visible line

        void Awake() => label = GetComponent<TMP_Text>();

        void OnEnable()
        {
            if (lines.Count == 0) return;
            current = 0;
            StartCoroutine(Cycle());
        }

        IEnumerator Cycle()
        {
            SetLine(lines[0]);
            if (animateFirstLine) yield return Animate(appearing: true);
            if (lines.Count < 2) yield break;

            while (true)
            {
                yield return new WaitForSecondsRealtime(interval);
                yield return Animate(appearing: false);
                current = NextIndex();
                SetLine(lines[current]);
                yield return Animate(appearing: true);
            }
        }

        int NextIndex()
        {
            if (!shuffle) return (current + 1) % lines.Count;
            int next = Random.Range(0, lines.Count - 1);
            return next >= current ? next + 1 : next;   // skips the current line
        }

        void SetLine(string text)
        {
            label.text = text;
            label.ForceMeshUpdate();
            restMesh = label.textInfo.CopyMeshInfoVertexData();
        }

        // ---------- Animation ----------

        IEnumerator Animate(bool appearing)
        {
            var info = label.textInfo;
            int count = info.characterCount;
            float stagger = appearing ? inStagger : outStagger;
            if (transition == Transition.Fade) stagger = 0f;
            float total = letterDuration + stagger * Mathf.Max(0, count - 1);

            for (float t = 0f; t < total; t += Time.unscaledDeltaTime)
            {
                Apply(t, stagger, appearing);
                yield return null;
            }
            Apply(total + 1f, stagger, appearing);
            if (appearing) label.ForceMeshUpdate();   // back to the plain, untouched mesh
        }

        /// <summary>Writes every letter at time t of the transition into the text mesh.</summary>
        void Apply(float t, float stagger, bool appearing)
        {
            var info = label.textInfo;
            float letterHeight = label.fontSize;

            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;

                float p = Mathf.Clamp01((t - i * stagger) / letterDuration);
                if (!appearing) p = 1f - p;           // 1 = fully visible, 0 = gone

                float scale = 1f, alpha = p, rise = 0f;
                switch (transition)
                {
                    case Transition.Pop:
                        if (appearing)
                        {
                            scale = EaseOutBack(p);
                            rise = (1f - EaseOutCubic(p)) * dropHeight * letterHeight;   // falls from above
                            alpha = Mathf.Clamp01(p * 2f);
                        }
                        else
                        {
                            scale = Mathf.Lerp(0.4f, 1f, p);
                            rise = -(1f - p) * 0.5f * dropHeight * letterHeight;          // sinks away
                        }
                        break;
                    case Transition.Typewriter:
                        alpha = p > 0f ? 1f : 0f;
                        scale = appearing && p < 1f ? 1f + 0.25f * (1f - p) : 1f;        // small punch when typed
                        break;
                }

                int mat = ch.materialReferenceIndex;
                int v = ch.vertexIndex;
                Vector3[] src = restMesh[mat].vertices;
                Vector3[] dst = info.meshInfo[mat].vertices;
                Color32[] col = info.meshInfo[mat].colors32;
                Vector3 center = (src[v] + src[v + 2]) * 0.5f;
                for (int k = 0; k < 4; k++)
                {
                    dst[v + k] = center + (src[v + k] - center) * scale + new Vector3(0f, rise, 0f);
                    Color32 c = restMesh[mat].colors32[v + k];
                    c.a = (byte)(c.a * alpha);
                    col[v + k] = c;
                }
            }
            label.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        }

        static float EaseOutCubic(float x) => 1f - Mathf.Pow(1f - x, 3f);

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }
    }
}
