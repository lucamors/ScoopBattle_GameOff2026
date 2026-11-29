using System.Collections.Generic;
using System.Globalization;
using System.Text;

using ScoopBattle.Core;

using UnityEngine;

namespace ScoopBattle.UI
{
    /// <summary>Keywords of the scoop effects: triggers, actions and cone positions (explained in the keyword tooltip).</summary>
    public enum EffectKeyword
    {
        OnBattleStart, OnLick, OnShift, OnVictory, OnDefeat,
        Like, Hurry, Boost, Grow, Coin,
        Front, Behind, Touching, Below, Above
    }

    /// <summary>
    /// Player-facing texts of the scoop effects, generated from <see cref="ScoopData.effects"/> so a card always says
    /// what the scoop really does at its level ("<b>On Victory</b>: gain 4 Coin").
    /// Triggers are bold, actions in their keyword color; <see cref="Rule"/> explains each keyword.
    /// </summary>
    /// <example>
    /// <code>
    /// label.text = EffectText.Describe(data, level, battleConfig);   // empty when the flavor has no effects
    /// var keywords = new List&lt;EffectKeyword&gt;();
    /// EffectText.Keywords(data, keywords);                          // for the tooltip blocks
    /// string rule = EffectText.Rule(EffectKeyword.Hurry, battleConfig);
    /// </code>
    /// </example>
    public static class EffectText
    {
        static readonly StringBuilder sb = new StringBuilder(128);

        public static string NameOf(EffectKeyword k)
        {
            switch (k)
            {
                case EffectKeyword.OnBattleStart: return "On Battle Start";
                case EffectKeyword.OnLick: return "On Lick";
                case EffectKeyword.OnShift: return "On Shift";
                case EffectKeyword.OnVictory: return "On Victory";
                case EffectKeyword.OnDefeat: return "On Defeat";
                default: return k.ToString();
            }
        }

        /// <summary>Keyword color, readable on the dark tooltip and on the cream card.</summary>
        public static Color ColorOf(EffectKeyword k)
        {
            switch (k)
            {
                case EffectKeyword.Like: return new Color32(0xe8, 0x3b, 0x7a, 0xff);
                case EffectKeyword.Hurry: return new Color32(0xf0, 0x7a, 0x00, 0xff);
                case EffectKeyword.Boost: return new Color32(0x1f, 0xa8, 0x4a, 0xff);
                case EffectKeyword.Grow: return new Color32(0x8a, 0x5c, 0xe0, 0xff);
                case EffectKeyword.Coin: return new Color32(0xd9, 0x9a, 0x00, 0xff);
                case EffectKeyword.Front:
                case EffectKeyword.Behind:
                case EffectKeyword.Touching:
                case EffectKeyword.Below:
                case EffectKeyword.Above: return new Color32(0x29, 0xad, 0xff, 0xff);
                default: return new Color32(0xff, 0xec, 0x27, 0xff);   // triggers
            }
        }

        public static EffectKeyword KeywordOf(EffectTrigger t) => (EffectKeyword)((int)EffectKeyword.OnBattleStart + (int)t);
        public static EffectKeyword KeywordOf(EffectAction a) => (EffectKeyword)((int)EffectKeyword.Like + (int)a);

        public static EffectKeyword? KeywordOf(EffectTarget t)
        {
            if (t == EffectTarget.Self) return null;
            return (EffectKeyword)((int)EffectKeyword.Front + (int)t - (int)EffectTarget.Front);
        }

