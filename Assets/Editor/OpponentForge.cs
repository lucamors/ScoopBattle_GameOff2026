using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using ScoopBattle.Core;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Builds the rival teams on purpose: every team is an archetype (a pool of flavors that work together, e.g. freeze
    /// and Refreshed, Voracity, Hurry...) "bought" with the coins a player has by that day, placed on the cone where
    /// its effects work best. Same fusion rules and prices as the shop; no luck involved.
    /// </summary>
    public static class OpponentForge
    {
        [Serializable]
        public class Archetype
        {
            public string id;
            public string title;
            /// <summary>Flavor ids this build may use.</summary>
            public List<string> pool = new List<string>();
            /// <summary>Names of the teams, used in order.</summary>
            public List<string> names = new List<string>();
            /// <summary>First day this build appears (the pool also limits it through tiers).</summary>
            public int fromDay = 1;
        }

        [Serializable]
        public class ForgeSettings
        {
            public List<Archetype> archetypes = new List<Archetype>();
            /// <summary>Coins worth of a typical rival cone on each day (index 0 = day 1; later days reuse the last).</summary>
            public List<float> budget = new List<float>();
            /// <summary>Strength of the teams of a day relative to the budget (one team each).</summary>
            public List<float> multipliers = new List<float> { 0.8f, 1f, 1.2f };
            public int firstTier2Day = 3;
            public int firstTier3Day = 5;
            public float noise = 0.12f;
            /// <summary>Added to the win rate the expert should have against every team (negative = harder rivals).</summary>
            public float winOffset = 0f;
        }

        static float BudgetFor(ForgeSettings f, int day) => f.budget.Count == 0 ? 10f : f.budget[Math.Min(day, f.budget.Count) - 1];

        /// <summary>Seconds a cone is watched alone (long battles are decided by the late game, short ones by the start).</summary>
        const float Horizon = 40f;

        /// <summary>How fast a cone reaches the target of the day alone (points per second): the strength the forge maximizes.</summary>
        internal static float Speed(List<BalanceLab.Piece> pieces, int day, Dictionary<string, float> cache)
        {
            var key = new StringBuilder().Append(day).Append('|');
            foreach (var p in pieces.Where(p => p.Slot >= 0).OrderBy(p => p.Slot))
            {
                key.Append(p.Slot).Append(p.Data.id).Append(p.Level);
                foreach (int g in p.Growth) if (g != 0) key.Append(',').Append(g);
                key.Append(';');
            }
            string k = key.ToString();
            if (cache.TryGetValue(k, out float cached)) return cached;
            float result = 0f;
            if (pieces.Any(p => p.Slot >= 0))
            {
                var s = BalanceLab_Settings();
                int target = s.battleConfig.TargetForDay(day);
                var team = BalanceLab.TeamOf(pieces);
                var sim = new BattleSimulation(team, new BattleTeam("none", new List<BattleScoop>()), s.battleConfig, target);
                float step = s.battleConfig.simulationStep;
                while (!sim.IsFinished && sim.Time < Horizon) sim.Step(step);
                result = team.Score / Math.Max(1f, sim.Time);   // points per second until the target or the horizon
            }
            cache[k] = result;
            return result;
        }

        static GameSettings BalanceLab_Settings() => BalanceLab.SettingsPublic;

        /// <summary>Flavors of the archetype that exist on that day (tiers unlock like in the shop).</summary>
        static List<ScoopData> PoolFor(IEnumerable<string> ids, int day, ForgeSettings f)
        {
            var s = BalanceLab_Settings();
            return ids.Select(id => s.scoopDatabase.FindById(id)).Where(d => d != null)
                      .Where(d => d.tier == 1 || (d.tier == 2 && day >= f.firstTier2Day) || (d.tier >= 3 && day >= f.firstTier3Day)).ToList();
        }

        /// <summary>One team: buys the best next scoop per coin (or whole fusion) from the pool until the budget is spent.</summary>
        internal static List<BalanceLab.Piece> Build(List<ScoopData> pool, float budget, System.Random rng, ForgeSettings f,
                                                     Func<List<BalanceLab.Piece>, float> strength)
        {
            int slots = BalanceLab_Settings().shopConfig.coneSlots;
            var pieces = new List<BalanceLab.Piece>();
            float coins = budget;
            float current = strength(pieces);   // the empty cone
            for (int guard = 0; guard < 40 && pool.Count > 0; guard++)
            {
                ScoopData bestFlavor = null;
                float bestRatio = 0f;
                List<BalanceLab.Piece> bestPieces = null;
                float bestValue = 0f;
                int bestCost = 0;
                foreach (var d in pool)
                {
                    // one scoop, or a whole fusion at once (2 or 3 copies, up to a Lv3)
                    var hypo = pieces;
                    for (int k = 1; k <= 6 && d.cost * k <= coins; k++)
                    {
                        hypo = BalanceLab.After(hypo, d, slots, strength);
                        if (k != 1 && k != 2 && k != 3 && k != 6) continue;
                        var tried = hypo.Select(p => p.Clone()).ToList();
                        float v = BalanceLab.Optimize(tried, strength, 2);
                        float gain = v - current + (k == 1 ? BalanceLab.FusionPotential(tried, d, v, strength) : 0f);
                        float ratio = gain / (d.cost * k) * (1f + f.noise * (float)(rng.NextDouble() * 2.0 - 1.0));
                        if (gain > 1e-3f && ratio > bestRatio) { bestRatio = ratio; bestFlavor = d; bestPieces = tried; bestValue = v; bestCost = d.cost * k; }
                    }
                }
                if (Environment.GetEnvironmentVariable("FORGE_DEBUG") == "1") Console.Error.WriteLine($"   step {guard}: coins {coins} current {current:0.000} best {bestFlavor?.id} ratio {bestRatio:0.0000}");
                if (bestFlavor == null) break;
                coins -= bestCost;
                pieces = bestPieces;
                current = bestValue;
            }
            if (pieces.Count > 0) BalanceLab.Optimize(pieces, strength, 4);
            foreach (var p in pieces.Where(p => p.Slot < 0).ToList()) pieces.Remove(p);
            return pieces;
        }

        static OpponentTeam ToTeam(List<BalanceLab.Piece> pieces, int day, string name)
        {
            var team = new OpponentTeam { day = day, name = name };
            foreach (var p in pieces)
            {
                var os = new OpponentScoop { flavorId = p.Data.id, level = p.Level, slot = p.Slot };
                for (int g = 0; g < ScoopEffects.StatCount; g++) os.SetGrowth((ScoopStat)g, p.Growth[g]);
                team.scoops.Add(os);
            }
            return team;
        }

        /// <summary>One slot of the rival roster: which archetype it uses and how many coins it is worth.</summary>
        internal class PlanItem
        {
            public int day;
            public int index;       // 0 = weak, 1 = medium, 2 = strong
            public Archetype archetype;
            public string name;
            public float budget;
            public float targetWin;  // desired win rate of the expert against this team
            public float lastWin;
            public float usedBudget;
            public List<BalanceLab.Piece> pieces;
        }

        /// <summary>The roster: one archetype per team (rotating, different on each day) with the starting budgets.</summary>
        internal static List<PlanItem> MakePlan(ForgeSettings f, int seed)
        {
            var s = BalanceLab_Settings();
            var rng = new System.Random(seed);
            var plan = new List<PlanItem>();
            var used = new Dictionary<string, int>();
            for (int day = 1; day <= s.battleConfig.plannedDays; day++)
            {
                var order = f.archetypes.Where(a => a.fromDay <= day).OrderBy(_ => rng.Next()).ToList();
                for (int k = 0; k < f.multipliers.Count; k++)
                {
                    var arch = order[k % order.Count];
                    used.TryGetValue(arch.id, out int n);
                    used[arch.id] = n + 1;
                    float baseWin = Math.Clamp(0.96f - 0.038f * (day - 1), 0.55f, 0.96f);
                    plan.Add(new PlanItem
                    {
                        day = day, index = k, archetype = arch,
                        name = n < arch.names.Count ? arch.names[n] : arch.title + " " + (n + 1),
                        budget = BudgetFor(f, day) * f.multipliers[k],
                        targetWin = Math.Clamp(baseWin + f.winOffset + (k == 0 ? 0.06f : k == 2 ? -0.08f : 0f), 0.2f, 0.99f),
                    });
                }
            }
            return plan;
        }

        /// <summary>
        /// Builds (or rebuilds) the team of every plan item at its current budget. Each team is the best cone the archetype can
        /// make for its budget against <paramref name="panelFor"/>(day): the cones players bring on that day (null = unrestricted
        /// builds of the day's base budget, made by speed alone).
        /// </summary>
        internal static List<OpponentTeam> BuildPlan(List<PlanItem> plan, ForgeSettings f, int seed,
                                                     Func<int, List<OpponentTeam>> panelFor = null, StringBuilder report = null)
        {
            var s = BalanceLab_Settings();
            var everything = s.scoopDatabase.scoops.Where(d => d != null).Select(d => d.id).ToList();
            var panels = new Dictionary<int, List<OpponentTeam>>();
            var teams = new List<OpponentTeam>();
            foreach (var item in plan)
            {
                int day = item.day;
                if (!panels.TryGetValue(day, out var panel))
                {
                    panel = panelFor?.Invoke(day);
                    if (panel == null || panel.Count == 0)
                    {
                        var prng = new System.Random(seed + day * 7);
                        var cache = new Dictionary<string, float>();
                        panel = new List<OpponentTeam>();
                        for (int i = 0; i < 3; i++)
                            panel.Add(ToTeam(Build(PoolFor(everything, day, f), BudgetFor(f, day), prng, f, p => Speed(p, day, cache)), day, "panel"));
                    }
                    panels[day] = panel;
                }
                var rng = new System.Random(seed + day * 1000 + item.index * 31);
                var ctx = new BalanceLab.Ctx();
                item.pieces = Build(PoolFor(item.archetype.pool, day, f), item.budget, rng, f, p => BalanceLab.Evaluate(p, day, ctx, panel, false));
                teams.Add(ToTeam(item.pieces, day, item.name));
                int cost = item.pieces.Sum(p => p.Data.cost * BalanceLab.Copies(p.Level));
                report?.AppendLine($"  day {day,2} {item.archetype.id,-8} {item.name,-15} budget {item.budget,5:0.0} cost {cost,3}  win {item.lastWin * 100,3:0}% (aim {item.targetWin * 100:0})  " +
                                   string.Join(", ", item.pieces.OrderBy(p => p.Slot).Select(p => $"{p.Slot}:{p.Data.displayName} L{p.Level}")));
            }
            return teams;
        }

        internal static OpponentTeam TeamOfPieces(List<BalanceLab.Piece> pieces, int day, string name) => ToTeam(pieces, day, name);

        internal static float BaseBudget(ForgeSettings f, int day) => BudgetFor(f, day);

        /// <summary>
        /// All rival teams: per day one team per multiplier, archetypes taking turns. Each team maximizes its duel margin
        /// against a panel of the day (unrestricted builds of the same budget, made first by speed alone).
        /// </summary>
        public static List<OpponentTeam> ForgeAll(ForgeSettings f, int seed, StringBuilder report = null)
        {
            var s = BalanceLab_Settings();
            var rng = new System.Random(seed);
            var teams = new List<OpponentTeam>();
            var used = new Dictionary<string, int>();
            int days = s.battleConfig.plannedDays;
            var everything = s.scoopDatabase.scoops.Where(d => d != null).Select(d => d.id).ToList();
            for (int day = 1; day <= days; day++)
            {
                // panel: three unrestricted builds at the day's budget (speed alone), the yardstick of the day
                var cache = new Dictionary<string, float>();
                var panel = new List<OpponentTeam>();
                for (int i = 0; i < 3; i++)
                    panel.Add(ToTeam(Build(PoolFor(everything, day, f), BudgetFor(f, day), rng, f, p => Speed(p, day, cache)), day, "panel"));

                var available = f.archetypes.Where(a => a.fromDay <= day).ToList();
                var order = available.OrderBy(_ => rng.Next()).ToList();   // different archetypes each day
                for (int k = 0; k < f.multipliers.Count; k++)
                {
                    var arch = order[k % order.Count];
                    float budget = BudgetFor(f, day) * f.multipliers[k];
                    var ctx = new BalanceLab.Ctx();
                    var pieces = Build(PoolFor(arch.pool, day, f), budget, rng, f, p => BalanceLab.Evaluate(p, day, ctx, panel, false));
                    used.TryGetValue(arch.id, out int n);
                    used[arch.id] = n + 1;
                    var team = ToTeam(pieces, day, n < arch.names.Count ? arch.names[n] : arch.title + " " + (n + 1));
                    teams.Add(team);
                    int cost = pieces.Sum(p => p.Data.cost * BalanceLab.Copies(p.Level));
                    report?.AppendLine($"  day {day,2} {arch.id,-8} {team.name,-15} budget {budget,4:0} cost {cost,3}  " +
                                       string.Join(", ", pieces.OrderBy(p => p.Slot).Select(p => $"{p.Slot}:{p.Data.displayName} L{p.Level}")));
                }
            }
            return teams;
        }
    }
}
