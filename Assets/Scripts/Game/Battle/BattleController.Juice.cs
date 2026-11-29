using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

using DG.Tweening;

using ScoopBattle.Audio;
using ScoopBattle.Core;

using UnityEngine;
using UnityEngine.Events;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Rewards of the battle:
    /// - every point pops where it was scored and flies into its team's bar, which flashes when it lands
    ///   (the bar only shows the points that already landed);
    /// - numbers grow with their value (gold from <see cref="bigGain"/>), lick multipliers are shown ("x2");
    /// - a crown rides the leading bar, "LEAD!" pops on an overtake, milestone ticks light up;
    /// - finale: hit-stop, slow motion and zoom on the winning lick, confetti, jumping judge;
    /// - MVP: the player's scoop that scored the most Like (licks + status points it caused) in the results.
    /// Feedback hooks (UnityEvents) let you plug sounds or other effects in the Inspector.
    /// </summary>
    public partial class BattleController
    {
        [Header("Juice: numbers")]
        [Tooltip("Gains from this value are gold, bigger, and shake their cone")]
        [SerializeField] float bigGain = 8f;
        [SerializeField] Color bigGainColor = new Color32(0xfa, 0xd8, 0x7d, 0xff);
        [Tooltip("Font size of the smallest and of the biggest numbers")]
        [SerializeField] Vector2 numberSizeRange = new Vector2(5f, 10f);
        [Tooltip("Font size added per point gained")]
        [SerializeField] float numberSizePerPoint = 0.6f;

        [Header("Juice: lead and milestones")]
        [SerializeField] string leadText = "LEAD!";
        [SerializeField] Color leadColor = new Color32(0xfa, 0xd8, 0x7d, 0xff);
        [Tooltip("Advantage needed to take the lead (no flicker on ties)")]
        [SerializeField] float leadMargin = 1f;

        [Header("Juice: finale")]
        [Tooltip("Real seconds the world stays frozen on the winning lick: dim, zoom in, the scoop charges up")]
        [SerializeField] float finaleFreeze = 1f;
        [SerializeField] string finaleText = "FINAL LICK!";
        [Tooltip("Darkness over everything but the winning cone while time is frozen")]
        [Range(0f, 1f)][SerializeField] float finaleDim = 0.5f;
        [Tooltip("Scale the winning scoop charges up to while frozen")]
        [SerializeField] float finaleCharge = 1.3f;
        [Tooltip("Time speed while the last points fly into the bar")]
        [Range(0.05f, 1f)][SerializeField] float finaleSlowMotion = 0.35f;
        [Tooltip("Real seconds of celebration (still zoomed) once the bar is full")]
        [SerializeField] float finaleCelebrate = 0.8f;
        [Tooltip("Camera size multiplier while zoomed on the winning lick")]
        [Range(0.5f, 1f)][SerializeField] float finaleZoom = 0.75f;
        public enum FinaleMusic
        {
            None,
            TapeStop,     // the music halts with time, then spins back up
            StutterRoll,  // DJ build-up: a shorter and shorter loop, dropped when the bar is full
            Muffle        // muffled and slower while frozen
        }

        [Tooltip("What the background music does on the final lick")]
        [SerializeField] FinaleMusic finaleMusic = FinaleMusic.TapeStop;
        [Tooltip("Muffle only: low-pass cutoff (Hz) of the music while frozen, lower = more muffled")]
        [SerializeField] float finaleMusicCutoff = 700f;
        [Tooltip("Muffle only: music pitch while frozen (1 = normal)")]
        [Range(0.5f, 1f)][SerializeField] float finaleMusicPitch = 0.8f;
        [SerializeField] int confettiBurst = 50;
        [SerializeField] int confettiRain = 60;
        [Tooltip("After a win: seconds and confetti per second of the rain over the results")]
        [SerializeField] float confettiStreamDuration = 8f;
        [SerializeField] float confettiStreamRate = 28f;

        [Header("Feedback hooks (sounds, effects)")]
        public UnityEvent onBigLick = new UnityEvent();
        public UnityEvent onLeadChange = new UnityEvent();
        public UnityEvent onMilestone = new UnityEvent();
        public UnityEvent onFinalLick = new UnityEvent();
        public UnityEvent onPlayerWin = new UnityEvent();
        public UnityEvent onPlayerLose = new UnityEvent();

        // Like scored by each scoop: its licks + the status points it caused (hover card, MVP)
        readonly Dictionary<BattleScoop, float> scoredByScoop = new Dictionary<BattleScoop, float>();
        // [judge index, status]: how much of the judge's stack each scoop put there (status points are shared by it)
        readonly Dictionary<BattleScoop, float>[,] statusShares =
            new Dictionary<BattleScoop, float>[2, Enum.GetValues(typeof(StatusType)).Length];
        readonly List<BattleScoop> shareKeys = new List<BattleScoop>();
        readonly BattleScoop[] lastLickBySide = new BattleScoop[2];
        readonly float[] inFlight = new float[2];
        BattleScoop lastLickScoop;
        Action<int> landPlayer;
        Action<int> landOpponent;
        int leader; // 1 player, -1 opponent, 0 nobody yet
        bool timeChanged;

        void SetupJuice()
        {
            landPlayer = amount => Land(BattleSide.Player, amount);
            landOpponent = amount => Land(BattleSide.Opponent, amount);
            playerBar.MilestoneReached += OnMilestone;
            opponentBar.MilestoneReached += OnMilestone;
        }

        LikeBarView Bar(BattleSide side) => side == BattleSide.Player ? playerBar : opponentBar;

        float DisplayedScore(BattleSide side)
        {
            float score = sim.TeamAt(side).Score - inFlight[(int)side];
            return score > 0f ? score : 0f;
        }

        // ---------- Credit (hover card, MVP) ----------

        float ScoredBy(BattleScoop scoop) => scoop != null && scoredByScoop.TryGetValue(scoop, out float v) ? v : 0f;

        void Credit(BattleScoop scoop, float gained)
        {
            if (scoop == null) return;
            scoredByScoop[scoop] = ScoredBy(scoop) + gained;
        }

        int JudgeIndex(Judge judge) => judge == sim.PlayerJudge ? 0 : 1;

        Dictionary<BattleScoop, float> Shares(Judge judge, StatusType status)
        {
            int j = JudgeIndex(judge), s = (int)status;
            return statusShares[j, s] ?? (statusShares[j, s] = new Dictionary<BattleScoop, float>());
        }

        // StatusApplied follows the Licked of the same lick: the applier is the last licked scoop.
        // The shares already there are scaled to what is left of the stack (decay, freeze spent), then the new amount
        // is added: a scoop that adds 1 to a stack of 15 gets 1/16 of the points, not all of them.
        void RememberApplier(Judge judge, StatusType status, int amount)
        {
            if (lastLickScoop == null || amount <= 0) return;
            var shares = Shares(judge, status);
            float before = Mathf.Max(0f, judge.Get(status) - amount);
            float total = 0f;
            foreach (var v in shares.Values) total += v;
            if (before <= 0f || total <= 0f) shares.Clear();
            else if (Mathf.Abs(total - before) > 0.001f)
            {
                float scale = before / total;
                shareKeys.Clear();
                shareKeys.AddRange(shares.Keys);
                foreach (var k in shareKeys) shares[k] *= scale;
            }
            shares.TryGetValue(lastLickScoop, out float mine);
            shares[lastLickScoop] = mine + amount;
        }

        // the points of a status tick go to the scoops that built the stack, in proportion to their share
        void CreditStatus(Judge judge, StatusType status, float gained)
        {
            var shares = Shares(judge, status);
            float total = 0f;
            foreach (var v in shares.Values) total += v;
            if (total <= 0f) return;
            foreach (var pair in shares) Credit(pair.Key, gained * pair.Value / total);
        }

        // ---------- Flying numbers ----------

        void LickNumber(BattleSide side, float gained, float multiplier, Vector3 from)
        {
            string text = Gain(gained);
            // the judge's mood changed the lick: show it ("+8 x2" refreshed, "+1 x0.5" sour)
            if (multiplier > 1.01f || multiplier < 0.99f)
                text += " <size=60%>x" + multiplier.ToString("0.#", CultureInfo.InvariantCulture) + "</size>";
            Color color = gained >= bigGain ? bigGainColor : SideColor(side);
            SpawnNumber(side, text, color, gained, from);
        }

        // numbers born on the same frame on the same side stack up instead of overlapping
        readonly int[] spawnFrame = new int[2];
        readonly int[] spawnCount = new int[2];

        void SpawnNumber(BattleSide side, string text, Color color, float gained, Vector3 from)
        {
            if (fx == null) return;
            int s = (int)side;
            if (spawnFrame[s] == Time.frameCount) spawnCount[s]++;
            else
            {
                spawnFrame[s] = Time.frameCount;
                spawnCount[s] = 0;
            }
            from += new Vector3(UnityEngine.Random.Range(-2, 3), spawnCount[s] * 7f, 0f);
            if (gained >= bigGain && color == SideColor(side)) color = bigGainColor;
            float size = Mathf.Clamp(Mathf.Round(numberSizeRange.x + (gained - 1f) * numberSizePerPoint), numberSizeRange.x, numberSizeRange.y);
            inFlight[(int)side] += gained;
            // amount in hundredths: the arrival callback is a cached Action<int> (no allocation per number)
            fx.FlyNumber(text, color, size, from, Bar(side),
                         side == BattleSide.Player ? landPlayer : landOpponent, Mathf.RoundToInt(gained * 100f));
        }

        void Land(BattleSide side, int hundredths)
        {
            int i = (int)side;
            inFlight[i] -= hundredths / 100f;
            if (inFlight[i] < 0.01f) inFlight[i] = 0f;
            Bar(side).Punch();
        }

        void BigLick(BattleConeView cone)
        {
            var t = cone.transform;
            t.DOKill(true);
            t.DOShakePosition(0.2f, new Vector3(2f, 1f, 0f), 30, 90f, true, true).SetLink(cone.gameObject);
            onBigLick.Invoke();
        }

        // ---------- Lead and milestones ----------

        void UpdateLead()
        {
            float p = DisplayedScore(BattleSide.Player);
            float o = DisplayedScore(BattleSide.Opponent);
            int now = leader;
            if (p - o >= leadMargin) now = 1;
            else if (o - p >= leadMargin) now = -1;
            if (now == leader) return;

            bool overtake = leader != 0;
            leader = now;
            playerBar.SetLeading(leader == 1);
            opponentBar.SetLeading(leader == -1);
            if (!overtake || sim.IsFinished) return;
            // an overtake: "LEAD!" under the bar that took the lead
            var bar = Bar(leader == 1 ? BattleSide.Player : BattleSide.Opponent);
            if (fx != null) fx.Callout(leadText, leadColor, 8f, Center(bar) + Vector3.down * 20f);
            onLeadChange.Invoke();
        }

        void OnMilestone(LikeBarView bar, int index, Vector3 position)
        {
            if (fx != null) fx.Play(fx.sparkle, position);
            onMilestone.Invoke();
        }

        // ---------- Finale ----------

        /// <summary>
        /// 1. The world stops on the winning lick: everything freezes and darkens except the winning cone,
        ///    "FINAL LICK!" pops, the camera slowly closes in while the scoop charges up.
        /// 2. Tick: time restarts in slow motion, the last points fly into the bar.
        /// 3. The bar is full: confetti, the judge jumps; then zoom out and the results.
        /// </summary>
        IEnumerator Finale(BattleOutcome outcome)
        {
            bool playerWon = outcome == BattleOutcome.PlayerWin;
            bool opponentWon = outcome == BattleOutcome.OpponentWin;
            BattleSide winSide = opponentWon ? BattleSide.Opponent : BattleSide.Player;
            BattleConeView winCone = Cone(winSide);
            BattleScoop winScoop = lastLickBySide[(int)winSide];
            int winSlot = winScoop != null ? winScoop.Slot : 1;
            Vector3 focus = winCone.GetSpotCenter(winSlot);
            onFinalLick.Invoke();
            FinaleMusicFreeze();
            if (scoopDetail != null) scoopDetail.Hide();
            hoverCone = null;
            hoverSlot = -1;

            // 1. the world stops
            timeChanged = true;
            Time.timeScale = 0f;
            var dim = CreateDim();
            Canvas lift = LiftAboveDim(winCone);
            Fade(dim, finaleDim, 0.25f);
            Camera cam = Camera.main;
            Vector3 camHome = cam != null ? cam.transform.position : Vector3.zero;
            float sizeHome = cam != null ? cam.orthographicSize : 0f;
            Rect? view = null;
            if (cam != null)
            {
                float size = sizeHome * finaleZoom;
                Vector3 camTo = ClampToCanvas(focus, size, cam.aspect, camHome.z);
                cam.DOOrthoSize(size, finaleFreeze * 0.8f).SetEase(Ease.InOutSine).SetUpdate(true).SetLink(gameObject);
                cam.transform.DOMove(camTo, finaleFreeze * 0.8f)
                   .SetEase(Ease.InOutSine).SetUpdate(true).SetLink(gameObject);
                // the text must fit the zoomed-in view (where the camera ends up)
                float w = size * cam.aspect;
                view = new Rect(camTo.x - w, camTo.y - size, w * 2f, size * 2f);
            }
            float charge = 1f;
            DOTween.To(() => charge, v => { charge = v; winCone.SetHighlight(winSlot, v); }, finaleCharge, finaleFreeze)
                   .SetEase(Ease.InQuad).SetUpdate(true).SetLink(gameObject);
            if (fx != null && outcome != BattleOutcome.Draw)
                // inside the zoomed-in view, off the winning scoops (they are drawn over the dim)
                fx.Callout(finaleText, bigGainColor, 9f, focus + Vector3.up * 20f, true, view, winCone.ScoopsBounds());
            yield return new WaitForSecondsRealtime(finaleFreeze);

            // 2. tick: the last lick lands, in slow motion that speeds back up while the points fly to the bar
            winCone.SetHighlight(winSlot, 1f);
            winCone.Pulse(winSlot);
            Time.timeScale = finaleSlowMotion;
            FinaleMusicTick();
            var speedUp = DOTween.To(() => Time.timeScale, v => Time.timeScale = v, 1f, 0.35f)
                   .SetDelay(0.3f).SetEase(Ease.InQuad).SetUpdate(true).SetLink(gameObject);
            Fade(dim, 0f, 0.3f);
            if (fx != null)
            {
                fx.Play(fx.bite, focus);
                fx.Play(fx.sparkle, focus);
            }
            for (float waited = 0f; inFlight[(int)winSide] > 0f && waited < 2.5f; waited += Time.unscaledDeltaTime)
                yield return null;

            // 3. the bar is full: celebrate (a touch of slow motion on the burst)
            speedUp.Kill();
            Time.timeScale = 0.6f;
            FinaleMusicCelebrate();   // the music bursts back with the confetti
            if (fx != null && outcome != BattleOutcome.Draw)
            {
                Vector3 tip = Bar(winSide).FxTargetPoint;
                fx.Play(fx.sparkle, tip);
                fx.Confetti(tip, confettiBurst / 2, new Vector2(-70f, 70f), new Vector2(20f, 90f));
                fx.Confetti(focus, confettiBurst, new Vector2(-90f, 90f), new Vector2(60f, 170f));
            }
            // the winning cone celebrates: its scoops bounce in a wave (the judges stay on the counter)
            if (outcome != BattleOutcome.Draw) winCone.Celebrate();
            PlayAfterBattleEffects();   // On Victory / On Defeat: Grow, Coin
            yield return new WaitForSecondsRealtime(finaleCelebrate);

            RestoreTime();
            if (lift != null) Destroy(lift);
            if (dim != null) Destroy(dim.gameObject, 0.3f);
            if (cam != null)
            {
                cam.DOOrthoSize(sizeHome, 0.5f).SetEase(Ease.InOutCubic).SetUpdate(true).SetLink(gameObject);
                cam.transform.DOMove(camHome, 0.5f).SetEase(Ease.InOutCubic).SetUpdate(true).SetLink(gameObject);
            }
            if (playerWon)
            {
                if (fx != null)
                {
                    fx.ConfettiRain(confettiRain);
                    fx.ConfettiStream(confettiStreamDuration, confettiStreamRate);
                }
                onPlayerWin.Invoke();
            }
            else if (opponentWon) onPlayerLose.Invoke();

            yield return new WaitForSecondsRealtime(endDelay);
            ShowResult(outcome);
        }

        // ---------- Finale music ----------

        void FinaleMusicFreeze()
        {
            switch (finaleMusic)
            {
                case FinaleMusic.TapeStop: MusicPlayer.TapeStop(Mathf.Min(0.7f, finaleFreeze)); break;
                case FinaleMusic.StutterRoll: MusicPlayer.StartStutter(0.18f, 0.045f, finaleFreeze, 1.15f); break;
                case FinaleMusic.Muffle: MusicPlayer.SetEffect(finaleMusicCutoff, finaleMusicPitch, Mathf.Min(0.6f, finaleFreeze)); break;
            }
        }

        void FinaleMusicTick()
        {
            switch (finaleMusic)
            {
                case FinaleMusic.TapeStop: MusicPlayer.SpinUp(0.75f, 0.35f); break;
                case FinaleMusic.Muffle: MusicPlayer.SetEffect(finaleMusicCutoff * 2.5f, Mathf.Lerp(finaleMusicPitch, 1f, 0.5f), 0.3f); break;
            }
        }

        void FinaleMusicCelebrate()
        {
            switch (finaleMusic)
            {
                case FinaleMusic.TapeStop: MusicPlayer.SpinUp(1f, 0.2f); break;
                case FinaleMusic.StutterRoll: MusicPlayer.StopStutter(); break;
                case FinaleMusic.Muffle: MusicPlayer.ClearEffect(0.35f); break;
            }
        }

        // full-screen dark layer just under the fx (the flying numbers stay visible over it)
        UnityEngine.UI.Image CreateDim()
        {
            if (fx == null) return null;
            var fxRect = (RectTransform)fx.transform;
            var go = new GameObject("FinaleDim", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.layer = fx.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(fxRect.parent, false);
            rt.SetSiblingIndex(fxRect.GetSiblingIndex());
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var image = go.GetComponent<UnityEngine.UI.Image>();
            image.raycastTarget = false;
            image.color = new Color(0.07f, 0.05f, 0.1f, 0f);
            return image;
        }

        void Fade(UnityEngine.UI.Graphic g, float alpha, float duration)
        {
            if (g == null) return;
            g.DOKill();
            Color c = g.color;
            c.a = alpha;
            DOTween.To(() => g.color, v => g.color = v, c, duration).SetTarget(g).SetUpdate(true).SetLink(g.gameObject);
        }

        // the winning cone is drawn over the dim layer (own sorting, removed after the finale)
        static Canvas LiftAboveDim(BattleConeView cone)
        {
            if (cone.GetComponent<Canvas>() != null) return null;
            var canvas = cone.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerID = canvas.rootCanvas.sortingLayerID;
            canvas.sortingOrder = 5;
            return canvas;
        }

        // camera center that keeps the zoomed view inside the 320x180 canvas
        static Vector3 ClampToCanvas(Vector3 focus, float size, float aspect, float z)
        {
            const float halfW = 160f, halfH = 90f;
            float w = size * aspect;
            float x = Mathf.Clamp(focus.x, -halfW + w, halfW - w);
            float y = Mathf.Clamp(focus.y, -halfH + size, halfH - size);
            return new Vector3(Mathf.Round(x), Mathf.Round(y), z);
        }

        void RestoreTime()
        {
            if (!timeChanged) return;
            timeChanged = false;
            Time.timeScale = 1f;
        }

        // ---------- Scoop of the day (front page photo) ----------

        /// <summary>The player's scoop that scored the most Like this battle (null if none scored).</summary>
        BattleScoop BestScoop(out float bestScore)
        {
            BattleScoop best = null;
            bestScore = 0f;
            foreach (var scoop in sim.Player.Scoops)
            {
                float s = ScoredBy(scoop);
                if (s > bestScore)
                {
                    best = scoop;
                    bestScore = s;
                }
            }
            return best;
        }
    }
}