        /// <summary>What the keyword means, for its tooltip block.</summary>
        public static string Rule(EffectKeyword k, BattleConfig config)
        {
            switch (k)
            {
                case EffectKeyword.OnBattleStart: return "Once, when the battle begins.";
                case EffectKeyword.OnLick: return "Every time this scoop is licked.";
                case EffectKeyword.OnShift: return "Every time the judges swap seats.";
                case EffectKeyword.OnVictory: return "After a won battle.";
                case EffectKeyword.OnDefeat: return "After a lost battle.";
                case EffectKeyword.Like: return "Gives Like to this cone, like a lick: the judge's multipliers apply.";
                case EffectKeyword.Hurry: return "Those scoops are licked right away; their cooldown keeps running. A hurried lick never Hurries.";
                case EffectKeyword.Boost: return "Raises a stat until the end of the battle.";
                case EffectKeyword.Grow: return "Raises a stat for the rest of the run, starting now.";
                case EffectKeyword.Coin: return "Extra coins at the start of the next day.";
                case EffectKeyword.Front: return "The neighbor on the right, same row.";
                case EffectKeyword.Behind: return "The neighbor on the left, same row.";
                case EffectKeyword.Touching: return "Every neighbor: left, right, below and above.";
                case EffectKeyword.Below: return "The scoops this one rests on.";
                case EffectKeyword.Above: return "The scoops resting on this one.";
                default: return string.Empty;
            }
        }

