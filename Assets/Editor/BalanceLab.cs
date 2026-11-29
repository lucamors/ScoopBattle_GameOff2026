using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using ScoopBattle.Core;

using UnityEditor;
using UnityEngine;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Headless balance lab: measures every flavor and lets bots play whole runs with the real
    /// shop, fusion and battle code. Window: ScoopBattle / Balance / Balance Lab (see BalanceLabWindow).
    /// </summary>
    public static partial class BalanceLab
    {
        public enum Strategy
        {
            Random,  // buys random affordable offers
            Value,   // greedy: best measured gain per coin
            Fusion,  // greedy + likes collecting copies of what it already owns
            Mono,    // greedy, but always buys its favorite flavor
            Smart,   // tests every purchase against the rival teams of the day and places the scoops where they work best (an expert)
            Placed   // buys like Fusion but places the scoops where their effects work best (a player who reads the cards)
        }

        public class RunResult
        {
            public Strategy strategy;
            public ScoopData favorite;
            public bool won;
            public int wins;
            public int daysPlayed;
            public int livesLeft;
            public readonly List<BattleOutcome> outcomes = new List<BattleOutcome>();
            public readonly List<float> times = new List<float>();
            public readonly List<float> margins = new List<float>();
            public readonly List<(ScoopData data, int level)> finalCone = new List<(ScoopData, int)>();
            /// <summary>The cone served on each day (index 0 = day 1).</summary>
            public readonly List<List<(ScoopData data, int level)>> dailyCones = new List<List<(ScoopData data, int level)>>();
            public int maxLevel;
            /// <summary>Coins worth of the cone served each day (cost x copies of every scoop).</summary>
            public readonly List<int> coneCosts = new List<int>();
            /// <summary>The cone served each day with its slots and Grow (for ablation studies).</summary>
            internal readonly List<List<Piece>> dailyPieces = new List<List<Piece>>();
            /// <summary>Offers the bot could afford (shown) and the ones it bought, by flavor id.</summary>
            public readonly Dictionary<string, int> shown = new Dictionary<string, int>();
            public readonly Dictionary<string, int> bought = new Dictionary<string, int>();
            /// <summary>Coins left unspent at the end of each shopping phase.</summary>
            public readonly List<int> leftover = new List<int>();
        }

        /// <summary>A bot run stops after this many days even if it keeps drawing.</summary>
        const int MaxLabDays = 40;

        internal static GameSettings Settings => Resources.Load<GameSettings>(GameSettings.ResourcePath);
        internal static GameSettings SettingsPublic => Settings;

        // =====================================================================
        // Battles
        // =====================================================================

        static BattleTeam Team(IEnumerable<(ScoopData data, int level)> scoops, string name = "Player")
        {
            var list = new List<BattleScoop>();
            int slot = 0;
            foreach (var s in scoops) list.Add(new BattleScoop(s.data, s.level, slot++, Settings.shopConfig.LikeAt(s.data, s.level)));
            return new BattleTeam(name, list);
        }

        public struct FightResult
        {
            public BattleOutcome outcome;
            public float player;
            public float opponent;
            public float time;
        }

        /// <summary>Every lab battle goes through here, always with the game's BattleSimulation.</summary>
        public static FightResult Fight(List<(ScoopData data, int level)> player, List<(ScoopData data, int level)> opponent, int target)
        {
            return Fight(Team(player), Team(opponent, "Opponent"), target);
        }

        /// <summary>Same, with ready teams (cone slots kept: positional effects depend on them).</summary>
        public static FightResult Fight(BattleTeam player, BattleTeam opponent, int target)
        {
            var cfg = Settings.battleConfig;
            var sim = new BattleSimulation(player, opponent, cfg, target);
            sim.RunToEnd();
            return new FightResult { outcome = sim.Outcome, player = sim.Player.Score, opponent = sim.Opponent.Score, time = sim.Time };
        }

        internal static List<(ScoopData data, int level)> FromOpponent(OpponentTeam opp) =>
            opp.scoops.OrderBy(x => x.slot)
               .Select(x => (Settings.scoopDatabase.FindById(x.flavorId), x.level))
               .Where(x => x.Item1 != null).ToList();

        static List<(ScoopData data, int level)> FromCone(RunState state) =>
            state.Cone.Where(c => c != null).Select(c => (c.Data, c.Level)).ToList();

        /// <summary>Average (player - rival) / target, win rate and duration against every saved rival team.</summary>
        public static float MarginVsDatabase(List<(ScoopData, int)> scoops, out float winRate, out float avgTime)
        {
            var s = Settings;
            float sum = 0f, time = 0f;
            int wins = 0, n = 0;
            foreach (var opp in s.opponentDatabase.teams)
            {
                int target = s.battleConfig.TargetForDay(opp.day);
                var r = Fight(scoops, FromOpponent(opp), target);
                sum += (r.player - r.opponent) / target;
                if (r.outcome == BattleOutcome.PlayerWin) wins++;
                time += r.time;
                n++;
            }
            winRate = n > 0 ? (float)wins / n : 0f;
            avgTime = n > 0 ? time / n : 0f;
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>Average margin of a cone (given with its slots) against every saved rival team.</summary>
        static float MarginOfTeam(List<BattleScoop> scoops)
        {
            var s = Settings;
            float sum = 0f;
            int n = 0;
            foreach (var opp in s.opponentDatabase.teams)
            {
                int target = s.battleConfig.TargetForDay(opp.day);
                var team = new BattleTeam("Player", scoops.Select(x => new BattleScoop(x.Data, x.Level, x.Slot, s.shopConfig.LikeAt(x.Data, x.Level))).ToList());
                var r = Fight(team, TeamBuilder.FromOpponent(opp, s.scoopDatabase, s.shopConfig), target);
                sum += (r.player - r.opponent) / target;
                n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>
        /// Value of each flavor and level: how much it improves a plain team (5 Fior di Latte Lv1)
        /// against all rival teams, in fractions of the target. Includes any self-harm of its statuses.
        /// </summary>
        public static Dictionary<(ScoopData, int), float> MeasureValues(StringBuilder report = null)
        {
            var s = Settings;
            var filler = s.scoopDatabase.FindById("fior_di_latte") ?? s.scoopDatabase.scoops[0];
            var baseTeam = Enumerable.Repeat((filler, 1), 5).ToList();
            float baseline = MarginVsDatabase(baseTeam, out _, out _);

            var values = new Dictionary<(ScoopData, int), float>();
            int maxLevel = s.shopConfig.MaxLevel;
            report?.AppendLine("FLAVOR VALUES (gain added to 5 x Fior di Latte Lv1, in % of the target; 'mono' = 6 copies alone)");
            report?.AppendLine($"{"flavor",-14}{"cost",5}{"tier",5}{"Lv1",8}{"Lv2",8}{"Lv3",8}{"Lv1/coin",10}{"Lv2/coin",10}{"Lv3/coin",10}{"mono win",10}{"mono t",8}");
            foreach (var flavor in s.scoopDatabase.scoops.Where(f => f != null))
            {
                var line = new StringBuilder($"{flavor.displayName,-14}{flavor.cost,5}{flavor.tier,5}");
                var perCoin = new StringBuilder();
                int copies = 1;
                for (int level = 1; level <= 3; level++)
                {
                    if (level > maxLevel) { line.Append($"{"-",8}"); perCoin.Append($"{"-",10}"); continue; }
                    // placed where it works best (positions matter for effects)
                    float bestMargin = float.MinValue;
                    for (int slot = 0; slot < s.shopConfig.coneSlots; slot++)
                    {
                        var scoops = new List<BattleScoop>();
                        int filler_i = 0;
                        for (int i = 0; i < s.shopConfig.coneSlots; i++)
                        {
                            if (i == slot) scoops.Add(new BattleScoop(flavor, level, i, s.shopConfig.LikeAt(flavor, level)));
                            else if (filler_i++ < 5) scoops.Add(new BattleScoop(filler, 1, i, s.shopConfig.LikeAt(filler, 1)));
                        }
                        bestMargin = Math.Max(bestMargin, MarginOfTeam(scoops));
                    }
                    float v = bestMargin - baseline;
                    values[(flavor, level)] = v;
                    line.Append($"{v * 100f,8:0.0}");
                    perCoin.Append($"{v * 100f / (flavor.cost * copies),10:0.00}");
                    if (level < maxLevel) copies *= s.shopConfig.FuseCountFor(level);
                }
                MarginVsDatabase(Enumerable.Repeat((flavor, 1), 6).ToList(), out float monoWin, out float monoTime);
                report?.AppendLine(line.ToString() + perCoin + $"{monoWin * 100f,9:0}%{monoTime,8:0.0}");
            }
            return values;
        }

        // =====================================================================
        // Bots
        // =====================================================================

        public static RunResult PlayRun(Strategy strategy, ScoopData favorite, int seed, Dictionary<(ScoopData, int), float> values)
        {
            var s = Settings;
            var rng = new System.Random(seed);
            var shop = new ShopService(s.shopConfig, s.scoopDatabase, rng.Next());
            var run = new RunProgress(s.battleConfig);
            var result = new RunResult { strategy = strategy, favorite = favorite };
            shop.StartDay();
            var ctx = new Ctx();

            while (true)
            {
                if (strategy == Strategy.Smart)
                {
                    PlaySmartShop(shop, ctx, rng, result);
                }
                else if (strategy == Strategy.Placed)
                {
                    PlayShop(shop, Strategy.Fusion, favorite, values, rng);
                    ArrangeBySpeed(shop);
                }
                else
                {
                    PlayShop(shop, strategy, favorite, values, rng);
                    ArrangeCone(shop, values);
                }
                result.dailyPieces.Add(PiecesOf(shop).Where(p => p.Slot >= 0).ToList());
                result.leftover.Add(shop.State.Coins);
                result.coneCosts.Add(shop.State.Cone.Where(c => c != null).Sum(c => c.Data.cost * Copies(c.Level)));

                int day = shop.State.Day;
                int target = s.battleConfig.TargetForDay(day);
                var opp = s.opponentDatabase.GetOpponent(day, rng);
                result.dailyCones.Add(FromCone(shop.State));
                // the real cone (slots and Grow bonuses), then its Coin and Grow rewards, as in the game
                var playerTeam = TeamBuilder.FromRun(shop.State, "Player");
                var sim = Fight(playerTeam, TeamBuilder.FromOpponent(opp, s.scoopDatabase, s.shopConfig), target);
                shop.ApplyBattleRewards(playerTeam);
                var outcome = sim.outcome;
                run.Record(outcome);
                if (outcome == BattleOutcome.PlayerWin) shop.RecordWin();
                result.outcomes.Add(outcome);
                result.times.Add(sim.time);
                result.margins.Add((sim.player - sim.opponent) / target);

                if (run.IsGameOver || run.IsRunWon || day >= MaxLabDays) break;   // the cap only stops endless draws
                shop.StartDay();
            }

            result.won = run.IsRunWon;
            result.wins = run.Wins;
            result.daysPlayed = shop.State.Day;
            result.livesLeft = run.Lives;
            foreach (var c in shop.State.Cone)
            {
                if (c == null) continue;
                result.finalCone.Add((c.Data, c.Level));
                result.maxLevel = Math.Max(result.maxLevel, c.Level);
            }
            foreach (var c in shop.State.Bench)
                if (c != null) result.maxLevel = Math.Max(result.maxLevel, c.Level);
            return result;
        }

        static float Value(Dictionary<(ScoopData, int), float> values, ScoopData d, int level) =>
            values.TryGetValue((d, level), out float v) ? v : 0f;

        static List<(ScoopData data, int level)> Owned(ShopService shop)
        {
            var list = new List<(ScoopData, int)>();
            foreach (var c in shop.State.Cone) if (c != null) list.Add((c.Data, c.Level));
            foreach (var c in shop.State.Bench) if (c != null) list.Add((c.Data, c.Level));
            return list;
        }

        static List<(ScoopData data, int level)> WithFusions(List<(ScoopData data, int level)> owned, ShopConfig cfg)
        {
            var list = new List<(ScoopData data, int level)>(owned);
            for (int level = 1; level < cfg.MaxLevel; level++)
            {
                foreach (var d in list.Select(x => x.data).Distinct().ToList())
                {
                    int need = cfg.FuseCountFor(level);
                    while (list.Count(x => x.data == d && x.level == level) >= need)
                    {
                        for (int i = 0; i < need; i++) list.Remove((d, level));
                        list.Add((d, level + 1));
                    }
                }
            }
            return list;
        }

        /// <summary>Strength of the best cone that can be made from these scoops (negative scoops stay off).</summary>
        static float ConeStrength(List<(ScoopData data, int level)> owned, Dictionary<(ScoopData, int), float> values, int coneSlots) =>
            owned.Select(x => Value(values, x.data, x.level)).Where(v => v > 0f).OrderByDescending(v => v).Take(coneSlots).Sum();

        static float Gain(ShopService shop, ScoopData d, Strategy strategy, ScoopData favorite,
                          Dictionary<(ScoopData, int), float> values, System.Random rng)
        {
            var cfg = Settings.shopConfig;
            if (strategy == Strategy.Random) return (float)rng.NextDouble() + 0.01f;

            var owned = Owned(shop);
            var after = WithFusions(new List<(ScoopData, int)>(owned) { (d, 1) }, cfg);
            int capacity = cfg.coneSlots + cfg.benchSlots;
            if (after.Count > capacity)
            {
                // would have to sell the weakest scoop to make room
                var weakest = after.OrderBy(x => Value(values, x.data, x.level)).First();
                after.Remove(weakest);
            }
            if (strategy == Strategy.Smart)
                return SimStrength(after, values, shop.State.Day) - SimStrength(owned, values, shop.State.Day);
            float gain = ConeStrength(after, values, cfg.coneSlots) - ConeStrength(owned, values, cfg.coneSlots);

            int copies = owned.Count(x => x.data == d);
            if (strategy == Strategy.Fusion && copies > 0 && cfg.MaxLevel > 1)
                gain += 0.5f * Math.Max(0f, Value(values, d, 2) / cfg.FuseCountFor(1));
            if (strategy == Strategy.Mono && d == favorite)
                gain += 1f;
            return gain;
        }

        internal static List<OpponentTeam> RivalsFor(int day)
        {
            var teams = Settings.opponentDatabase.teams;
            int best = teams.Where(t => t.day <= day).Select(t => t.day).DefaultIfEmpty(int.MinValue).Max();
            return teams.Where(t => best == int.MinValue || t.day == best).ToList();
        }

        /// <summary>Average margin of the best cone (by value) of these scoops against the rivals of the day.</summary>
        static float SimStrength(List<(ScoopData data, int level)> owned, Dictionary<(ScoopData, int), float> values, int day)
        {
            var cone = owned.Where(x => Value(values, x.data, x.level) > 0f)
                            .OrderByDescending(x => Value(values, x.data, x.level))
                            .Take(Settings.shopConfig.coneSlots).ToList();
            if (cone.Count == 0) return -1f;
            int target = Settings.battleConfig.TargetForDay(day);
            var rivals = RivalsFor(day);
            float sum = 0f;
            foreach (var r in rivals)
            {
                var res = Fight(cone, FromOpponent(r), target);
                sum += (res.player - res.opponent) / target;
            }
            return sum / rivals.Count;
        }

        static void PlayShop(ShopService shop, Strategy strategy, ScoopData favorite,
                             Dictionary<(ScoopData, int), float> values, System.Random rng)
        {
            var cfg = Settings.shopConfig;
            int rerolls = 0;
            for (int guard = 0; guard < 40; guard++)
            {
                int bestIndex = -1;
                float bestScore = 0f, bestGain = 0f;
                for (int i = 0; i < shop.State.Shop.Length; i++)
                {
                    var offer = shop.State.Shop[i];
                    if (offer == null || !shop.CanAfford(offer.Data)) continue;
                    float gain = Gain(shop, offer.Data, strategy, favorite, values, rng);
                    float score = gain / Math.Max(1, offer.Data.cost);
                    if (gain > 0.0005f && score > bestScore)
                    {
                        bestScore = score;
                        bestGain = gain;
                        bestIndex = i;
                    }
                }

                if (bestIndex >= 0 && Buy(shop, bestIndex, values)) continue;

                // nothing worth buying: reroll if there is still money for a scoop afterwards
                int cheapest = Settings.scoopDatabase.scoops.Where(x => x != null).Min(x => x.cost);
                if (rerolls < 4 && shop.State.Coins >= cfg.rerollCost + cheapest)
                {
                    shop.Reroll();
                    rerolls++;
                    continue;
                }
                break;
            }
        }

        static bool Buy(ShopService shop, int index, Dictionary<(ScoopData, int), float> values)
        {
            var data = shop.State.Shop[index].Data;
            if (!shop.TryFindAutoTarget(data, out var target))
            {
                // full: sell the weakest scoop that isn't a copy of this flavor
                SlotRef? weakest = null;
                float weakestValue = float.MaxValue;
                foreach (var slot in TeamSlots(shop))
                {
                    var inst = shop.State.Get(slot);
                    if (inst == null || inst.Data == data) continue;
                    float v = Value(values, inst.Data, inst.Level);
                    if (v < weakestValue) { weakestValue = v; weakest = slot; }
                }
                if (weakest == null) return false;
                shop.Sell(weakest.Value);
                if (!shop.TryFindAutoTarget(data, out target)) return false;
            }
            return shop.Buy(index, target) == ShopResult.Ok;
        }

        static IEnumerable<SlotRef> TeamSlots(ShopService shop)
        {
            for (int i = 0; i < shop.State.Cone.Length; i++) yield return SlotRef.Cone(i);
            for (int i = 0; i < shop.State.Bench.Length; i++) yield return SlotRef.Bench(i);
        }

        /// <summary>Best scoops on the cone, the rest (and the harmful ones) in the tubs.</summary>
        static void ArrangeCone(ShopService shop, Dictionary<(ScoopData, int), float> values)
        {
            var ranked = TeamSlots(shop)
                .Select(slot => (slot, inst: shop.State.Get(slot)))
                .Where(x => x.inst != null && Value(values, x.inst.Data, x.inst.Level) > 0f)
                .OrderByDescending(x => Value(values, x.inst.Data, x.inst.Level))
                .Take(shop.State.Cone.Length)
                .Select(x => x.inst)
                .ToList();

            for (int i = 0; i < ranked.Count; i++)
            {
                SlotRef current = TeamSlots(shop).First(s => shop.State.Get(s) == ranked[i]);
                if (current != SlotRef.Cone(i)) shop.Move(current, SlotRef.Cone(i));
            }
            // remaining cone slots: move unwanted scoops to free tubs
            for (int i = ranked.Count; i < shop.State.Cone.Length; i++)
            {
                if (shop.State.Cone[i] == null) continue;
                for (int b = 0; b < shop.State.Bench.Length; b++)
                    if (shop.State.Bench[b] == null) { shop.Move(SlotRef.Cone(i), SlotRef.Bench(b)); break; }
            }
        }

        // =====================================================================
        // Report
        // =====================================================================

        /// <summary>Short comparison: flavor values plus Random / Value / Fusion / Smart bots.</summary>
        public static string Compare(string title, int runs, int seed, bool flavorTable = true)
        {
            var report = new StringBuilder();
            report.AppendLine("##### " + title);
            var values = MeasureValues(flavorTable ? report : null);
            foreach (var st in new[] { Strategy.Random, Strategy.Value, Strategy.Fusion, Strategy.Smart })
            {
                var rs = Enumerable.Range(0, runs).Select(i => PlayRun(st, null, seed + i * 7919, values)).ToList();
                var loss = new StringBuilder();
                var time = new StringBuilder();
                for (int day = 1; day <= Settings.battleConfig.plannedDays; day++)
                {
                    var played = rs.Where(r => r.outcomes.Count >= day).ToList();
                    loss.Append(played.Count == 0 ? $"{"-",4}" : $"{played.Count(r => r.outcomes[day - 1] == BattleOutcome.OpponentWin) * 100f / played.Count,4:0}");
                    time.Append(played.Count == 0 ? $"{"-",4}" : $"{played.Average(r => r.times[day - 1]),4:0}");
                }
                var cones = rs.SelectMany(r => r.finalCone).GroupBy(c => c.data.displayName)
                              .OrderByDescending(g => g.Count()).Take(3)
                              .Select(g => $"{g.Key} {g.Count() * 100f / Math.Max(1, rs.Sum(r => r.finalCone.Count)):0}%");
                report.AppendLine($"  {st,-7} win {rs.Count(r => r.won) * 100f / rs.Count,3:0}%  wins {rs.Average(r => r.wins):0.0}  lv3 {rs.Count(r => r.maxLevel >= 3) * 100f / rs.Count,3:0}%  loss/day{loss}  sec/day{time}  cone: {string.Join(", ", cones)}");
            }
            return report.ToString();
        }

        internal static float Share(List<RunResult> runs, ScoopData flavor)
        {
            int total = runs.Sum(r => r.finalCone.Count);
            return total == 0 ? 0f : runs.Sum(r => r.finalCone.Count(c => c.data == flavor)) / (float)total;
        }

        internal static int Copies(int level)
        {
            var cfg = Settings.shopConfig;
            int copies = 1;
            for (int l = 1; l < level; l++) copies *= cfg.FuseCountFor(l);
            return copies;
        }
    }
}
