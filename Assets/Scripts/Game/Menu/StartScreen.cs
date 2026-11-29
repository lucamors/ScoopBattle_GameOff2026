using System.Collections;
using System.Collections.Generic;

using DG.Tweening;

using ScoopBattle.Flow;

using TMPro;

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Title screen. Intro: the sign drops from behind the awning and bounces on its chains, the title
    /// slams in letter by letter, six scoops rain onto the giant cone, then the subtitle, the buttons,
    /// the corner menu and the version appear. A click or a key skips the intro.
    /// Buttons: Play (new run, to the shop), Recipes (recipe book), Quit (hidden in the browser).
    /// Top-left, next to the gear: the player's name with a pencil to change it (PlayerNameTag).
    /// </summary>
    public class StartScreen : MonoBehaviour
    {
        [SerializeField] string shopSceneName = "Shop";
        [SerializeField] GameMenu menu;

        [Header("Buttons (pop in at the end of the intro, in this order)")]
        [SerializeField] Button playButton;
        [SerializeField] Button recipesButton;
        [SerializeField] Button quitButton;
        [Tooltip("Player name with the pencil (top-left, next to the gear): pops in with the corner buttons")]
        [SerializeField] RectTransform nameTag;

        [Header("Intro")]
        [Tooltip("Shaken on impacts")]
        [SerializeField] RectTransform stage;
        [Tooltip("Seconds before the intro starts (the scene fades in)")]
        [SerializeField] float startDelay = 0.35f;
        [SerializeField] RectTransform sign;
        [Tooltip("Pixels above its place the sign starts from")]
        [SerializeField] float signDrop = 90f;
        [SerializeField] float signDuration = 0.8f;
        [Tooltip("Title and its shadow")]
        [SerializeField] TitleText[] titles;
        [SerializeField] GameObject subtitle;
        [Tooltip("Wafer of the giant cone: rises from below the screen before the scoops fall")]
        [SerializeField] RectTransform wafer;
        [SerializeField] float waferRise = 100f;
        [SerializeField] float waferDuration = 0.25f;
        [Tooltip("Scoops of the giant cone, in the order they fall (bottom row first)")]
        [SerializeField] RectTransform[] scoops;
        [SerializeField] float scoopDrop = 200f;
        [SerializeField] float scoopFall = 0.22f;
        [SerializeField] float scoopStagger = 0.08f;
        [SerializeField] TMP_Text versionLabel;
        [SerializeField] string versionFormat = "v{0}";
        [SerializeField] SprinkleRain sprinkles;

        [Header("Fx")]
        [Tooltip("Layer the dust and sparkles are spawned in")]
        [SerializeField] RectTransform fxLayer;
        [SerializeField] Sprite[] dustFrames;
        [SerializeField] Sprite[] sparkleFrames;
        [SerializeField] float fxFps = 14f;

        [Header("Idle")]
        [Tooltip("Pixels the scoops of the cone bob")]
        [SerializeField] float bobHeight = 1f;
        [SerializeField] float bobSpeed = 2.2f;

        struct Flipbook
        {
            public Image image;
            public Sprite[] frames;
            public float time;
        }

        readonly List<Flipbook> flipbooks = new List<Flipbook>();
        RectTransform[] buttons;
        Vector2 signHome;
        Vector2 waferHome;
        Vector2[] scoopHomes;
        Vector2 stageHome;
        Coroutine intro;
        Coroutine cone;
        bool coneDone;
        bool introDone;
        float shakeTime;
        float shakeAmount;
        float idleTime;

        void Awake()
        {
            playButton.onClick.AddListener(Play);
            if (recipesButton != null) recipesButton.onClick.AddListener(OpenRecipes);
            quitButton.onClick.AddListener(Quit);
#if UNITY_WEBGL
            // Browsers can't close the tab from the game.
            quitButton.gameObject.SetActive(false);
#endif
            var list = new List<RectTransform>();
            foreach (var b in new[] { playButton, recipesButton, quitButton })
                if (b != null && b.gameObject.activeSelf) list.Add((RectTransform)b.transform);
            buttons = list.ToArray();

            if (versionLabel != null) versionLabel.text = string.Format(versionFormat, Application.version);
            if (stage != null) stageHome = stage.anchoredPosition;
            signHome = sign.anchoredPosition;
            if (wafer != null) waferHome = wafer.anchoredPosition;
            scoopHomes = new Vector2[scoops.Length];
            for (int i = 0; i < scoops.Length; i++) scoopHomes[i] = scoops[i].anchoredPosition;
        }

        void Start()
        {
            // everything off stage, waiting for its entrance
            sign.anchoredPosition = signHome + Vector2.up * signDrop;
            if (wafer != null) wafer.anchoredPosition = waferHome + Vector2.down * waferRise;
            if (subtitle != null) subtitle.SetActive(false);
            for (int i = 0; i < scoops.Length; i++) scoops[i].anchoredPosition = scoopHomes[i] + Vector2.up * scoopDrop;
            foreach (var b in buttons) b.localScale = Vector3.zero;
            if (nameTag != null) nameTag.localScale = Vector3.zero;
            if (versionLabel != null) versionLabel.alpha = 0f;
            intro = StartCoroutine(Intro());
        }

        // ---------- Intro ----------

        IEnumerator Intro()
        {
            yield return new WaitForSecondsRealtime(startDelay);

            // 1. the sign drops from behind the awning and bounces on its chains (one shake, on the first hit)
            MoveTo(sign, signHome, signDuration).SetEase(Ease.OutBounce).SetUpdate(true).SetLink(gameObject);
            yield return new WaitForSecondsRealtime(signDuration * 0.36f);
            Shake(1f, 0.12f);
            yield return new WaitForSecondsRealtime(signDuration * 0.5f);

            // 2. the title slams in, letter by letter, while the cone comes in under it
            foreach (var t in titles) t.Play();
            float slam = titles.Length > 0 ? titles[0].Duration : 0f;
            coneDone = false;
            cone = StartCoroutine(ConeEntrance());
            yield return new WaitForSecondsRealtime(slam);
            SparklesAroundTitle();
            if (subtitle != null) subtitle.SetActive(true);
            while (!coneDone) yield return null;

            // 3. buttons, corner menu, version
            ShowMenu(false);
            introDone = true;
        }

        // the cone slides up from below the screen, then the scoops rain onto it
        IEnumerator ConeEntrance()
        {
            if (wafer != null)
            {
                MoveTo(wafer, waferHome, waferDuration).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
                yield return new WaitForSecondsRealtime(waferDuration);
            }
            for (int i = 0; i < scoops.Length; i++)
            {
                DropScoop(i);
                yield return new WaitForSecondsRealtime(scoopStagger);
            }
            yield return new WaitForSecondsRealtime(scoopFall);
            coneDone = true;
        }

        void DropScoop(int i)
        {
            var s = scoops[i];
            MoveTo(s, scoopHomes[i], scoopFall).SetEase(Ease.InQuad).SetUpdate(true).SetLink(gameObject)
             .OnComplete(() =>
             {
                 Squash(s);
                 // dust where the scoop lands on what is under it
                 Vector3 foot = s.TransformPoint(new Vector3(s.rect.center.x, s.rect.yMin + 4f, 0f));
                 Spawn(dustFrames, foot, 2f);
             });
        }

        // anchoredPosition tween (the DOTween UI shortcuts are not in the project)
        static Tweener MoveTo(RectTransform t, Vector2 to, float duration) =>
            DOTween.To(() => t.anchoredPosition, v => t.anchoredPosition = v, to, duration).SetTarget(t);

        static void Squash(RectTransform t)
        {
            t.DOKill(true);
            t.localScale = new Vector3(1.3f, 0.7f, 1f);
            t.DOScale(1f, 0.35f).SetEase(Ease.OutElastic).SetUpdate(true).SetLink(t.gameObject);
        }

        void ShowMenu(bool instant)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];
                b.DOKill();
                if (instant) b.localScale = Vector3.one;
                else b.DOScale(1f, 0.3f).SetDelay(i * 0.08f).SetEase(Ease.OutBack, 2.5f).SetUpdate(true).SetLink(gameObject);
            }
            if (menu != null) menu.RevealCorner(instant ? 0f : 0.3f);
            if (nameTag != null)
            {
                nameTag.DOKill();
                if (instant) nameTag.localScale = Vector3.one;
                else nameTag.DOScale(1f, 0.3f).SetDelay(0.38f).SetEase(Ease.OutBack, 2.5f).SetUpdate(true).SetLink(gameObject);
            }
            if (versionLabel != null)
            {
                versionLabel.DOKill();
                if (instant) versionLabel.alpha = 1f;
                else DOTween.To(() => versionLabel.alpha, v => versionLabel.alpha = v, 1f, 0.5f).SetTarget(versionLabel).SetDelay(0.3f).SetUpdate(true).SetLink(gameObject);
            }
            if (sprinkles != null) sprinkles.StartRain();
        }

        /// <summary>Jumps to the end of the intro.</summary>
        void SkipIntro()
        {
            if (introDone) return;
            introDone = true;
            if (intro != null) StopCoroutine(intro);
            if (cone != null) StopCoroutine(cone);
            sign.DOKill();
            sign.anchoredPosition = signHome;
            if (wafer != null)
            {
                wafer.DOKill();
                wafer.anchoredPosition = waferHome;
            }
            foreach (var t in titles) t.Finish();
            if (subtitle != null) subtitle.SetActive(true);
            for (int i = 0; i < scoops.Length; i++)
            {
                scoops[i].DOKill();
                scoops[i].anchoredPosition = scoopHomes[i];
                scoops[i].localScale = Vector3.one;
            }
            shakeTime = 0f;
            ShowMenu(true);
        }

        void SparklesAroundTitle()
        {
            if (sparkleFrames == null || sparkleFrames.Length == 0 || titles.Length == 0) return;
            var rt = (RectTransform)titles[0].transform;
            Rect r = rt.rect;
            for (int i = 0; i < 6; i++)
            {
                var local = new Vector3(Random.Range(r.xMin, r.xMax), Random.value < 0.5f ? r.yMax + 2f : r.yMin - 2f, 0f);
                Spawn(sparkleFrames, rt.TransformPoint(local), 1f, i * 0.05f);
            }
        }

        // ---------- Buttons ----------

        void Play()
        {
            if (SceneFader.IsBusy || GameMenu.AnyOpen) return;
            GameSession.Instance.NewRun();
            SceneFader.Load(shopSceneName);
        }

        void OpenRecipes()
        {
            if (menu != null) menu.OpenRecipes();
        }

        void Quit()
        {
            if (GameMenu.AnyOpen) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- Update: skip, shake, idle, fx ----------

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (!introDone && intro != null && SkipPressed()) SkipIntro();

            if (stage != null)
            {
                if (shakeTime > 0f)
                {
                    shakeTime -= dt;
                    float a = shakeAmount;
                    stage.anchoredPosition = stageHome + new Vector2(Mathf.Round(Random.Range(-a, a)), Mathf.Round(Random.Range(-a, a)));
                }
                else stage.anchoredPosition = stageHome;
            }

            if (introDone)
            {
                idleTime += dt;
                for (int i = 0; i < scoops.Length; i++)
                {
                    if (DOTween.IsTweening(scoops[i])) continue;
                    float bob = Mathf.Round(Mathf.Sin(idleTime * bobSpeed + i * 0.9f) * bobHeight);
                    scoops[i].anchoredPosition = scoopHomes[i] + Vector2.up * bob;
                }
            }

            for (int i = flipbooks.Count - 1; i >= 0; i--)
            {
                var f = flipbooks[i];
                f.time += dt;
                if (f.time < 0f)
                {
                    flipbooks[i] = f;
                    continue;
                }
                int frame = (int)(f.time * fxFps);
                if (frame >= f.frames.Length)
                {
                    Destroy(f.image.gameObject);
                    flipbooks.RemoveAt(i);
                    continue;
                }
                f.image.enabled = true;
                f.image.sprite = f.frames[frame];
                flipbooks[i] = f;
            }
        }

        static bool SkipPressed()
        {
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
            var keyboard = Keyboard.current;
            return keyboard != null && keyboard.anyKey.wasPressedThisFrame;
        }

        void Shake(float amount, float duration)
        {
            shakeAmount = amount;
            shakeTime = Mathf.Max(shakeTime, duration);
        }

        void Spawn(Sprite[] frames, Vector3 world, float scale, float delay = 0f)
        {
            if (frames == null || frames.Length == 0 || fxLayer == null) return;
            var go = new GameObject("Fx", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(fxLayer, false);
            // NOTE: sized from the sprite, not SetNativeSize() (before it has a canvas it assumes 100 px per unit)
            rt.sizeDelta = frames[0].rect.size;
            rt.localScale = Vector3.one * scale;
            Vector3 local = fxLayer.InverseTransformPoint(world);
            rt.localPosition = new Vector3(Mathf.Round(local.x), Mathf.Round(local.y), 0f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            image.sprite = frames[0];
            image.enabled = delay <= 0f;
            flipbooks.Add(new Flipbook { image = image, frames = frames, time = -delay });
        }
    }
}
