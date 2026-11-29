using System;
using System.Collections.Generic;

namespace ScoopBattle.Core
{
    /// <summary>
    /// Rules:
    /// - Each judge eats the cone in front of its seat: every scoop licks when its cooldown runs out,
    ///   giving its Like (times the judge's liking multiplier) to that cone's team and putting its statuses on the judge.
    /// - Every status tick: Voracity scores its value then decays, Tastiness scores its value then grows,
    ///   Astringency (halved liking while above 0) decays.
    /// - Freeze stacks reaching the threshold freeze the judge: the cone in front of it stops for a while,
    ///   then the judge is Refreshed: more liking for a few seconds.
    /// - Astringency halves lick liking, but a sour judge scores Voracity / Tastiness more (palate cleanser).
    /// - SHIFT: the judges swap seats keeping their statuses. Triggered the first time a bar reaches
    ///   the halfway fraction of the target, and by scoops with the Shift effect; never closer than the shift cooldown.
    /// - The first team to reach the target wins (both in the same step: the higher score; equal: draw).
    /// - SCOOP EFFECTS (ScoopData.effects): On Battle Start (before the first step), On Lick, On Shift (every scoop
    ///   of both cones), On Victory / On Defeat (after the end, Grow and Coin only). Actions: Like, Hurry
    ///   (the targets lick now, hurried licks never Hurry again), Boost (this battle), Grow (this battle and the run,
    ///   see BattleScoop.Grown), Coin (BattleTeam.Coins, paid the next day).
    /// </summary>
    /// <example>
    /// <code>
    /// var sim = new BattleSimulation(player, opponent, battleConfig, battleConfig.TargetForDay(day));
    /// sim.EffectTriggered += (scoop, effect, value) => Debug.Log($"{scoop.Data.displayName}: {effect.action}");
    /// sim.RunToEnd();
    /// shop.ApplyBattleRewards(sim.Player);   // coins for tomorrow and Grow bonuses
    /// </code>
    /// </example>
    public class BattleSimulation
    {
        const float Epsilon = 1e-4f;

        readonly BattleConfig config;
        readonly BattleTeam[] teams = new BattleTeam[2];
        readonly Judge[] judges = new Judge[2];

        float statusTimer;
        float lastShiftTime = float.NegativeInfinity;
        bool halfwayReached;
        bool halfwayShiftPending;
        bool started;
        int effectDepth;
        // one target buffer per effect depth: a Hurry lick fires effects while the outer list is still in use
        readonly List<int>[] slotBuffers;
        readonly List<BattleScoop>[] targetBuffers;
        readonly bool[] statusDone = new bool[Enum.GetValues(typeof(StatusType)).Length];
        static readonly StatusType[] Stackable =
            { StatusType.Voracity, StatusType.Tastiness, StatusType.Freeze, StatusType.Astringency };

        public int Target { get; }
        public float Time { get; private set; }
        public BattleOutcome Outcome { get; private set; }
        public bool IsFinished => Outcome != BattleOutcome.None;
        public int ShiftCount { get; private set; }

        public BattleTeam Player => teams[(int)BattleSide.Player];
        public BattleTeam Opponent => teams[(int)BattleSide.Opponent];
        /// <summary>The judge that started in front of the player's cone.</summary>
        public Judge PlayerJudge => judges[0];
        /// <summary>The judge that started in front of the opponent's cone.</summary>
        public Judge OpponentJudge => judges[1];

        /// <summary>A scoop was licked: (team, scoop, judge, liking gained).</summary>
        public event Action<BattleTeam, BattleScoop, Judge, float> Licked;
        /// <summary>A lick put a status on a judge: (judge, status, amount added).</summary>
        public event Action<Judge, StatusType, int> StatusApplied;
        /// <summary>A status tick gave liking: (team, judge, status, liking gained).</summary>
        public event Action<BattleTeam, Judge, StatusType, float> StatusScored;
        public event Action<Judge> JudgeFrozen;
        public event Action<Judge> JudgeThawed;
        public event Action<ShiftReason> Shifted;
        public event Action<BattleOutcome> Finished;
        /// <summary>
        /// A scoop effect fired: (scoop, effect, value). Value = Like gained for Like, coins for Coin,
        /// the (level-scaled) N for Boost / Grow, the number of scoops reached for Hurry.
        /// </summary>
        public event Action<BattleScoop, ScoopEffect, float> EffectTriggered;
        /// <summary>A Hurry / Boost / Grow reached a scoop: (source, target, effect, N). Raised before the hurried lick.</summary>
        public event Action<BattleScoop, BattleScoop, ScoopEffect, int> EffectReached;

