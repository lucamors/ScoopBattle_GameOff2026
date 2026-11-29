using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using ScoopBattle.Core;

namespace ScoopBattle.EditorTools
{
    public static partial class BalanceLab
    {
        /// <summary>What the report plays and prints (set by the Balance Lab window).</summary>
        [Serializable]
        public class ReportOptions
        {
            public int runs = 200;
            public int seed = 1234;
            /// <summary>Bots that play (Mono is driven by <see cref="monoFlavors"/>).</summary>
            public List<Strategy> strategies = new List<Strategy> { Strategy.Random, Strategy.Value, Strategy.Fusion, Strategy.Placed, Strategy.Smart };
            /// <summary>One Mono bot per flavor listed here. Empty = no Mono bot.</summary>
            public List<ScoopData> monoFlavors = new List<ScoopData>();
            public bool shopOdds = true;
            public bool flavorTable = true;
            public bool rivalTable = true;
            public bool coneShares = true;
        }

        /// <summary>Everything: every bot, one Mono bot per flavor, every table.</summary>
        public static string FullReport(int runsPerStrategy, int seed)
        {
            var options = new ReportOptions { runs = runsPerStrategy, seed = seed };
            options.monoFlavors.AddRange(Settings.scoopDatabase.scoops.Where(f => f != null));
            return Report(options);
        }

        /// <param name="progress">Called before each run with (label, 0..1); return true to cancel.</param>
        public static string Report(ReportOptions o, Func<string, float, bool> progress = null)
        {
            var s = Settings;
            var report = new StringBuilder();
            report.AppendLine($"BALANCE REPORT  {DateTime.Now:yyyy-MM-dd HH:mm}  runs {o.runs}  seed {o.seed}");
            report.AppendLine();

            if (o.shopOdds) report.AppendLine(ShopOddsTable()).AppendLine();

            progress?.Invoke("Measuring flavors", 0f);
            var values = MeasureValues(o.flavorTable ? report : null);
            if (o.flavorTable) report.AppendLine();

            if (o.rivalTable)
            {
                report.AppendLine("RIVAL TEAMS (time a rival needs to reach the target against 3 x Fior di Latte Lv1)");
                var starter = Enumerable.Repeat((s.scoopDatabase.FindById("fior_di_latte"), 1), 3).ToList();
                foreach (var opp in s.opponentDatabase.teams)
                {
                    int target = s.battleConfig.TargetForDay(opp.day);
                    var sim = Fight(starter, FromOpponent(opp), target);
                    int cost = opp.scoops.Sum(x => { var d = s.scoopDatabase.FindById(x.flavorId); return d == null ? 0 : d.cost * Copies(x.level); });
                    report.AppendLine($"  day {opp.day} {opp.name,-15} value {cost,3} coins   time-to-target {sim.time,5:0.0}s");
                }
                report.AppendLine();
            }

            // every bot to play: (label, strategy, favorite)
            var bots = o.strategies.Where(st => st != Strategy.Mono)
                                   .Select(st => (label: st.ToString(), strategy: st, favorite: (ScoopData)null))
                                   .Concat(o.monoFlavors.Where(f => f != null)
                                                        .Select(f => (label: "Mono " + f.displayName, strategy: Strategy.Mono, favorite: f)))
                                   .ToList();

            var all = new List<RunResult>();
            report.AppendLine($"BOTS ({o.runs} runs each)");
            report.AppendLine($"{"bot",-22}{"run win",8}{"wins",9}{"lv3 %",7}   loss % by day 1..{s.battleConfig.plannedDays,-24}avg battle s by day");
            int total = Math.Max(1, bots.Count * o.runs), done = 0;
            foreach (var bot in bots)
            {
                var rs = new List<RunResult>();
                for (int i = 0; i < o.runs; i++)
                {
                    if (progress != null && progress($"{bot.label}  run {i + 1}/{o.runs}", done / (float)total))
                    {
                        report.AppendLine("(cancelled)");
                        return report.ToString();
                    }
                    rs.Add(PlayRun(bot.strategy, bot.favorite, o.seed + i * 7919, values));
                    done++;
                }
                all.AddRange(rs);
                report.AppendLine(BotLine(bot.label, rs, s.battleConfig.plannedDays));
            }
            report.AppendLine();

            if (o.coneShares && all.Count > 0)
            {
                report.AppendLine("FINAL CONES (share of cone slots, every bot except Random)");
                var cones = all.Where(r => r.strategy != Strategy.Random).ToList();
                var winners = cones.Where(r => r.won).ToList();
                foreach (var flavor in s.scoopDatabase.scoops.Where(f => f != null))
                    report.AppendLine($"  {flavor.displayName,-14} all {Share(cones, flavor) * 100f,5:0.0}%   winners {Share(winners, flavor) * 100f,5:0.0}%");
            }
            return report.ToString();
        }

        public static string ShopOddsTable()
        {
            var s = Settings;
            var cfg = s.shopConfig;
            int tiers = cfg.TierCount;
            var counts = new int[tiers];
            for (int t = 0; t < tiers; t++) counts[t] = s.scoopDatabase.GetTier(t + 1).Count;

            var sb = new StringBuilder();
            sb.AppendLine("SHOP ODDS (chance of each tier per offer; in brackets the chance of one single flavor of that tier)");
            sb.Append("day".PadRight(5));
            for (int t = 0; t < tiers; t++) sb.Append((cfg.TierName(t + 1) + " x" + counts[t]).PadRight(22));
            sb.AppendLine();
            for (int day = 1; day <= s.battleConfig.plannedDays; day++)
            {
                float[] odds = cfg.TierOddsForDay(day);
                float total = 0f;
                for (int t = 0; t < tiers; t++) if (counts[t] > 0) total += odds[t];
                sb.Append($"{day,-5}");
                for (int t = 0; t < tiers; t++)
                {
                    float p = counts[t] > 0 && total > 0f ? odds[t] / total : 0f;
                    float each = counts[t] > 0 ? p / counts[t] : 0f;
                    sb.Append($"{p * 100f,5:0}%  ({each * 100f,4:0.0}% each)  ");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        static string BotLine(string name, List<RunResult> rs, int maxDays)
        {
            var lossByDay = new StringBuilder();
            var timeByDay = new StringBuilder();
            for (int day = 1; day <= maxDays; day++)
            {
                var played = rs.Where(r => r.outcomes.Count >= day).ToList();
                if (played.Count == 0) { lossByDay.Append($"{"-",5}"); timeByDay.Append($"{"-",5}"); continue; }
                float loss = played.Count(r => r.outcomes[day - 1] == BattleOutcome.OpponentWin) / (float)played.Count;
                lossByDay.Append($"{loss * 100f,5:0}");
                timeByDay.Append($"{played.Average(r => r.times[day - 1]),5:0}");
            }
            return $"{name,-22}{rs.Count(r => r.won) * 100f / rs.Count,7:0}%{rs.Average(r => r.wins),9:0.0}{rs.Count(r => r.maxLevel >= 3) * 100f / rs.Count,6:0}%   {lossByDay}   {timeByDay}";
        }
    }
}
