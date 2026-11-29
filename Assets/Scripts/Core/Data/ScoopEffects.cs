using System;
using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    /// <summary>When a scoop effect fires.</summary>
    public enum EffectTrigger
    {
        BattleStart, // once, before the first lick
        Lick,        // every lick of this scoop (hurried licks too)
        Shift,       // every time the judges swap seats
        Victory,     // after a won battle (only Grow and Coin work here)
        Defeat       // after a lost battle (only Grow and Coin work here)
    }

    /// <summary>What a scoop effect does.</summary>
    public enum EffectAction
    {
        Like,  // N Like to this cone, times the judge multiplier (like a lick)
        Hurry, // the target scoops are licked at once (their cooldown is not reset)
        Boost, // +N to a stat of the targets until the end of the battle
        Grow,  // +N to a stat of the targets until the end of the run (also this battle)
        Coin   // +N coins at the start of the next day
    }

    /// <summary>Which scoops of the cone an effect reaches. The cone is a pyramid: 0-1-2 bottom, 3-4 middle, 5 top.</summary>
    public enum EffectTarget
    {
        Self,
        Front,    // the neighbor on the right, same row
        Behind,   // the neighbor on the left, same row
        Touching, // every neighbor: left, right, below and above
        Below,    // the scoops this one rests on
        Above     // the scoops resting on this one
    }

    /// <summary>Stats that Boost and Grow change. The status stats add to the amount applied on each lick.</summary>
    public enum ScoopStat
    {
        Like,
        Cooldown, // in percent: -10 = licks 10% faster
        Voracity,
        Tastiness,
        Freeze,
        Astringency
    }

    [Serializable]
    public struct ScoopEffect
    {
        public EffectTrigger trigger;
        public EffectAction action;
        [Tooltip("Hurry / Boost / Grow: which scoops of the cone (Self = this scoop)")]
        public EffectTarget target;
        [Tooltip("Boost / Grow: the stat that changes")]
        public ScoopStat stat;
        [Tooltip("Like / Boost / Grow / Coin: N (times the scoop level if the Battle Config says so). " +
                 "Cooldown is in percent: negative = faster. Ignored by Hurry")]
        public int amount;
    }

    /// <summary>Rules shared by the simulation, the shop preview and the texts.</summary>
    /// <example>
    /// <code>
    /// var e = new ScoopEffect { trigger = EffectTrigger.Victory, action = EffectAction.Coin, amount = 2 };
    /// ScoopEffects.IsValid(e);                  // true: Coin works after the battle
    /// ScoopEffects.Amount(e, 3, battleConfig);  // 6 when effects scale with level
    /// ScoopEffects.Cooldown(2f, -10);           // 1.8 s
    /// ScoopEffects.Cooldown(2f, -100);          // 0 s: licks as often as the simulation allows
    /// </code>
    /// </example>
    public static class ScoopEffects
    {
        public static readonly int StatCount = Enum.GetValues(typeof(ScoopStat)).Length;

        public static bool UsesTarget(EffectAction action) =>
            action == EffectAction.Hurry || action == EffectAction.Boost || action == EffectAction.Grow;

        public static bool UsesStat(EffectAction action) => action == EffectAction.Boost || action == EffectAction.Grow;

        public static bool UsesAmount(EffectAction action) => action != EffectAction.Hurry;

        /// <summary>The effect reaches other scoops of the cone, so where the scoop sits matters.</summary>
        public static bool IsPositional(ScoopEffect effect) => UsesTarget(effect.action) && effect.target != EffectTarget.Self;

        public static bool IsAfterBattle(EffectTrigger trigger) => trigger == EffectTrigger.Victory || trigger == EffectTrigger.Defeat;

        /// <summary>After the battle there are no licks left: only Grow and Coin still mean something.</summary>
        public static bool IsValid(ScoopEffect effect) =>
            !IsAfterBattle(effect.trigger) || effect.action == EffectAction.Grow || effect.action == EffectAction.Coin;

        public static bool HasPositional(ScoopData data)
        {
            if (data == null || data.effects == null) return false;
            foreach (var e in data.effects)
                if (IsValid(e) && IsPositional(e)) return true;
            return false;
        }

        /// <summary>N of the effect for a scoop of this level.</summary>
        public static int Amount(ScoopEffect effect, int level, BattleConfig config)
        {
            if (!UsesAmount(effect.action)) return 0;
            bool scale = config == null || config.effectsScaleWithLevel;
            return scale ? effect.amount * Math.Max(1, level) : effect.amount;
        }

        /// <summary>The status a stat feeds, or null for Like and Cooldown.</summary>
        public static StatusType? StatusOf(ScoopStat stat)
        {
            switch (stat)
            {
                case ScoopStat.Voracity: return StatusType.Voracity;
                case ScoopStat.Tastiness: return StatusType.Tastiness;
                case ScoopStat.Freeze: return StatusType.Freeze;
                case ScoopStat.Astringency: return StatusType.Astringency;
                default: return null;
            }
        }

        public static ScoopStat? StatOf(StatusType status)
        {
            switch (status)
            {
                case StatusType.Voracity: return ScoopStat.Voracity;
                case StatusType.Tastiness: return ScoopStat.Tastiness;
                case StatusType.Freeze: return ScoopStat.Freeze;
                case StatusType.Astringency: return ScoopStat.Astringency;
                default: return null;
            }
        }

        /// <summary>
        /// What one lick of a scoop puts on the judge: the flavor amount (x level if configured) plus the stat bonus
        /// (Grow + Boost). Shift is "every N licks": no level, no bonus.
        /// </summary>
        /// <example><code>int voracity = ScoopEffects.StatusAmount(data, StatusType.Voracity, 2, bonusVoracity, battleConfig);</code></example>
        public static int StatusAmount(ScoopData data, StatusType status, int level, int bonus, BattleConfig config)
        {
            int amount = 0;
            if (data != null && data.onLickStatuses != null)
                foreach (var s in data.onLickStatuses)
                    if (s.status == status && s.amount > 0) amount += s.amount;
            if (status == StatusType.Shift) return amount;
            if (ScalesWithLevel(status, config)) amount *= Math.Max(1, level);
            return Math.Max(0, amount + bonus);
        }

        /// <summary>Whether the amount of this status grows with the scoop level (Shift never does; Freeze only if the config says so).</summary>
        /// <example><code>if (ScoopEffects.ScalesWithLevel(StatusType.Freeze, battleConfig)) amount *= level;</code></example>
        public static bool ScalesWithLevel(StatusType status, BattleConfig config)
        {
            if (status == StatusType.Shift) return false;
            if (config == null) return true;
            return status == StatusType.Freeze ? config.statusesScaleWithLevel && config.freezeScalesWithLevel : config.statusesScaleWithLevel;
        }

        /// <summary>For Cooldown lower is better; for every other stat higher is better.</summary>
        public static int Best(ScoopStat stat, int a, int b) => stat == ScoopStat.Cooldown ? Math.Min(a, b) : Math.Max(a, b);

        /// <summary>
        /// Cooldown after a percent bonus (-10 = 10% of the base cooldown faster). No lower limit: at -100% or less it is 0
        /// and the scoop licks as often as the simulation allows (BattleConfig.maxLicksPerStep).
        /// </summary>
        public static float Cooldown(float baseCooldown, int percent)
        {
            float factor = Math.Max(0f, 1f + percent / 100f);
            return Math.Max(0.1f, baseCooldown) * factor;
        }
    }

    /// <summary>
    /// The cone as a pyramid of rows, bottom row first: with 6 slots, 0-1-2 (left to right), 3-4, then 5.
    /// A scoop rests on the two scoops under it (3 on 0 and 1, 5 on 3 and 4).
    /// </summary>
    public static class ConeLayout
    {
        public const int DefaultSlots = 6;

        /// <summary>The cone slots an effect from <paramref name="slot"/> reaches (empty slots included).</summary>
        /// <example>
        /// <code>
        /// var slots = new List&lt;int&gt;();                     // reuse it: Targets clears it first
        /// ConeLayout.Targets(1, EffectTarget.Above, slots);   // { 3, 4 }
        /// ConeLayout.Targets(5, EffectTarget.Below, slots);   // { 3, 4 }
        /// ConeLayout.Targets(5, EffectTarget.Front, slots);   // { } (the top row has one scoop)
        /// </code>
        /// </example>
        public static void Targets(int slot, EffectTarget target, List<int> into, int slotCount = DefaultSlots)
        {
            into.Clear();
            int baseRow = BaseSize(slotCount);
            if (!TryPosition(slot, baseRow, slotCount, out int row, out int pos)) return;

            switch (target)
            {
                case EffectTarget.Self:
                    into.Add(slot);
                    break;
                case EffectTarget.Front:
                    Add(into, row, pos + 1, baseRow, slotCount);
                    break;
                case EffectTarget.Behind:
                    Add(into, row, pos - 1, baseRow, slotCount);
                    break;
                case EffectTarget.Below:
                    Add(into, row - 1, pos, baseRow, slotCount);
                    Add(into, row - 1, pos + 1, baseRow, slotCount);
                    break;
                case EffectTarget.Above:
                    Add(into, row + 1, pos - 1, baseRow, slotCount);
                    Add(into, row + 1, pos, baseRow, slotCount);
                    break;
                case EffectTarget.Touching:
                    Add(into, row, pos - 1, baseRow, slotCount);
                    Add(into, row, pos + 1, baseRow, slotCount);
                    Add(into, row - 1, pos, baseRow, slotCount);
                    Add(into, row - 1, pos + 1, baseRow, slotCount);
                    Add(into, row + 1, pos - 1, baseRow, slotCount);
                    Add(into, row + 1, pos, baseRow, slotCount);
                    break;
            }
        }

        // smallest bottom row whose pyramid holds every slot (6 slots -> 3)
        static int BaseSize(int slotCount)
        {
            int b = 1;
            while (b * (b + 1) / 2 < slotCount) b++;
            return b;
        }

        static int RowStart(int row, int baseRow)
        {
            int start = 0;
            for (int r = 0; r < row; r++) start += baseRow - r;
            return start;
        }

        static bool TryPosition(int slot, int baseRow, int slotCount, out int row, out int pos)
        {
            row = pos = -1;
            if (slot < 0 || slot >= slotCount) return false;
            int start = 0;
            for (int r = 0; r < baseRow; r++)
            {
                int size = baseRow - r;
                if (slot < start + size)
                {
                    row = r;
                    pos = slot - start;
                    return true;
                }
                start += size;
            }
            return false;
        }

        static void Add(List<int> into, int row, int pos, int baseRow, int slotCount)
        {
            if (row < 0 || row >= baseRow || pos < 0 || pos >= baseRow - row) return;
            int slot = RowStart(row, baseRow) + pos;
            if (slot < slotCount && !into.Contains(slot)) into.Add(slot);
        }
    }
}