        public BattleSimulation(BattleTeam player, BattleTeam opponent, BattleConfig config, int target,
                                string playerJudgeName = "Chef", string opponentJudgeName = "Critic")
        {
            this.config = config;
            Target = Math.Max(1, target);
            player.Side = BattleSide.Player;
            opponent.Side = BattleSide.Opponent;
            teams[0] = player;
            teams[1] = opponent;
            judges[0] = new Judge(playerJudgeName, BattleSide.Player);
            judges[1] = new Judge(opponentJudgeName, BattleSide.Opponent);

            int depth = Math.Max(1, config.maxEffectDepth) + 1;
            slotBuffers = new List<int>[depth];
            targetBuffers = new List<BattleScoop>[depth];
            for (int i = 0; i < depth; i++)
            {
                slotBuffers[i] = new List<int>(6);
                targetBuffers[i] = new List<BattleScoop>(6);
            }
            foreach (var team in teams)
                foreach (var scoop in team.Scoops)
                    scoop.Timer = scoop.Cooldown;
        }

        public BattleTeam TeamAt(BattleSide side) => teams[(int)side];

        /// <summary>The judge currently sitting in front of that cone.</summary>
        public Judge JudgeAt(BattleSide side) => judges[0].Seat == side ? judges[0] : judges[1];

        public bool IsOnShiftCooldown => Time - lastShiftTime < config.shiftCooldown - Epsilon;

        // ---------- Stepping ----------

        public void Step(float dt)
        {
            if (IsFinished || dt <= 0f) return;
            if (!started) Begin();
            Time += dt;
            foreach (var judge in judges)
                if (judge.RefreshedTime > 0f) judge.RefreshedTime = Math.Max(0f, judge.RefreshedTime - dt);

            StepSide(BattleSide.Player, dt);
            StepSide(BattleSide.Opponent, dt);
            StepStatuses(dt);
            StepHalfwayShift();
            CheckEnd();
        }

        /// <summary>Plays the whole battle at the configured step. Returns the outcome.</summary>
        public BattleOutcome RunToEnd()
        {
            float step = Math.Max(0.001f, config.simulationStep);
            while (!IsFinished) Step(step);
            return Outcome;
        }

        void StepSide(BattleSide side, float dt)
        {
            Judge judge = JudgeAt(side);
            if (judge.IsFrozen)
            {
                judge.FrozenTime -= dt;
                if (judge.FrozenTime <= Epsilon)
                {
                    judge.FrozenTime = 0f;
                    judge.RefreshedTime = config.refreshedDuration;
                    JudgeThawed?.Invoke(judge);
                }
                return; // the cone in front of a frozen judge waits
            }

            BattleTeam team = TeamAt(side);
            int maxLicks = Math.Max(1, config.maxLicksPerStep);
            foreach (var scoop in team.Scoops)
            {
                scoop.Timer -= dt;
                // a cooldown shorter than the step licks more than once in it (no speed limit, see ScoopEffects.Cooldown)
                for (int licks = 0; scoop.Timer <= Epsilon; licks++)
                {
                    if (licks >= maxLicks)
                    {
                        scoop.Timer = 0f;   // performance safeguard: the licks over the cap are dropped, not owed
                        break;
                    }
                    scoop.Timer += scoop.Cooldown;
                    Lick(team, scoop, judge);
                    if (judge.IsFrozen || judge.Seat != side) return; // frozen or swapped by this lick
                }
            }
        }

