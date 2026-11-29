using System.Collections;

using ScoopBattle.Audio;
using ScoopBattle.Core;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScoopBattle.Flow
{
    /// <summary>
    /// Smooth scene changes: the screen fades to a color while the music fades out, the next scene
    /// loads behind the cover, then the screen fades back in. Clicks are blocked meanwhile.
    /// Created on first use and kept across scenes. Timings and color come from GameSettings.
    /// </summary>
    public class SceneFader : MonoBehaviour
    {
        static SceneFader instance;

        CanvasGroup group;
        Image cover;
        bool busy;

        /// <summary>True while a scene change is running (ignore buttons meanwhile).</summary>
        public static bool IsBusy => (instance != null && instance.busy) || VersusIntro.IsPlaying;

        public static void Load(string sceneName) => Instance.StartLoad(sceneName);

        static SceneFader Instance
        {
            get
            {
                if (instance == null) instance = Create();
                return instance;
            }
        }

        static SceneFader Create()
        {
            var go = new GameObject("SceneFader");
            DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;   // above every other canvas
            go.AddComponent<GraphicRaycaster>();

            var fader = go.AddComponent<SceneFader>();
            fader.group = go.AddComponent<CanvasGroup>();
            fader.group.alpha = 0f;
            fader.group.blocksRaycasts = false;

            var coverGo = new GameObject("Cover", typeof(RectTransform), typeof(Image));
            coverGo.transform.SetParent(go.transform, false);
            var rect = (RectTransform)coverGo.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            fader.cover = coverGo.GetComponent<Image>();
            return fader;
        }

        void StartLoad(string sceneName)
        {
            if (busy) return;
            StartCoroutine(Run(sceneName));
        }

        IEnumerator Run(string sceneName)
        {
            busy = true;
            var settings = Resources.Load<GameSettings>(GameSettings.ResourcePath);
            float fadeOut = settings != null ? settings.fadeOutDuration : 0.5f;
            float hold = settings != null ? settings.fadeHoldDuration : 0.1f;
            float fadeIn = settings != null ? settings.fadeInDuration : 0.6f;
            cover.color = settings != null ? settings.fadeColor : Color.black;

            group.blocksRaycasts = true;
            MusicPlayer.FadeOutCurrent(fadeOut);
            yield return Fade(0f, 1f, fadeOut);

            var load = SceneManager.LoadSceneAsync(sceneName);
            while (!load.isDone) yield return null;
            yield return new WaitForSecondsRealtime(hold);

            yield return Fade(1f, 0f, fadeIn);
            group.blocksRaycasts = false;
            busy = false;
        }

        IEnumerator Fade(float from, float to, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = t / duration;
                group.alpha = Mathf.Lerp(from, to, k * k * (3f - 2f * k));   // smoothstep
                yield return null;
            }
            group.alpha = to;
        }
    }
}