        /// <summary>One line per effect, at this level. Empty when the flavor has no (valid) effects.</summary>
        public static string Describe(ScoopData data, int level, BattleConfig config)
        {
            if (data == null || data.effects == null || data.effects.Count == 0) return string.Empty;
            sb.Clear();
            foreach (var e in data.effects)
            {
                if (!ScoopEffects.IsValid(e)) continue;
                if (sb.Length > 0) sb.Append('\n');
                AppendEffect(e, ScoopEffects.Amount(e, level, config));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Card layout: the effects grouped by trigger, each trigger on its own line in bold caps and
        /// <paramref name="triggerColor"/> (the faux bold alone barely shows on the pixel font), its actions below
        /// ("ON SHIFT\n+42 Like\nHurry Touching scoops"); groups split by <paramref name="groupSeparator"/>.
        /// Empty when the flavor has no (valid) effects.
        /// </summary>
        public static string DescribeByTrigger(ScoopData data, int level, BattleConfig config, Color triggerColor,
                                               string groupSeparator = "\n")
        {
            if (data == null || data.effects == null || data.effects.Count == 0) return string.Empty;
            sb.Clear();
            string colorTag = "<color=#" + ColorUtility.ToHtmlStringRGBA(triggerColor) + "><b>";
            var effects = data.effects;
            for (int i = 0; i < effects.Count; i++)
            {
                var e = effects[i];
                if (!ScoopEffects.IsValid(e) || TriggerSeenBefore(effects, i)) continue;
                if (sb.Length > 0) sb.Append(groupSeparator);
                sb.Append(colorTag).Append(NameOf(KeywordOf(e.trigger)).ToUpperInvariant()).Append("</b></color>");
                for (int j = i; j < effects.Count; j++)
                {
                    var f = effects[j];
                    if (f.trigger != e.trigger || !ScoopEffects.IsValid(f)) continue;
                    sb.Append('\n');
                    AppendAction(f, ScoopEffects.Amount(f, level, config), capitalize: true);
                }
            }
            return sb.ToString();
        }

        static bool TriggerSeenBefore(List<ScoopEffect> effects, int index)
        {
            for (int i = 0; i < index; i++)
                if (effects[i].trigger == effects[index].trigger && ScoopEffects.IsValid(effects[i])) return true;
            return false;
        }

        /// <summary>Text of one effect with its (level-scaled) N.</summary>
        public static string Describe(ScoopEffect e, int amount)
        {
            sb.Clear();
            AppendEffect(e, amount);
            return sb.ToString();
        }

        /// <summary>The keywords used by the flavor's effects, each once, triggers first.</summary>
        public static void Keywords(ScoopData data, List<EffectKeyword> into)
        {
            into.Clear();
            if (data == null || data.effects == null) return;
            foreach (var e in data.effects)
            {
                if (!ScoopEffects.IsValid(e)) continue;
                AddOnce(into, KeywordOf(e.trigger));
            }
            foreach (var e in data.effects)
            {
                if (!ScoopEffects.IsValid(e)) continue;
                AddOnce(into, KeywordOf(e.action));
                if (!ScoopEffects.UsesTarget(e.action)) continue;
                var pos = KeywordOf(e.target);
                if (pos.HasValue) AddOnce(into, pos.Value);
            }
        }

        static void AddOnce(List<EffectKeyword> list, EffectKeyword k)
        {
            if (!list.Contains(k)) list.Add(k);
        }

        static void AppendEffect(ScoopEffect e, int amount)
        {
            sb.Append("<b>").Append(NameOf(KeywordOf(e.trigger))).Append("</b>: ");
            AppendAction(e, amount, capitalize: false);
        }

        // what the effect does, without its trigger ("gain 4 Coin", "Hurry the scoops Above")
        static void AppendAction(ScoopEffect e, int amount, bool capitalize)
        {
            switch (e.action)
            {
                case EffectAction.Like:
                    sb.Append(Signed(amount)).Append(' ');
                    Keyword(EffectKeyword.Like);
                    break;
                case EffectAction.Coin:
                    sb.Append(capitalize ? "Gain " : "gain ").Append(amount.ToString(CultureInfo.InvariantCulture)).Append(' ');
                    Keyword(EffectKeyword.Coin);
                    break;
                case EffectAction.Hurry:
                    Keyword(EffectKeyword.Hurry);
                    sb.Append(' ').Append(e.target == EffectTarget.Self ? "itself" : TargetPhrase(e.target));
                    break;
                case EffectAction.Boost:
                case EffectAction.Grow:
                    Keyword(e.action == EffectAction.Boost ? EffectKeyword.Boost : EffectKeyword.Grow);
                    sb.Append(' ').Append(Signed(amount));
                    if (e.stat == ScoopStat.Cooldown) sb.Append('%');
                    sb.Append(StatIcon(e.stat));
                    if (e.target != EffectTarget.Self) sb.Append(" to ").Append(TargetPhrase(e.target));
                    break;
            }
        }

        static void Keyword(EffectKeyword k)
        {
            sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(ColorOf(k))).Append("><b>")
              .Append(NameOf(k)).Append("</b></color>");
        }

        /// <summary>"+2 Voracity", "-5% Cooldown" (plain text, e.g. the battle floating labels).</summary>
        public static string StatChange(ScoopStat stat, int amount)
        {
            string n = Signed(amount);
            return stat == ScoopStat.Cooldown ? n + "% Cooldown" : n + " " + stat;
        }

        static readonly string[] statIcons = BuildStatIcons();

        static string[] BuildStatIcons()
        {
            var tags = new string[System.Enum.GetValues(typeof(ScoopStat)).Length];
            for (int i = 0; i < tags.Length; i++)
                tags[i] = "<sprite name=\"" + ((ScoopStat)i).ToString().ToLowerInvariant() + "\">";
            return tags;
        }

        /// <summary>
        /// TMP tag of the stat icon ("&lt;sprite name="like"&gt;"), from the default sprite asset
        /// (ScoopBattle > Build Icon Sprite Asset). Effect texts write "+2" followed by the icon instead of the stat name.
        /// </summary>
        public static string StatIcon(ScoopStat stat) => statIcons[(int)stat];

        static string TargetPhrase(EffectTarget t)
        {
            switch (t)
            {
                case EffectTarget.Front: return "the scoop in <b>Front</b>";
                case EffectTarget.Behind: return "the scoop <b>Behind</b>";
                case EffectTarget.Touching: return "<b>Touching</b> scoops";
                case EffectTarget.Below: return "the scoops <b>Below</b>";
                case EffectTarget.Above: return "the scoops <b>Above</b>";
                default: return "itself";
            }
        }

        static string Signed(int n) => (n >= 0 ? "+" : "") + n.ToString(CultureInfo.InvariantCulture);
    }
}