        void Lick(BattleTeam team, BattleScoop scoop, Judge judge, bool hurried = false)
        {
            scoop.Licks++;
            float gained = scoop.Like * judge.LikingMultiplier(config);
            team.Score += gained;
            Licked?.Invoke(team, scoop, judge, gained);

            bool shift = false;
            Array.Clear(statusDone, 0, statusDone.Length);
            // the flavor statuses in their order, then the ones only Boost / Grow gave
            foreach (var effect in scoop.Data.onLickStatuses)
            {
                if (effect.amount <= 0) continue;
                if (effect.status == StatusType.Shift)
                {
                    if (scoop.Licks % effect.amount == 0) shift = true;
                    continue;
                }
                ApplyStatus(scoop, judge, effect.status);
            }
            foreach (var status in Stackable) ApplyStatus(scoop, judge, status);

            // On Lick effects use the judge of this lick: they come before the swap this lick may ask for
            Fire(scoop, EffectTrigger.Lick, allowHurry: !hurried);
            if (shift) TryShift(ShiftReason.ScoopEffect);
        }

        void ApplyStatus(BattleScoop scoop, Judge judge, StatusType status)
        {
            if (statusDone[(int)status]) return;
            statusDone[(int)status] = true;
            int amount = scoop.StatusAmount(status, config);
            if (amount <= 0) return;
            judge.Add(status, amount);
            StatusApplied?.Invoke(judge, status, amount);

            if (status == StatusType.Freeze && judge.Get(StatusType.Freeze) >= config.freezeThreshold)
            {
                judge.Add(StatusType.Freeze, -config.freezeThreshold);
                judge.FrozenTime = config.freezeDuration;
                JudgeFrozen?.Invoke(judge);
            }
        }

        // ---------- Scoop effects ----------

        void Begin()
        {
            started = true;
            foreach (var team in teams) FireAll(team, EffectTrigger.BattleStart);
            // cooldown bonuses of the start count from the first lick
            foreach (var team in teams)
                foreach (var scoop in team.Scoops)
                    scoop.Timer = scoop.Cooldown;
        }

        void FireAll(BattleTeam team, EffectTrigger trigger)
        {
            foreach (var scoop in team.Scoops) Fire(scoop, trigger);
        }

        void Fire(BattleScoop scoop, EffectTrigger trigger, bool allowHurry = true)
        {
            var effects = scoop.Data.effects;
            if (effects == null || effects.Count == 0) return;
            if (effectDepth >= slotBuffers.Length - 1) return;   // runaway chain (e.g. Shift -> Hurry -> Shift)
            effectDepth++;
            try
            {
                foreach (var effect in effects)
                {
                    if (effect.trigger != trigger || !ScoopEffects.IsValid(effect)) continue;
                    if (effect.action == EffectAction.Hurry && !allowHurry) continue;
                    Run(scoop, effect);
                }
            }
            finally
            {
                effectDepth--;
            }
        }

        void Run(BattleScoop source, ScoopEffect effect)
        {
            BattleTeam team = source.Team;
            int amount = ScoopEffects.Amount(effect, source.Level, config);
            switch (effect.action)
            {
                case EffectAction.Like:
                {
                    if (IsFinished || amount == 0) return;
                    float gained = amount * JudgeAt(team.Side).LikingMultiplier(config);
                    team.Score += gained;
                    EffectTriggered?.Invoke(source, effect, gained);
                    return;
                }
                case EffectAction.Coin:
                    if (amount == 0) return;
                    team.Coins += amount;
                    EffectTriggered?.Invoke(source, effect, amount);
                    return;
                case EffectAction.Boost:
                case EffectAction.Grow:
                {
                    if (amount == 0 || (effect.action == EffectAction.Boost && IsFinished)) return;
                    var targets = Targets(source, effect.target);
                    if (targets.Count == 0) return;
                    EffectTriggered?.Invoke(source, effect, amount);
                    foreach (var t in targets)
                    {
                        if (effect.action == EffectAction.Grow) t.Grow(effect.stat, amount);
                        else t.Boost(effect.stat, amount);
                        EffectReached?.Invoke(source, t, effect, amount);
                    }
                    return;
                }
                case EffectAction.Hurry:
                {
                    if (IsFinished) return;
                    var targets = Targets(source, effect.target);
                    if (targets.Count == 0 || JudgeAt(team.Side).IsFrozen) return;
                    EffectTriggered?.Invoke(source, effect, targets.Count);
                    foreach (var t in targets)
                    {
                        Judge judge = JudgeAt(team.Side);   // a hurried lick may have frozen or swapped the judges
                        if (judge.IsFrozen || IsFinished) break;
                        EffectReached?.Invoke(source, t, effect, 0);
                        Lick(team, t, judge, hurried: true);
                    }
                    return;
                }
            }
        }

