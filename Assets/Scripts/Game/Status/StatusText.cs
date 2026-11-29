using System.Globalization;
using System.Text;

using ScoopBattle.Core;

namespace ScoopBattle.UI
{
    /// <summary>
    /// Player-facing texts of the statuses, computed from the Battle Config so they stay right after a rebalance:
    /// the rule (catalog text with its {tokens} filled) and a concrete forecast for one scoop
    /// ("6+5+4... = 21 Like per lick").
    /// </summary>
    public static class StatusText
    {
        static readonly StringBuilder sb = new StringBuilder(64);

        /// <summary>Amount a lick of a scoop of this level actually applies (statuses scale with level, Shift never does, Freeze by config).</summary>
        public static int EffectiveAmount(StatusType status, int baseAmount, int level, BattleConfig config)
        {
            if (!ScoopEffects.ScalesWithLevel(status, config)) return baseAmount;
            return baseAmount * System.Math.Max(1, level);
        }

        /// <summary>The catalog rule with the config values in place of its tokens.</summary>
        public static string Rule(StatusIconCatalog catalog, StatusType status, BattleConfig config)
        {
            string rule = catalog != null ? catalog.RuleFor(status) : string.Empty;
            if (string.IsNullOrEmpty(rule) || config == null || rule.IndexOf('{') < 0) return rule;
            sb.Clear().Append(rule)
              .Replace("{every}", Every(config))
              .Replace("{voracityDecay}", config.voracityDecay.ToString(CultureInfo.InvariantCulture))
              .Replace("{tastinessGrowth}", config.tastinessGrowth.ToString(CultureInfo.InvariantCulture))
              .Replace("{freezeThreshold}", config.freezeThreshold.ToString(CultureInfo.InvariantCulture))
              .Replace("{freezeDuration}", Num(config.freezeDuration))
              .Replace("{refreshedMultiplier}", Num(config.refreshedMultiplier))
              .Replace("{refreshedDuration}", Num(config.refreshedDuration))
              .Replace("{astringencyMultiplier}", Num(config.astringencyMultiplier))
              .Replace("{sourStatusMultiplier}", Num(config.sourStatusMultiplier));
            return sb.ToString();
        }

        /// <summary>What one lick with this (effective) amount is worth, in numbers. Empty when amount is not positive.</summary>
        public static string Forecast(StatusType status, int amount, BattleConfig config)
        {
            if (amount <= 0 || config == null) return string.Empty;
            switch (status)
            {
                case StatusType.Voracity: return VoracityForecast(amount, config);
                case StatusType.Tastiness:
                {
                    int g = config.tastinessGrowth;
                    if (g <= 0) return $"Per lick: +{amount} {Every(config)}, forever";
                    return $"Per lick: +{amount}, +{amount + g}, +{amount + 2 * g}... {Every(config)}, never fades";
                }
                case StatusType.Freeze:
                {
                    int licks = (config.freezeThreshold + amount - 1) / amount;
                    return licks <= 1
                        ? $"Per lick: {amount}/{config.freezeThreshold}, freezes at once"
                        : $"Per lick: {amount}/{config.freezeThreshold}, frozen every {licks} licks";
                }
                case StatusType.Astringency:
                {
                    if (config.astringencyDecay <= 0) return "Per lick: sour forever";
                    int ticks = (amount + config.astringencyDecay - 1) / config.astringencyDecay;
                    return $"Per lick: sour for {Num(ticks * config.statusTickInterval)}s";
                }
                case StatusType.Shift:
                    return amount == 1 ? "Every lick of this scoop" : $"Every {amount} licks of this scoop";
                default: return string.Empty;
            }
        }

        /// <summary>Text of a judge's pill: the stacks, and the threshold for Freeze ("3/10").</summary>
        public static string PillCount(StatusType status, int stacks, BattleConfig config)
        {
            if (status == StatusType.Freeze && config != null) return $"{stacks}/{config.freezeThreshold}";
            return stacks.ToString(CultureInfo.InvariantCulture);
        }

        static string VoracityForecast(int amount, BattleConfig config)
        {
            int decay = config.voracityDecay;
            if (decay <= 0) return $"Per lick: +{amount} {Every(config)}, forever";

            int total = 0;
            int terms = 0;
            sb.Clear().Append("Per lick: ");
            for (int v = amount; v > 0; v -= decay)
            {
                total += v;
                if (terms < 3) sb.Append(terms == 0 ? "" : "+").Append(v.ToString(CultureInfo.InvariantCulture));
                else if (terms == 3) sb.Append("...");
                terms++;
            }
            if (terms > 1) sb.Append(" = ").Append(total.ToString(CultureInfo.InvariantCulture));
            sb.Append(" Like");
            return sb.ToString();
        }

        static string Every(BattleConfig config) =>
            System.Math.Abs(config.statusTickInterval - 1f) < 0.01f ? "every second" : $"every {Num(config.statusTickInterval)}s";

        static string Num(float value) => value.ToString("0.#", CultureInfo.InvariantCulture);
    }
}
