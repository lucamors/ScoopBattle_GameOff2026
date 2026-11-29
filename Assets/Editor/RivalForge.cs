using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using ScoopBattle.Core;

using UnityEngine;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// Builds rival teams from the cones the bots serve each day ("ghost" teams, like the
    /// snapshots of other players that will come from the backend). For every day it ranks the
    /// snapshots by strength against each other and keeps the ones at the requested percentiles.
    /// </summary>
    public static class RivalForge
    {
        static readonly Dictionary<string, string[]> NamesByFlavor = new Dictionary<string, string[]>
        {
            { "chocolate", new[] { "Choco Bros", "Cocoa Crew", "Fudge Factory", "Brownie Bianca", "Mocha Max" } },
            { "mint", new[] { "Mint Condition", "Frosty Fred", "Arctic Andy", "Polar Pete", "Chilly Chiara" } },
            { "lemon", new[] { "Sour Sue", "Lemon Squad", "Zesty Zoe", "Citrus Carlo", "Pucker Pia" } },
            { "strawberry", new[] { "Berry Belle", "Ice Queen", "Pink Paolo", "Sorbet Storm", "Fragola Fede" } },
            { "fior_di_latte", new[] { "Vanilla Kid", "Nonna Gina", "Il Maestro", "Grand Gelato", "Creamy Clara" } },
            { "black_cherry", new[] { "Cherry Bomb", "Tart Tyrant", "Dark Duchess", "Amarena Ada", "Black Bart" } },
            { "vanilla", new[] { "Vanilla Vic", "Bean Queen", "Plain Jane", "Sweet Sofia", "Pod Squad" } },
            { "stracciatella", new[] { "Shard Shark", "Chip Chiara", "Speckle Sam", "Flake Fabio", "Strappo Stan" } },
            { "pistachio", new[] { "Nutty Nico", "Green Giulia", "Pista Pete", "Bronte Boss", "Shell Shock" } },
            { "salted_caramel", new[] { "Salty Sal", "Caramel Cara", "Toffee Tom", "Golden Gigi", "Pinch Paola" } },
            { "coffee", new[] { "Espresso Ezio", "Barista Bea", "Java Jack", "Ristretto Rita", "Moka Mario" } },
            { "gianduja", new[] { "Hazel Hank", "Nocciola Nora", "Turin Tony", "Choco Nut", "Gianni Duja" } },
            { "chili_chocolate", new[] { "Hot Lips", "Spicy Spike", "Pepper Pia", "Cayenne Kai", "Fire Fudge" } },
            { "tiramisu", new[] { "Pick-Me-Up", "Savoiardo Sid", "Mascarpone Max", "Cocoa Dusty", "Layer Lisa" } },
            { "watermelon", new[] { "Melon Mel", "Seedy Steve", "Rind Rider", "Anguria Anna", "Juicy Jo" } },
            { "wild_blueberry", new[] { "Blue Bruno", "Berry Blizzard", "Indigo Ida", "Mirtillo Mia", "Frost Berry" } },
            { "orange", new[] { "Orange Otto", "Zest Zara", "Sicily Sun", "Arancia Ari", "Peel Paul" } },
            { "grapefruit", new[] { "Bitter Bob", "Pink Pompelmo", "Grape Greta", "Ruby Red", "Sour Saul" } },
        };

        static GameSettings Settings => Resources.Load<GameSettings>(GameSettings.ResourcePath);

        /// <summary>
        /// Plays bot runs and returns perDay teams for every day, picked at the given strength percentiles (0..1).
        /// </summary>
        public static List<OpponentTeam> Forge(int runs, int seed, float[] percentiles, StringBuilder report = null) =>
            Forge(runs, seed, new[] { percentiles }, report);

        /// <summary>Percentiles per day (index 0 = day 1; the last row is reused for later days).</summary>
        public static List<OpponentTeam> Forge(int runs, int seed, float[][] percentilesByDay, StringBuilder report = null)
        {
            var s = Settings;
            var values = BalanceLab.MeasureValues();
            var strategies = new[] { BalanceLab.Strategy.Value, BalanceLab.Strategy.Fusion, BalanceLab.Strategy.Smart, BalanceLab.Strategy.Random };
            var byDay = new Dictionary<int, List<List<(ScoopData data, int level)>>>();
            for (int i = 0; i < runs; i++)
            {
                var r = BalanceLab.PlayRun(strategies[i % strategies.Length], null, seed + i * 104729, values);
                for (int d = 0; d < r.dailyCones.Count; d++)
                {
                    if (r.dailyCones[d].Count == 0) continue;
                    if (!byDay.TryGetValue(d + 1, out var list)) byDay[d + 1] = list = new List<List<(ScoopData, int)>>();
                    list.Add(r.dailyCones[d]);
                }
            }

            var teams = new List<OpponentTeam>();
            var usedNames = new HashSet<string>();
            var rng = new System.Random(seed);
            for (int day = 1; day <= s.battleConfig.plannedDays; day++)
            {
                if (!byDay.TryGetValue(day, out var cones) || cones.Count == 0) continue;
                int target = s.battleConfig.TargetForDay(day);

                // strength = average margin against a sample of the other cones of the same day
                var sample = cones.OrderBy(_ => rng.Next()).Take(24).ToList();
                var ranked = cones
                    .Distinct(new ConeComparer())
                    .Select(c => (cone: c, strength: sample.Average(o => Margin(c, o, target))))
                    .OrderBy(x => x.strength)
                    .ToList();

                var usedMains = new HashSet<string>();
                var picked = new HashSet<int>();
                foreach (float p in percentilesByDay[Math.Min(day, percentilesByDay.Length) - 1])
                {
                    // around the percentile, prefer a cone led by a flavor not used yet today (variety)
                    int center = Mathf.Clamp(Mathf.RoundToInt(p * (ranked.Count - 1)), 0, ranked.Count - 1);
                    int window = Mathf.Max(1, Mathf.RoundToInt(ranked.Count * VarietyWindow));
                    int best = -1;
                    for (int k = 0; k <= window && best < 0; k++)
                        foreach (int i in new[] { center - k, center + k })
                            if (i >= 0 && i < ranked.Count && !picked.Contains(i) && !usedMains.Contains(MainFlavor(ranked[i].cone)))
                            { best = i; break; }
                    if (best < 0) best = center;
                    picked.Add(best);
                    var pick = ranked[best];
                    usedMains.Add(MainFlavor(pick.cone));
                    var team = new OpponentTeam { day = day, name = PickName(pick.cone, usedNames) };
                    for (int i = 0; i < pick.cone.Count; i++)
                        team.scoops.Add(new OpponentScoop { flavorId = pick.cone[i].data.id, level = pick.cone[i].level, slot = i });
                    teams.Add(team);
                    report?.AppendLine($"  day {day} p{p * 100f:0} {team.name,-15} strength {pick.strength * 100f,6:0.0}  " +
                                       string.Join(", ", pick.cone.Select(x => $"{x.data.displayName} L{x.level}")));
                }
            }
            return teams;
        }

        static float Margin(List<(ScoopData data, int level)> a, List<(ScoopData data, int level)> b, int target)
        {
            var r = BalanceLab.Fight(a, b, target);
            return (r.player - r.opponent) / target;
        }

        /// <summary>Share of the ranked cones searched around a percentile to find a different lead flavor.</summary>
        const float VarietyWindow = 0.06f;

        /// <summary>Flavors of the cone, the one with the most levels first (ties: cone order).</summary>
        static IEnumerable<string> FlavorsByWeight(List<(ScoopData data, int level)> cone) =>
            cone.GroupBy(x => x.data.id).OrderByDescending(g => g.Sum(x => x.level)).Select(g => g.Key);

        static string MainFlavor(List<(ScoopData data, int level)> cone) => FlavorsByWeight(cone).First();

        static string PickName(List<(ScoopData data, int level)> cone, HashSet<string> used)
        {
            // the lead flavor's names first, then the other flavors of the cone
            foreach (var flavor in FlavorsByWeight(cone))
                if (NamesByFlavor.TryGetValue(flavor, out var names))
                    foreach (var n in names)
                        if (used.Add(n)) return n;
            string fallback = "Gelato Gang " + (used.Count + 1);
            used.Add(fallback);
            return fallback;
        }

        class ConeComparer : IEqualityComparer<List<(ScoopData data, int level)>>
        {
            static string Key(List<(ScoopData data, int level)> c) =>
                string.Join("|", c.Select(x => x.data.id + x.level).OrderBy(x => x));

            public bool Equals(List<(ScoopData data, int level)> a, List<(ScoopData data, int level)> b) => Key(a) == Key(b);
            public int GetHashCode(List<(ScoopData data, int level)> c) => Key(c).GetHashCode();
        }
    }
}