        // the scoops of the source's cone in the target positions (buffer of the current depth: no allocations)
        List<BattleScoop> Targets(BattleScoop source, EffectTarget target)
        {
            var slots = slotBuffers[effectDepth];
            var scoops = targetBuffers[effectDepth];
            scoops.Clear();
            ConeLayout.Targets(source.Slot, target, slots);
            foreach (int slot in slots)
            {
                var s = source.Team.AtSlot(slot);
                if (s != null) scoops.Add(s);
            }
            return scoops;
        }

        void StepStatuses(float dt)
        {
            statusTimer += dt;
            if (statusTimer < config.statusTickInterval - Epsilon) return;
            statusTimer -= config.statusTickInterval;

            foreach (var judge in judges)
            {
                BattleTeam team = TeamAt(judge.Seat);
                float multiplier = judge.StatusMultiplier(config);

                int voracity = judge.Get(StatusType.Voracity);
                if (voracity > 0)
                {
                    Score(team, judge, StatusType.Voracity, voracity * multiplier);
                    judge.Set(StatusType.Voracity, voracity - config.voracityDecay);
                }

                int tastiness = judge.Get(StatusType.Tastiness);
                if (tastiness > 0)
                {
                    Score(team, judge, StatusType.Tastiness, tastiness * multiplier);
                    judge.Set(StatusType.Tastiness, tastiness + config.tastinessGrowth);
                }

                int astringency = judge.Get(StatusType.Astringency);
                if (astringency > 0) judge.Set(StatusType.Astringency, astringency - config.astringencyDecay);
            }
        }

        void Score(BattleTeam team, Judge judge, StatusType status, float gained)
        {
            team.Score += gained;
            StatusScored?.Invoke(team, judge, status, gained);
        }

        // ---------- Shift ----------

        void StepHalfwayShift()
        {
            if (!halfwayReached)
            {
                float halfway = Target * config.halfwayShiftFraction;
                if (Player.Score >= halfway || Opponent.Score >= halfway)
                {
                    halfwayReached = true;
                    halfwayShiftPending = true;
                }
            }
            // a halfway shift blocked by the cooldown waits for it instead of being lost
            if (halfwayShiftPending && TryShift(ShiftReason.Halfway)) halfwayShiftPending = false;
        }

        bool TryShift(ShiftReason reason)
        {
            if (IsFinished || IsOnShiftCooldown) return false;
            foreach (var judge in judges)
                judge.Seat = judge.Seat == BattleSide.Player ? BattleSide.Opponent : BattleSide.Player;
            lastShiftTime = Time;
            ShiftCount++;
            Shifted?.Invoke(reason);
            FireAll(Player, EffectTrigger.Shift);
            FireAll(Opponent, EffectTrigger.Shift);
            return true;
        }

        // ---------- End ----------

        void CheckEnd()
        {
            bool playerDone = Player.Score >= Target - Epsilon;
            bool opponentDone = Opponent.Score >= Target - Epsilon;
            bool timeUp = Time >= config.safetyTimeLimit;
            if (!playerDone && !opponentDone && !timeUp) return;

            float diff = Player.Score - Opponent.Score;
            if (Math.Abs(diff) < Epsilon) Outcome = BattleOutcome.Draw;
            else Outcome = diff > 0f ? BattleOutcome.PlayerWin : BattleOutcome.OpponentWin;

            if (Outcome != BattleOutcome.Draw)
            {
                BattleTeam winner = Outcome == BattleOutcome.PlayerWin ? Player : Opponent;
                BattleTeam loser = winner == Player ? Opponent : Player;
                FireAll(winner, EffectTrigger.Victory);
                FireAll(loser, EffectTrigger.Defeat);
            }
            Finished?.Invoke(Outcome);
        }
    }
}
