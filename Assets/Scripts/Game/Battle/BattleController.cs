using System.Collections;
using System.Globalization;

using ScoopBattle.Core;
using ScoopBattle.Flow;
using ScoopBattle.Online;

using TMPro;

using UnityEngine;
using UnityEngine.InputSystem;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Runs the battle simulation and drives its views (this file); rewards and feedback
    /// (flying numbers, lead, milestones, finale, MVP) are in BattleController.Juice.cs.
    /// </summary>
    public partial class BattleController : MonoBehaviour
    {
        [Header("Cones and bars")]
        [SerializeField] BattleConeView playerCone;
        [SerializeField] BattleConeView opponentCone;
        [SerializeField] LikeBarView playerBar;
        [SerializeField] LikeBarView opponentBar;

        [Header("Judges")]
        [Tooltip("Starts in front of the player's cone")]
        [SerializeField] JudgeView playerJudge;
        [Tooltip("Starts in front of the opponent's cone")]
        [SerializeField] JudgeView opponentJudge;
        [Tooltip("Statuses of the judge sitting at the player's seat")]
        [SerializeField] StatusRowView playerSeatStatuses;
        [SerializeField] StatusRowView opponentSeatStatuses;

        [Header("HUD")]
        [SerializeField] TMP_Text dayLabel;
        [SerializeField] TMP_Text targetLabel;
        [SerializeField] ClockView clock;
        [SerializeField] ShiftBannerView shiftBanner;
        [SerializeField] BattleFx fx;
        [Tooltip("End of day front page (Newspaper prefab)")]
        [SerializeField] NewspaperView newspaperPrefab;

        [Header("Statuses as keywords")]
        [Tooltip("Icon, name and color of each status")]
        [SerializeField] StatusIconCatalog statusCatalog;
        [Tooltip("Keyword tooltip: pill hover and the first-time intro of each status")]
        [SerializeField] StatusTooltipView statusTooltip;
        [Tooltip("Seconds a status icon takes to fly from the licked scoop to the judge's pill")]
        [SerializeField] float statusFlyDuration = 0.4f;
        [SerializeField] float statusFlyArc = 12f;
        [Tooltip("Open the tooltip (with slow motion) the first time each status triggers. " +
                 "Off = the tooltip only opens when hovering a status pill.")]
        [SerializeField] bool introduceNewStatuses;
        [Tooltip("Simulation speed while a status is introduced for the first time (slow motion)")]
        [Range(0f, 1f)][SerializeField] float introSpeed = 0.15f;
        [Tooltip("Real seconds the first-time intro of a status stays on screen")]
        [SerializeField] float introDuration = 2.8f;
        [TextArea][SerializeField] string shiftIntroText = "Also once when a bar passes half the target.";
        [Tooltip("Where the Shift intro tooltip points (e.g. the SHIFT banner). Empty = the judge")]
        [SerializeField] RectTransform shiftIntroAnchor;

        [Header("Scoop details")]
        [Tooltip("Card that follows the hovered scoop (stats, licks and Like scored so far). " +
                 "Holding the right button on the scoop also opens its status explanations (same as the shop).")]
        [SerializeField] ScoopDetailView scoopDetail;
        [Tooltip("Arrows from the hovered scoop to the scoops its effects reach (sorting: above the cone " +
                 "lifted in the finale (5), below the effect texts (110) and the card (150))")]
        [SerializeField] EffectArrows effectArrows = new EffectArrows();

        [Header("Pacing")]
        [SerializeField] float startDelay = 1f;
        [SerializeField] float endDelay = 1.2f;
        [SerializeField] float fastSpeed = 2f;

        [Header("Colors")]
        [SerializeField] Color playerTextColor = new Color32(255, 241, 232, 255);
        [SerializeField] Color opponentTextColor = new Color32(255, 241, 232, 255);
        [SerializeField] Color voracityColor = new Color32(255, 163, 0, 255);
        [SerializeField] Color tastinessColor = new Color32(255, 119, 168, 255);

        GameSession session;
        BattleConfig config;
        BattleSimulation sim;
        float accumulator;
        float startTimer;
        float speed = 1f;
        RunStep nextStep;

        struct Intro
        {
            public StatusType status;
            public int amount;
            public BattleSide seat;
        }

        readonly System.Collections.Generic.Queue<Intro> intros = new System.Collections.Generic.Queue<Intro>();
        readonly bool[] introQueued = new bool[System.Enum.GetValues(typeof(StatusType)).Length];
        float introTimer;
        Vector3 lastLickSpot;
        System.Action<int> punchPlayerSeat;
        System.Action<int> punchOpponentSeat;

        BattleConeView hoverCone;
        int hoverSlot = -1;
        int hoverLicks = -1;
        int hoverScored = -1;
        int hoverStats = -1;

        void Start()
        {
            session = GameSession.Instance;
            session.EnsureRun();
            config = session.Settings.battleConfig;
            int day = session.Day;

            BattleTeam player = TeamBuilder.FromRun(session.Shop.State, "You");
            OpponentTeam opponentTeam = session.TakePendingOpponent() ?? session.Opponents?.GetOpponent(day, session.Rng);
            BattleTeam opponent = TeamBuilder.FromOpponent(opponentTeam, session.Settings.scoopDatabase, session.Settings.shopConfig);

            if (player.Scoops.Count == 0)
            {
                Debug.Log("[Battle] Empty cone: using a practice team.");
                player = TeamBuilder.FromOpponent(session.Opponents?.GetOpponent(day, session.Rng), session.Settings.scoopDatabase, session.Settings.shopConfig);
            }

            sim = new BattleSimulation(player, opponent, config, config.TargetForDay(day));
            sim.Licked += OnLicked;
            sim.StatusApplied += OnStatusApplied;
            sim.StatusScored += OnStatusScored;
            sim.JudgeFrozen += OnJudgeFrozen;
            sim.JudgeThawed += OnJudgeThawed;
            sim.Shifted += OnShifted;
            sim.Finished += OnFinished;
            sim.EffectTriggered += OnEffectTriggered;
            sim.EffectReached += OnEffectReached;

            playerCone.Show(sim.Player);
            opponentCone.Show(sim.Opponent);
            foreach (var cone in new[] { playerCone, opponentCone })
            {
                cone.ScoopHovered += OnScoopHovered;
                cone.ScoopPressed += OnScoopPressed;
            }
            Vector2 playerSeat = ((RectTransform)playerJudge.transform).anchoredPosition;
            Vector2 opponentSeat = ((RectTransform)opponentJudge.transform).anchoredPosition;
            playerJudge.Bind(sim.PlayerJudge, playerSeat, opponentSeat);
            opponentJudge.Bind(sim.OpponentJudge, playerSeat, opponentSeat);

            if (playerSeatStatuses != null)
            {
                playerSeatStatuses.Bind(config);
                punchPlayerSeat = playerSeatStatuses.PunchIndex;
            }
            if (opponentSeatStatuses != null)
            {
                opponentSeatStatuses.Bind(config);
                punchOpponentSeat = opponentSeatStatuses.PunchIndex;
            }

            if (dayLabel != null) dayLabel.text = $"DAY {day}";
            if (targetLabel != null) targetLabel.text = sim.Target.ToString();
            playerBar.Set(0f, sim.Target, true);
            opponentBar.Set(0f, sim.Target, true);
            RefreshStatuses();
            SetupJuice();
            startTimer = startDelay;
        }

        void Update()
        {
            if (sim == null) return;
            if (VersusIntro.IsPlaying) return;   // the VS intro still covers the table (and Space skips it, not fast mode)

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
                speed = Mathf.Approximately(speed, 1f) ? fastSpeed : 1f;

            if (startTimer > 0f)
            {
                startTimer -= Time.deltaTime;
                return;
            }

            if (introTimer > 0f)
            {
                introTimer -= Time.unscaledDeltaTime;
                if (introTimer <= 0f && statusTooltip != null) statusTooltip.Hide();
            }

            if (!sim.IsFinished)
            {
                // slow motion while a status is introduced
                accumulator += Time.deltaTime * speed * (introTimer > 0f ? introSpeed : 1f);
                float step = config.simulationStep;
                while (accumulator >= step && !sim.IsFinished)
                {
                    sim.Step(step);
                    accumulator -= step;
                }
            }

            // the bars only take the points that already landed (the rest are still flying in)
            playerBar.Set(DisplayedScore(BattleSide.Player), sim.Target);
            opponentBar.Set(DisplayedScore(BattleSide.Opponent), sim.Target);
            UpdateLead();
            // no anticipation shiver once the battle is over (finale and result panels)
            playerCone.Paused = sim.IsFinished || sim.JudgeAt(BattleSide.Player).IsFrozen;
            opponentCone.Paused = sim.IsFinished || sim.JudgeAt(BattleSide.Opponent).IsFrozen;
            if (clock != null) clock.Show(sim.Time);
            RefreshStatuses();
            // after the pills were refreshed, so the new one is visible and placed
            if (introTimer <= 0f && intros.Count > 0 && !sim.IsFinished) StartIntro(intros.Dequeue());
            // the hover card follows the licks live
            // (licks, and the status points credited to it)
            var hovered = HoveredScoop;
            if (hovered != null && (hovered.Licks != hoverLicks || Mathf.FloorToInt(ScoredBy(hovered)) != hoverScored
                                    || hovered.StatVersion != hoverStats))   // a Boost / Grow changed its stats
                RefreshHoverCard();
            effectArrows.Nudge();
        }

        // ---------- Hover card ----------

        BattleScoop HoveredScoop => hoverCone != null ? hoverCone.ScoopAt(hoverSlot) : null;

        void OnScoopHovered(BattleConeView cone, int slot, bool entered)
        {
            if (scoopDetail == null) return;
            if (entered)
            {
                var scoop = cone.ScoopAt(slot);
                if (scoop == null) return;
                if (cone != hoverCone || slot != hoverSlot) scoopDetail.StatusTooltipOpen = false;
                hoverCone = cone;
                hoverSlot = slot;
                RefreshHoverCard();
                effectArrows.Show(scoop.Data, slot, cone);   // the scoops its effects reach
            }
            else if (cone == hoverCone && slot == hoverSlot)
            {
                hoverCone = null;
                hoverSlot = -1;
                scoopDetail.Hide();
                effectArrows.Clear();
            }
        }

        // right button held on the hovered scoop: its status explanations too
        void OnScoopPressed(BattleConeView cone, int slot, bool down)
        {
            if (scoopDetail == null) return;
            if (down && (cone != hoverCone || slot != hoverSlot)) OnScoopHovered(cone, slot, true);
            if (down || (cone == hoverCone && slot == hoverSlot)) scoopDetail.StatusTooltipOpen = down;
        }

        void RefreshHoverCard()
        {
            var scoop = HoveredScoop;
            if (scoop == null) return;
            hoverLicks = scoop.Licks;
            hoverStats = scoop.StatVersion;
            hoverScored = Mathf.FloorToInt(ScoredBy(scoop));
            float scored = ScoredBy(scoop);
            // docked under the cone: never over the scoops or the judges
            scoopDetail.ShowBattleScoop(scoop, scored, hoverCone.GetSpot(hoverSlot), hoverCone.CenterSpot);
        }

        // ---------- First-time intro of a status ----------

        StatusRowView RowAtSeat(BattleSide seat) => seat == BattleSide.Player ? playerSeatStatuses : opponentSeatStatuses;

        void QueueIntro(StatusType status, int amount, BattleSide seat)
        {
            if (!introduceNewStatuses || statusTooltip == null || introQueued[(int)status]) return;
            if (!StatusDiscovery.IsNew(status, StatusDiscovery.Context.Battle)) return;
            introQueued[(int)status] = true;
            intros.Enqueue(new Intro { status = status, amount = amount, seat = seat });
        }

        void StartIntro(Intro intro)
        {
            Canvas.ForceUpdateCanvases();
            RectTransform target = null;
            if (intro.status == StatusType.Shift)
                target = shiftIntroAnchor != null && shiftIntroAnchor.gameObject.activeInHierarchy ? shiftIntroAnchor : null;
            else
            {
                var row = RowAtSeat(intro.seat);
                var pill = row != null ? row.PillRect(intro.status) : null;
                // the pill may be gone already (short statuses): point at the row where it appears
                if (pill != null && pill.gameObject.activeInHierarchy) target = pill;
                else if (row != null) target = (RectTransform)row.transform;
            }
            if (target == null) target = (RectTransform)ViewOf(sim.JudgeAt(intro.seat)).transform;

            statusTooltip.Clear();
            if (intro.status == StatusType.Shift) statusTooltip.Add(intro.status, shiftIntroText, config);
            else statusTooltip.Add(intro.status, intro.amount, config);
            // NEW badge shown, then the status counts as met in battle (the intro never plays again)
            statusTooltip.ShowBeside(target, StatusTooltipView.Side.Auto, null, StatusDiscovery.Context.Battle);
            StatusDiscovery.MarkSeen(intro.status, StatusDiscovery.Context.Battle);
            introTimer = introDuration;
            if (fx != null) fx.Play(fx.sparkle, Center(target));
        }

        void RefreshStatuses()
        {
            if (playerSeatStatuses != null) playerSeatStatuses.Show(sim.JudgeAt(BattleSide.Player));
            if (opponentSeatStatuses != null) opponentSeatStatuses.Show(sim.JudgeAt(BattleSide.Opponent));
        }

        // ---------- Simulation events ----------

        BattleConeView Cone(BattleSide side) => side == BattleSide.Player ? playerCone : opponentCone;
        JudgeView ViewOf(Judge judge) => judge == sim.PlayerJudge ? playerJudge : opponentJudge;
        Color SideColor(BattleSide side) => side == BattleSide.Player ? playerTextColor : opponentTextColor;

        static string Gain(float value)
        {
            float rounded = Mathf.Round(value);
            if (value >= 10f || Mathf.Abs(value - rounded) < 0.05f) return "+" + rounded.ToString("0", CultureInfo.InvariantCulture);
            return "+" + value.ToString("0.#", CultureInfo.InvariantCulture);
        }

        static Vector3 Center(Component c)
        {
            var rt = (RectTransform)c.transform;
            return rt.TransformPoint(rt.rect.center);
        }

        void OnLicked(BattleTeam team, BattleScoop scoop, Judge judge, float gained)
        {
            Credit(scoop, gained);
            BattleConeView cone = Cone(team.Side);
            cone.Pulse(scoop.Slot);
            ViewOf(judge).PlayEat();
            Vector3 spot = cone.GetSpotCenter(scoop.Slot);
            lastLickSpot = spot; // the statuses of this lick fly from here (StatusApplied follows Licked)
            lastLickScoop = scoop;
            lastLickBySide[(int)team.Side] = scoop;
            if (fx == null) return;
            fx.Play(fx.bite, spot);
            LickNumber(team.Side, gained, judge.LikingMultiplier(config), spot + Vector3.up * 8f);
            fx.Play(fx.heart, Center(ViewOf(judge)) + Vector3.up * 18f);
            if (gained >= bigGain) BigLick(cone);
        }

        void OnStatusApplied(Judge judge, StatusType status, int amount)
        {
            QueueIntro(status, amount, judge.Seat);
            RememberApplier(judge, status, amount);
            if (fx == null) return;
            if (status == StatusType.Astringency) fx.Play(fx.drop, Center(ViewOf(judge)) + Vector3.up * 10f);
            else if (status == StatusType.Freeze) fx.Play(fx.snow, Center(ViewOf(judge)) + new Vector3(12f, 14f, 0f));

            // the status visibly travels from the scoop onto the judge's pill, which punches on arrival
            var row = RowAtSeat(judge.Seat);
            Sprite icon = statusCatalog != null ? statusCatalog.IconFor(status) : null;
            var pill = row != null ? row.PillRect(status) : null;
            if (icon != null && pill != null)
                fx.Fly(icon, lastLickSpot, pill, statusFlyDuration, statusFlyArc,
                       judge.Seat == BattleSide.Player ? punchPlayerSeat : punchOpponentSeat, (int)status);
        }

        void OnStatusScored(BattleTeam team, Judge judge, StatusType status, float gained)
        {
            CreditStatus(judge, status, gained);
            if (fx == null) return;
            Color color = statusCatalog != null ? statusCatalog.ColorFor(status)
                : status == StatusType.Tastiness ? tastinessColor : voracityColor;
            // the points come out of the pill that scored them
            var row = RowAtSeat(judge.Seat);
            var pill = row != null ? row.PillRect(status) : null;
            Vector3 from = pill != null && pill.gameObject.activeInHierarchy
                ? Center(pill) + Vector3.up * 8f
                : Center(ViewOf(judge)) + Vector3.up * 24f;
            // then they fly into the bar of the team in front of that judge
            SpawnNumber(team.Side, Gain(gained), color, gained, from);
        }

        void OnJudgeFrozen(Judge judge)
        {
            if (fx == null) return;
            Vector3 center = Center(ViewOf(judge));
            fx.Play(fx.snow, center);
            fx.Text("FROZEN!", new Color32(41, 173, 255, 255), center + Vector3.up * 30f);
        }

        void OnJudgeThawed(Judge judge)
        {
            if (fx == null) return;
            Vector3 center = Center(ViewOf(judge));
            fx.Play(fx.sparkle, center + Vector3.up * 10f);
            fx.Text("REFRESHED!", tastinessColor, center + Vector3.up * 30f);
        }

        void OnShifted(ShiftReason reason)
        {
            QueueIntro(StatusType.Shift, 0, BattleSide.Player);
            TutorialShifted?.Invoke();
            if (shiftBanner != null) shiftBanner.Show("SHIFT!");
            if (fx == null) return;
            fx.Play(fx.swoosh, Center(playerJudge));
            fx.Play(fx.swoosh, Center(opponentJudge));
        }

        // ---------- Scoop effects ----------

        // On Victory / On Defeat fire on the winning lick, while the finale freezes the world:
        // their sparkles wait for the celebration (Finale calls PlayAfterBattleEffects)
        struct AfterBattleFx
        {
            public BattleScoop source;
            public BattleScoop target;   // null = the trigger itself
            public ScoopEffect effect;
            public float value;
        }

        [Tooltip("Floating effect texts (HURRY!, BOOST!, GROW!, +2 COIN, +1 Like, -5% Cooldown...), during the battle " +
                 "and for On Victory / On Defeat at the end. Off: only sparkles / swooshes")]
        [UnityEngine.Serialization.FormerlySerializedAs("effectTextsInBattle")]
        [SerializeField] bool effectTexts = false;

        readonly System.Collections.Generic.List<AfterBattleFx> afterBattleFx = new System.Collections.Generic.List<AfterBattleFx>(8);

        void PlayAfterBattleEffects()
        {
            foreach (var e in afterBattleFx)
            {
                if (e.target == null) ShowEffectTriggered(e.source, e.effect, e.value, effectTexts);
                else ShowEffectReached(e.source, e.target, e.effect, Mathf.RoundToInt(e.value), effectTexts);
            }
            afterBattleFx.Clear();
        }

        void OnEffectTriggered(BattleScoop scoop, ScoopEffect effect, float value)
        {
            if (sim.IsFinished)
            {
                afterBattleFx.Add(new AfterBattleFx { source = scoop, effect = effect, value = value });
                return;
            }
            ShowEffectTriggered(scoop, effect, value, effectTexts);
        }

        void OnEffectReached(BattleScoop source, BattleScoop target, ScoopEffect effect, int amount)
        {
            if (sim.IsFinished)
            {
                afterBattleFx.Add(new AfterBattleFx { source = source, target = target, effect = effect, value = amount });
                return;
            }
            ShowEffectReached(source, target, effect, amount, effectTexts);
        }

        void ShowEffectTriggered(BattleScoop scoop, ScoopEffect effect, float value, bool withText)
        {
            if (fx == null || scoop.Team == null) return;
            BattleSide side = scoop.Team.Side;
            Vector3 spot = Cone(side).GetSpotCenter(scoop.Slot);
            Color color = EffectText.ColorOf(EffectText.KeywordOf(effect.action));
            fx.Play(fx.sparkle, spot);
            switch (effect.action)
            {
                case EffectAction.Like:
                    Credit(scoop, value);
                    SpawnNumber(side, Gain(value), color, value, spot + Vector3.up * 8f);
                    break;
                case EffectAction.Coin:
                    if (withText) fx.Text($"+{Mathf.RoundToInt(value)} COIN", color, spot + Vector3.up * 12f, true);
                    break;
                case EffectAction.Hurry:
                    if (withText) fx.Text("HURRY!", color, spot + Vector3.up * 12f, true);
                    break;
                default:   // Boost / Grow: the other targets show what they got (OnEffectReached)
                    if (!withText) break;
                    string word = effect.action == EffectAction.Boost ? "BOOST" : "GROW";
                    string text = effect.target == EffectTarget.Self
                        ? word + " " + EffectText.StatChange(effect.stat, Mathf.RoundToInt(value))
                        : word + "!";
                    fx.Text(text, color, spot + Vector3.up * 12f, true);
                    break;
            }
        }

        void ShowEffectReached(BattleScoop source, BattleScoop target, ScoopEffect effect, int amount, bool withText)
        {
            if (fx == null || target.Team == null) return;
            Vector3 spot = Cone(target.Team.Side).GetSpotCenter(target.Slot);
            if (effect.action == EffectAction.Hurry)
            {
                fx.Play(fx.swoosh, spot);
                return;
            }
            Color color = EffectText.ColorOf(EffectText.KeywordOf(effect.action));
            fx.Play(fx.sparkle, spot);
            // a Self effect already shows its keyword on the scoop: no second label on top of it
            if (withText && target != source) fx.Text(EffectText.StatChange(effect.stat, amount), color, spot + Vector3.up * 6f, true);
        }

        void OnFinished(BattleOutcome outcome)
        {
            nextStep = session.FinishBattle(outcome, sim.Player);
            bool playerWon = outcome == BattleOutcome.PlayerWin;
            bool opponentWon = outcome == BattleOutcome.OpponentWin;
            // the judge in front of each cone reacts to that cone's result
            ViewOf(sim.JudgeAt(BattleSide.Player)).Hold(!opponentWon);
            ViewOf(sim.JudgeAt(BattleSide.Opponent)).Hold(!playerWon);
            // hit-stop, slow motion and zoom on the winning lick, confetti, then the result (ShowResult)
            StartCoroutine(Finale(outcome));
        }

        /// <summary>The day's front page: a star for a win, a milk bottle less for a loss.</summary>
        void ShowResult(BattleOutcome outcome)
        {
            if (newspaperPrefab == null)
            {
                Debug.LogWarning("[BattleController] No newspaper prefab: skipping the end of day page.");
                session.Continue(nextStep);
                return;
            }

            var run = session.Run;
            NewspaperStory story;
            if (nextStep == RunStep.RunWon) story = NewspaperStory.Champion;
            else if (nextStep == RunStep.GameOver) story = NewspaperStory.Closed;
            else if (outcome == BattleOutcome.PlayerWin) story = NewspaperStory.StarEarned;
            else if (outcome == BattleOutcome.OpponentWin) story = NewspaperStory.MilkLost;
            else story = NewspaperStory.Draw;

            var data = new NewspaperData
            {
                story = story,
                playerName = PlayerProfile.DisplayName,
                rivalName = sim.Opponent.Name,
                day = session.Day,
                stars = run.Wins,
                maxStars = run.WinsToWin,
                milk = run.Lives,
                maxMilk = config.startingLives
            };
            BattleScoop best = BestScoop(out float bestScore);
            if (best != null)
            {
                data.scoopSprite = best.Data.sprite;
                data.scoopTint = best.Data.sprite != null ? Color.white : best.Data.color;
                data.scoopName = best.Data.displayName;
                data.scoopLike = Mathf.FloorToInt(bestScore);
            }
            Instantiate(newspaperPrefab).Show(data, () => session.Continue(nextStep));
        }

        void OnDestroy()
        {
            RestoreTime();
            foreach (var cone in new[] { playerCone, opponentCone })
            {
                if (cone == null) continue;
                cone.ScoopHovered -= OnScoopHovered;
                cone.ScoopPressed -= OnScoopPressed;
            }
            if (sim == null) return;
            sim.Licked -= OnLicked;
            sim.StatusApplied -= OnStatusApplied;
            sim.StatusScored -= OnStatusScored;
            sim.JudgeFrozen -= OnJudgeFrozen;
            sim.JudgeThawed -= OnJudgeThawed;
            sim.Shifted -= OnShifted;
            sim.Finished -= OnFinished;
            sim.EffectTriggered -= OnEffectTriggered;
            sim.EffectReached -= OnEffectReached;
        }
    }
}
