using System;

using TMPro;

using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Title lettering with punch: <see cref="Play"/> slams the letters in one by one (huge, then squashed
    /// onto the line with a wobble), then they idle with a gentle wave and a light that sweeps across now and then.
    /// Moves whole pixels only. Runs on unscaled time. Put it on the title and on its shadow, both play together.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class TitleText : MonoBehaviour
    {
        [Header("Slam")]
        [Tooltip("Seconds between two letters")]
        [SerializeField] float stagger = 0.06f;
        [Tooltip("Seconds one letter takes to land")]
        [SerializeField] float landDuration = 0.16f;
        [Tooltip("Scale a letter starts from")]
        [SerializeField] float startScale = 3.2f;
        [Tooltip("Squash and stretch after landing")]
        [SerializeField] float wobble = 0.35f;
        [SerializeField] float wobbleDuration = 0.25f;

        [Header("Idle")]
        [Tooltip("Pixels the letters bob up and down")]
        [SerializeField] float waveHeight = 1f;
        [SerializeField] float waveSpeed = 3f;
        [Tooltip("Phase difference between two letters")]
        [SerializeField] float waveSpread = 0.5f;
        [Tooltip("Color of the light that sweeps across the letters (alpha = strength). Clear = no shine")]
        [SerializeField] Color shineColor = new Color(1f, 1f, 1f, 0.8f);
        [Tooltip("Seconds between two sweeps")]
        [SerializeField] float shineInterval = 3.5f;
        [Tooltip("Letters per second the light travels")]
        [SerializeField] float shineSpeed = 30f;

        /// <summary>A letter landed (index, world position of its center): for dust, shakes, sounds.</summary>
        public event Action<int, Vector3> LetterLanded;

        TMP_Text label;
        TMP_MeshInfo[] restMesh;
        float time = -1f;      // time since Play (-1 = not started: letters hidden)
        bool finished;
        int landed;
        float shineTime;

        public bool IsFinished => finished;

        /// <summary>Seconds the slam lasts, from the first letter to the last one settled.</summary>
        public float Duration
        {
            get
            {
                EnsureMesh();
                return stagger * Mathf.Max(0, VisibleCount() - 1) + landDuration + wobbleDuration;
            }
        }

        void Awake() => label = GetComponent<TMP_Text>();

        void OnEnable()
        {
            EnsureMesh();
            Apply();
        }

        void EnsureMesh()
        {
            if (label == null) label = GetComponent<TMP_Text>();
            if (restMesh != null) return;
            label.ForceMeshUpdate();
            restMesh = label.textInfo.CopyMeshInfoVertexData();
        }

        public void Play()
        {
            EnsureMesh();
            time = 0f;
            landed = 0;
            finished = false;
        }

        /// <summary>Skips to the letters settled (e.g. the player clicked during the intro).</summary>
        public void Finish()
        {
            EnsureMesh();
            time = Duration + 1f;
            landed = int.MaxValue;
            finished = true;
            shineTime = 0f;
        }

        int VisibleCount()
        {
            int n = 0;
            var info = label.textInfo;
            for (int i = 0; i < info.characterCount; i++) if (info.characterInfo[i].isVisible) n++;
            return n;
        }

        void Update()
        {
            if (time >= 0f)
            {
                time += Time.unscaledDeltaTime;
                if (!finished && time >= Duration)
                {
                    finished = true;
                    shineTime = 0f;
                }
            }
            if (finished) shineTime += Time.unscaledDeltaTime;
            Apply();
        }

        void Apply()
        {
            if (restMesh == null) return;
            var info = label.textInfo;
            int order = 0;
            float shineAt = shineColor.a > 0f && shineInterval > 0f
                ? (shineTime % shineInterval) * shineSpeed - 2f
                : -100f;

            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                int k = order++;

                float scaleX = 1f, scaleY = 1f, alpha = 1f, rise = 0f;
                if (time < 0f) alpha = 0f;
                else
                {
                    float local = time - k * stagger;
                    if (local < 0f) alpha = 0f;
                    else if (local < landDuration)
                    {
                        // falls toward the screen: shrinks from huge to its size, fading in
                        float p = local / landDuration;
                        float s = Mathf.Lerp(startScale, 1f, p * p);
                        scaleX = scaleY = s;
                        alpha = Mathf.Clamp01(p * 3f);
                    }
                    else
                    {
                        if (k >= landed && landed != int.MaxValue)
                        {
                            landed = k + 1;
                            LetterLanded?.Invoke(k, label.transform.TransformPoint((restMesh[ch.materialReferenceIndex].vertices[ch.vertexIndex] + restMesh[ch.materialReferenceIndex].vertices[ch.vertexIndex + 2]) * 0.5f));
                        }
                        float w = local - landDuration;
                        if (w < wobbleDuration)
                        {
                            // lands squashed, springs back
                            float p = w / wobbleDuration;
                            float sq = Mathf.Sin(p * Mathf.PI * 2f) * (1f - p) * wobble;
                            scaleX = 1f + sq;
                            scaleY = 1f - sq;
                        }
                        else if (finished || w > wobbleDuration)
                        {
                            float t = finished ? shineTime : w - wobbleDuration;
                            rise = Mathf.Round(Mathf.Sin(t * waveSpeed - k * waveSpread) * waveHeight);
                        }
                    }
                }

                int mat = ch.materialReferenceIndex;
                int v = ch.vertexIndex;
                Vector3[] src = restMesh[mat].vertices;
                Vector3[] dst = info.meshInfo[mat].vertices;
                Color32[] col = info.meshInfo[mat].colors32;
                // letters stand on their baseline: they squash toward it
                Vector3 pivot = new Vector3((src[v].x + src[v + 2].x) * 0.5f, src[v].y, 0f);
                float light = Mathf.Clamp01(1f - Mathf.Abs(k - shineAt) / 1.5f) * shineColor.a;
                for (int j = 0; j < 4; j++)
                {
                    Vector3 d = src[v + j] - pivot;
                    dst[v + j] = pivot + new Vector3(d.x * scaleX, d.y * scaleY, 0f) + new Vector3(0f, rise, 0f);
                    Color32 c = restMesh[mat].colors32[v + j];
                    byte a = c.a;
                    if (light > 0f) c = Color32.Lerp(c, (Color32)shineColor, light);
                    c.a = (byte)(a * alpha);
                    col[v + j] = c;
                }
            }
            label.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        }
    }
}
