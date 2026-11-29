using System.Collections;

using ScoopBattle.Audio;
using ScoopBattle.Core;
using ScoopBattle.UI;

using TMPro;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScoopBattle.Flow
{
    /// <summary>
    /// Shop -> battle transition, fighting-game style: the two halves slam in from the sides, on each half the cone
    /// builds up scoop by scoop and the name slides in on a wooden plate, then the VS star crashes in the middle.
    /// The battle scene loads behind the cover; on the way out the cones fly to their exact spots on the battle table
    /// and the halves slide away, so the two cones never "jump".
    /// Lives on the VersusIntro prefab (GameSettings.versusIntroPrefab), on a 320x180 overlay canvas that maps 1:1
    /// onto the battle camera (ortho size 90).
    /// Usage: <c>VersusIntro.Play(prefab, playerTeam, rivalTeam, day, "Battle")</c> (false = no prefab: use SceneFader).
    /// </summary>
    public class VersusIntro : MonoBehaviour
    {
        /// <summary>True from the first frame of the intro until the overlay is gone (battle and buttons wait).</summary>
        public static bool IsPlaying { get; private set; }

        [Header("Layout (320x180 stage, same pixels as the battle table)")]
        [SerializeField] RectTransform stage;
        [SerializeField] CanvasGroup group;
        [SerializeField] RectTransform playerPanel;
        [SerializeField] RectTransform rivalPanel;
        [SerializeField] Image playerRays;
        [SerializeField] Image rivalRays;
        [Tooltip("Full-stage rects with the pivot on the cone center: the cone is spawned inside, at its battle position")]
        [SerializeField] RectTransform playerConeHolder;
        [SerializeField] RectTransform rivalConeHolder;
        [SerializeField] BattleConeView conePrefab;
        [SerializeField] RectTransform playerPlate;
        [SerializeField] RectTransform rivalPlate;
        [SerializeField] TMP_Text playerName;
        [SerializeField] TMP_Text rivalName;
        [SerializeField] RectTransform burst;
        [SerializeField] TMP_Text dayLabel;
        [Tooltip("Small plate behind the DAY label (fades with it)")]
        [SerializeField] Image dayPlate;
        [SerializeField] Image flash;
        [Tooltip("Full-screen fill behind the halves while they cover the screen: no gaps when the stage shakes")]
        [SerializeField] Image backdrop;
        [SerializeField] RectTransform confettiLayer;

        [Header("Cones on the halves")]
        [Tooltip("Cone center offset from its battle spot while on show (pixels)")]
        [SerializeField] Vector2 playerShowOffset = new Vector2(41f, -12f);
        [SerializeField] Vector2 rivalShowOffset = new Vector2(-43f, -12f);
        [Tooltip("1.5 stays crisp at 720p and 1080p (whole screen pixels per art pixel)")]
        [SerializeField] float showScale = 1.5f;
        [SerializeField] float rayAlpha = 0.3f;

        [Header("Timing (real seconds)")]
        [SerializeField] float panelSlam = 0.35f;
        [Tooltip("After the slam: when the player's side starts building up")]
        [SerializeField] float playerDelay = 0.15f;
        [Tooltip("After the slam: when the rival's side starts (same as playerDelay = both together)")]
        [SerializeField] float rivalDelay = 0.15f;
        [Tooltip("Name plate slides in this long after its cone starts building")]
        [SerializeField] float plateDelay = 0.45f;
        [SerializeField] float scoopDelay = 0.11f;
        [SerializeField] float scoopPop = 0.28f;
        [SerializeField] float letterDelay = 0.045f;
        [Tooltip("VS star crashes in this long after the slam")]
        [SerializeField] float burstDelay = 1.7f;
        [Tooltip("Time the full VS screen stays on (the battle scene loads meanwhile); a click or key cuts it short")]
        [SerializeField] float minHold = 2f;
        [Tooltip("The hold can be skipped only after this many seconds of it")]
        [SerializeField] float skipAfter = 0.4f;
        [Tooltip("Seconds into the hold when the preloaded battle scene is switched on: its one heavy frame " +
                 "(Awake of the battle, unload of the shop) lands on a still screen, after the confetti")]
        [SerializeField] float activateAfter = 1.1f;
        [SerializeField] float flyToTable = 0.55f;
        [SerializeField] float panelExit = 0.45f;

        [Header("Music")]
        [Tooltip("VS theme, played once from the first frame (the slam lands on its beat 2). The battle theme starts " +
                 "on its last sample. Empty = the shop music just fades out")]
        [SerializeField] AudioClip music;
        [Tooltip("Seconds of blend between the end of the VS theme and the start of the battle theme")]
        [Min(0f)][SerializeField] float musicBlend = 0.4f;

        [Header("Juice")]
        [SerializeField] float slamShake = 3f;
        [SerializeField] float burstShake = 6f;
        [SerializeField] Sprite[] confettiFrames;
        [SerializeField]
        Color[] confettiColors =
        {
            new Color32(0xfa, 0xd8, 0x7d, 0xff), new Color32(0xf2, 0x98, 0xa6, 0xff), new Color32(0x9a, 0xe3, 0xa8, 0xff),
            new Color32(0x8c, 0xd0, 0xe6, 0xff), new Color32(0xfc, 0xf6, 0xe5, 0xff),
        };
        [SerializeField] int confettiCount = 28;

        BattleConeView playerCone;
        BattleConeView rivalCone;
        float shakeAmount;
        float shakeTime;
        float idleTime;
        bool idle;

        struct Bit
        {
            public RectTransform rect;
            public Image image;
            public Vector2 velocity;
            public float life;
            public int frame;
        }

        Bit[] bits;

        /// <summary>Starts the intro and the scene change. Returns false (nothing started) when the prefab is missing.</summary>
        public static bool Play(GameObject prefab, BattleTeam player, BattleTeam rival, int day, string battleScene)
        {
            if (IsPlaying) return true;
            if (prefab == null || prefab.GetComponent<VersusIntro>() == null) return false;
            var intro = Instantiate(prefab).GetComponent<VersusIntro>();
            DontDestroyOnLoad(intro.gameObject);
            intro.StartCoroutine(intro.Run(player, rival, day, battleScene));
            return true;
        }

        void OnDestroy() => IsPlaying = false;   // only one intro exists at a time

        // ---------- Sequence ----------

        IEnumerator Run(BattleTeam player, BattleTeam rival, int day, string battleScene)
        {
            IsPlaying = true;
            group.blocksRaycasts = true;
            if (!MusicPlayer.PlayStinger(music, musicBlend)) MusicPlayer.FadeOutCurrent(panelSlam + burstDelay);

            playerCone = SpawnCone(playerConeHolder, player, 0f);
            rivalCone = SpawnCone(rivalConeHolder, rival, 244f);
            playerName.text = player.Name;
            rivalName.text = rival.Name;
            playerName.maxVisibleCharacters = 0;
            rivalName.maxVisibleCharacters = 0;
            dayLabel.text = $"DAY {day}";
            SetupStart();

            // 1. the halves slam in from the sides; the battle starts loading behind them, switched off for now
            BuildConfetti();
            Scene previous = SceneManager.GetActiveScene();
            var load = SceneManager.LoadSceneAsync(battleScene, LoadSceneMode.Additive);
            load.allowSceneActivation = false;
            yield return Tween(panelSlam, k =>
            {
                float e = EaseOutBack(k, 1.2f);
                playerPanel.anchoredPosition = new Vector2(Mathf.LerpUnclamped(-340f, 0f, e), 0f);
                rivalPanel.anchoredPosition = new Vector2(Mathf.LerpUnclamped(340f, 0f, e), 0f);
            });
            backdrop.enabled = true;
            Shake(slamShake);
            Flash(0.55f);

            // 2. one side at a time: rays, cone built scoop by scoop, then the name
            StartCoroutine(SideIn(playerRays, playerCone, playerConeHolder, playerShowOffset, playerPlate, playerName, playerDelay));
            StartCoroutine(SideIn(rivalRays, rivalCone, rivalConeHolder, rivalShowOffset, rivalPlate, rivalName, rivalDelay));

            // 3. VS!
            yield return Wait(burstDelay);
            yield return BurstIn();
            idle = true;

            // 4. hold the VS screen; once the confetti is gone the loaded battle is switched on (the heavy frame),
            //    a click / key / tap skips the rest of the hold
            float held = 0f;
            bool skip = false, switched = false;
            while (!load.isDone || !switched || (held < minHold && !skip))
            {
                held += Time.unscaledDeltaTime;
                if (held >= skipAfter && SkipPressed()) skip = true;
                if (!load.allowSceneActivation && load.progress >= 0.9f && (held >= activateAfter || skip))
                {
                    // the shop's EventSystem goes first, so it never meets the battle's (a frame without one is harmless);
                    // its camera and AudioListener stay on until the battle is in (never a frame without them)
                    SetEnabled<UnityEngine.EventSystems.EventSystem>(previous, false);
                    // sceneLoaded runs right after the battle's Awake/OnEnable, before any audio update:
                    // the shop's listener goes off there, so there is exactly one listener on every frame
                    UnityEngine.Events.UnityAction<Scene, LoadSceneMode> onLoaded = null;
                    onLoaded = (scene, mode) =>
                    {
                        if (scene.name != battleScene) return;
                        SceneManager.sceneLoaded -= onLoaded;
                        SetEnabled<AudioListener>(previous, false);
                    };
                    SceneManager.sceneLoaded += onLoaded;
                    load.allowSceneActivation = true;
                }
                if (load.isDone && !switched)
                {
                    switched = true;
                    Scene battle = SceneManager.GetSceneByName(battleScene);
                    if (battle.IsValid()) SceneManager.SetActiveScene(battle);
                    if (previous.IsValid() && previous.isLoaded && previous != battle) SceneManager.UnloadSceneAsync(previous);
                }
                yield return null;
            }
            idle = false;

            // 5. cones fly to the table while the rest clears, then the halves slide away
            Vector2 pFrom = playerConeHolder.anchoredPosition, rFrom = rivalConeHolder.anchoredPosition;
            Vector3 burstFrom = burst.localScale;
            yield return Tween(flyToTable, k =>
            {
                float e = EaseInOut(k);
                playerConeHolder.anchoredPosition = Vector2.Lerp(pFrom, Vector2.zero, e);
                rivalConeHolder.anchoredPosition = Vector2.Lerp(rFrom, Vector2.zero, e);
                playerConeHolder.localScale = rivalConeHolder.localScale = Vector3.one * Mathf.Lerp(showScale, 1f, e);
                burst.localScale = burstFrom * (1f - EaseIn(k));
                burst.localEulerAngles = new Vector3(0f, 0f, 90f * EaseIn(k));
                SetRays(rayAlpha * (1f - k));
                SetDayAlpha(1f - k);
                playerPlate.anchoredPosition = new Vector2(playerPlate.anchoredPosition.x, Mathf.Lerp(-151f, -200f, EaseIn(k)));
                rivalPlate.anchoredPosition = new Vector2(rivalPlate.anchoredPosition.x, Mathf.Lerp(-151f, -200f, EaseIn(k)));
            });

            backdrop.enabled = false;
            yield return Tween(panelExit, k =>
            {
                float e = EaseIn(k);
                playerPanel.anchoredPosition = new Vector2(Mathf.Lerp(0f, -360f, e), 0f);
                rivalPanel.anchoredPosition = new Vector2(Mathf.Lerp(0f, 360f, e), 0f);
            });

            IsPlaying = false;
            Destroy(gameObject);
        }

        static void SetEnabled<T>(Scene scene, bool enabled) where T : Behaviour
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponentsInChildren<T>(true)) component.enabled = enabled;
        }

        void SetupStart()
        {
            playerPanel.anchoredPosition = new Vector2(-340f, 0f);
            rivalPanel.anchoredPosition = new Vector2(340f, 0f);
            SetRays(0f);
            playerPlate.anchoredPosition = new Vector2(playerPlate.anchoredPosition.x, -200f);
            rivalPlate.anchoredPosition = new Vector2(rivalPlate.anchoredPosition.x, -200f);
            burst.localScale = Vector3.zero;
            SetDayAlpha(0f);
            SetAlpha(flash, 0f);
            backdrop.enabled = false;
            foreach (var holder in new[] { playerConeHolder, rivalConeHolder }) holder.localScale = Vector3.zero;
        }

        BattleConeView SpawnCone(RectTransform holder, BattleTeam team, float shiftX)
        {
            BattleConeView cone = Instantiate(conePrefab, holder, false);
            var rect = (RectTransform)cone.transform;
            rect.anchoredPosition += new Vector2(shiftX, 0f);
            cone.Show(team);
            cone.Paused = true;
            cone.enabled = false;   // NOTE: its Update drives the scoop scales; the intro animates them instead
            foreach (var graphic in cone.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            return cone;
        }

        IEnumerator SideIn(Image rays, BattleConeView cone, RectTransform holder, Vector2 offset,
                           RectTransform plate, TMP_Text label, float delay)
        {
            yield return Wait(delay);
            StartCoroutine(Tween(0.3f, k => SetAlpha(rays, rayAlpha * k)));
            StartCoroutine(BuildCone(cone, holder, offset, 0f));
            yield return Wait(plateDelay);
            yield return PlateIn(plate, label, 0f);
        }

        static bool SkipPressed()
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            var touch = UnityEngine.InputSystem.Touchscreen.current;
            return (mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (keyboard != null && keyboard.anyKey.wasPressedThisFrame)
                || (touch != null && touch.primaryTouch.press.wasPressedThisFrame);
        }

        IEnumerator BuildCone(BattleConeView cone, RectTransform holder, Vector2 offset, float delay)
        {
            holder.anchoredPosition = offset;
            var scoops = new RectTransform[6];
            var rest = new Vector2[6];
            for (int i = 0; i < scoops.Length; i++)
            {
                if (cone.ScoopAt(i) == null) continue;
                scoops[i] = cone.GetSpot(i);
                rest[i] = scoops[i].anchoredPosition;
                scoops[i].localScale = Vector3.zero;
            }

            yield return Wait(delay);
            // the empty cone pops on its stand
            StartCoroutine(Tween(0.22f, k => holder.localScale = Vector3.one * showScale * EaseOutBack(k, 2f)));
            yield return Wait(0.12f);

            // scoops drop in from above, bottom row first, with a squash on landing
            for (int i = 0; i < scoops.Length; i++)
            {
                if (scoops[i] == null) continue;
                RectTransform s = scoops[i];
                Vector2 target = rest[i];
                StartCoroutine(Tween(scoopPop, k =>
                {
                    float fall = 1f - EaseOutBounce(k);
                    s.anchoredPosition = target + new Vector2(0f, Mathf.Round(18f * fall));
                    float squash = k > 0.55f ? Mathf.Sin((k - 0.55f) / 0.45f * Mathf.PI) * 0.25f : 0f;
                    float grow = Mathf.Min(1f, k * 3f);
                    s.localScale = new Vector3(grow * (1f + squash), grow * (1f - squash), 1f);
                }));
                yield return Wait(scoopDelay);
            }
        }

        IEnumerator PlateIn(RectTransform plate, TMP_Text label, float delay)
        {
            yield return Wait(delay);
            float x = plate.anchoredPosition.x;
            yield return Tween(0.25f, k => plate.anchoredPosition = new Vector2(x, Mathf.LerpUnclamped(-200f, -151f, EaseOutBack(k, 1.6f))));
            label.ForceMeshUpdate();
            int count = label.textInfo.characterCount;
            for (int i = 1; i <= count; i++)
            {
                label.maxVisibleCharacters = i;
                yield return Wait(letterDelay);
            }
        }

        IEnumerator BurstIn()
        {
            yield return Tween(0.16f, k =>
            {
                float e = EaseIn(k);
                burst.localScale = Vector3.one * Mathf.Lerp(3.2f, 1f, e);
                burst.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(-40f, 0f, e));
            });
            Shake(burstShake);
            Flash(0.7f);
            SpawnConfetti();
            StartCoroutine(Tween(0.25f, k => burst.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(k * Mathf.PI) * (1f - k))));
            StartCoroutine(Tween(0.3f, SetDayAlpha));
        }

        // ---------- Per frame: shake, idle bob, confetti, flash ----------

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);   // a slow frame must not make the confetti jump

            if (shakeTime > 0f)
            {
                shakeTime -= dt;
                float a = shakeAmount * Mathf.Clamp01(shakeTime / 0.3f);
                stage.anchoredPosition = new Vector2(Mathf.Round(Random.Range(-a, a)), Mathf.Round(Random.Range(-a, a)));
            }
            else stage.anchoredPosition = Vector2.zero;

            if (idle)
            {
                idleTime += dt;
                float bob = Mathf.Round(Mathf.Sin(idleTime * 4f) * 1.5f);
                playerConeHolder.anchoredPosition = playerShowOffset + new Vector2(0f, bob);
                rivalConeHolder.anchoredPosition = rivalShowOffset + new Vector2(0f, -bob);
                burst.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin(idleTime * 9f));
            }

            if (flash.color.a > 0f) SetAlpha(flash, Mathf.Max(0f, flash.color.a - dt * 4f));

            if (bits == null) return;
            for (int i = 0; i < bits.Length; i++)
            {
                if (bits[i].life <= 0f) continue;
                bits[i].life -= dt;
                bits[i].velocity += new Vector2(0f, -160f) * dt;
                bits[i].velocity *= 1f - 1.5f * dt;
                bits[i].rect.anchoredPosition += bits[i].velocity * dt;
                if (bits[i].life <= 0f)
                {
                    bits[i].rect.gameObject.SetActive(false);
                    continue;
                }
                if (confettiFrames.Length > 0)   // life > 0 here, so the frame index is never negative
                {
                    int frame = (int)((bits[i].life + i) * 12f) % confettiFrames.Length;
                    if (frame != bits[i].frame)   // a new sprite dirties the graphic: only when it really changes
                    {
                        bits[i].frame = frame;
                        bits[i].image.sprite = confettiFrames[frame];
                    }
                }
            }
        }

        // the pieces are made hidden at the start of the intro, so the VS frame only switches them on
        void BuildConfetti()
        {
            if (bits != null || confettiFrames == null || confettiFrames.Length == 0 || confettiLayer == null) return;
            bits = new Bit[confettiCount];
            for (int i = 0; i < bits.Length; i++)
            {
                var go = new GameObject("Confetto", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)go.transform;
                rect.SetParent(confettiLayer, false);
                rect.sizeDelta = new Vector2(3f, 3f);
                var image = go.GetComponent<Image>();
                image.sprite = confettiFrames[0];
                image.raycastTarget = false;
                image.color = confettiColors[i % confettiColors.Length];
                go.SetActive(false);
                bits[i] = new Bit { rect = rect, image = image, life = 0f, frame = 0 };
            }
        }

        void SpawnConfetti()
        {
            BuildConfetti();
            if (bits == null) return;
            for (int i = 0; i < bits.Length; i++)
            {
                float angle = Random.Range(20f, 160f) * Mathf.Deg2Rad;
                float speed = Random.Range(90f, 190f);
                bits[i].rect.anchoredPosition = Vector2.zero;
                bits[i].velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
                bits[i].life = Random.Range(0.9f, 1.6f);
                bits[i].rect.gameObject.SetActive(true);
            }
        }

        void Shake(float amount)
        {
            shakeAmount = amount;
            shakeTime = 0.3f;
        }

        void Flash(float alpha) => SetAlpha(flash, alpha);

        void SetRays(float alpha)
        {
            SetAlpha(playerRays, alpha);
            SetAlpha(rivalRays, alpha);
        }

        void SetDayAlpha(float alpha)
        {
            SetAlpha(dayLabel, alpha);
            if (dayPlate != null) SetAlpha(dayPlate, alpha);
        }

        static void SetAlpha(Graphic g, float a)
        {
            Color c = g.color;
            c.a = a;
            g.color = c;
        }

        // ---------- Tweens ----------

        static IEnumerator Tween(float duration, System.Action<float> step)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                step(t / duration);
                yield return null;
            }
            step(1f);
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        static float EaseIn(float k) => k * k;
        static float EaseInOut(float k) => k * k * (3f - 2f * k);

        static float EaseOutBack(float k, float overshoot)
        {
            k -= 1f;
            return 1f + k * k * ((overshoot + 1f) * k + overshoot);
        }

        static float EaseOutBounce(float k)
        {
            if (k < 1f / 2.75f) return 7.5625f * k * k;
            if (k < 2f / 2.75f) { k -= 1.5f / 2.75f; return 7.5625f * k * k + 0.75f; }
            if (k < 2.5f / 2.75f) { k -= 2.25f / 2.75f; return 7.5625f * k * k + 0.9375f; }
            k -= 2.625f / 2.75f;
            return 7.5625f * k * k + 0.984375f;
        }
    }
}
