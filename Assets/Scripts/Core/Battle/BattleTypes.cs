using System;
using System.Collections.Generic;

namespace ScoopBattle.Core
{
    public enum BattleSide
    {
        Player = 0,
        Opponent = 1
    }

    public enum BattleOutcome
    {
        None,
        PlayerWin,
        OpponentWin,
        Draw
    }

    public enum ShiftReason
    {
        Halfway,
        ScoopEffect
    }

    /// <summary>
    /// A scoop during a battle. Its stats are the level stats plus its bonuses: the Grow bonuses it brought
    /// from the run, plus what Boost and Grow effects added during this battle.
    /// </summary>
    /// <example>
    /// <code>
    /// var scoop = new BattleScoop(data, 2, slot: 0, like: shopConfig.LikeAt(data, 2));
    /// scoop.Bonus(ScoopStat.Like);              // Grow + Boost so far
    /// scoop.Grown(ScoopStat.Cooldown);          // Grow gained in this battle (saved back to the run)
    /// int voracity = scoop.StatusAmount(StatusType.Voracity, battleConfig);
    /// </code>
    /// </example>
    public class BattleScoop
    {
        public ScoopData Data { get; }
        public int Level { get; }
        public int Slot { get; }
        public BattleTeam Team { get; internal set; }
        public float Timer { get; internal set; }
        public int Licks { get; internal set; }

        readonly int baseLike;
        readonly int[] bonus = new int[ScoopEffects.StatCount];
        readonly int[] grown = new int[ScoopEffects.StatCount];

        /// <param name="like">Like at this level (ShopConfig.LikeAt); null = flavor Like x level</param>
        /// <param name="growth">Grow bonuses carried from the run, indexed by <see cref="ScoopStat"/></param>
        public BattleScoop(ScoopData data, int level, int slot, int? like = null, int[] growth = null)
        {
            Data = data;
            Level = Math.Max(1, level);
            Slot = slot;
            baseLike = like ?? data.like * Level;
            if (growth != null)
                for (int i = 0; i < bonus.Length && i < growth.Length; i++) bonus[i] = growth[i];
            Timer = Cooldown;
        }

        /// <summary>Grow carried from the run + Boost and Grow of this battle.</summary>
        public int Bonus(ScoopStat stat) => bonus[(int)stat];

        /// <summary>Grow gained during this battle (to add to the run scoop afterwards).</summary>
        public int Grown(ScoopStat stat) => grown[(int)stat];

        /// <summary>Goes up every time a Boost or Grow changes a stat (e.g. the hover card refreshes on it).</summary>
        public int StatVersion { get; private set; }

        internal void Boost(ScoopStat stat, int amount)
        {
            bonus[(int)stat] += amount;
            StatVersion++;
        }

        internal void Grow(ScoopStat stat, int amount)
        {
            bonus[(int)stat] += amount;
            grown[(int)stat] += amount;
            StatVersion++;
        }

        public int LikeBonus => bonus[(int)ScoopStat.Like];
        public int Like => Math.Max(0, baseLike + LikeBonus);
        public float Cooldown => ScoopEffects.Cooldown(Data.cooldown, bonus[(int)ScoopStat.Cooldown]);
        public float CooldownProgress => Cooldown <= 0f ? 1f : Math.Max(0f, Math.Min(1f, 1f - Timer / Cooldown));

        /// <summary>What one lick puts on the judge: the flavor amount (x level if configured) plus the stat bonus.</summary>
        public int StatusAmount(StatusType status, BattleConfig config)
        {
            ScoopStat? stat = ScoopEffects.StatOf(status);
            return ScoopEffects.StatusAmount(Data, status, Level, stat.HasValue ? bonus[(int)stat.Value] : 0, config);
        }
    }

    public class BattleTeam
    {
        public string Name { get; }
        public BattleSide Side { get; internal set; }
        public IReadOnlyList<BattleScoop> Scoops { get; }
        public float Score { get; internal set; }
        /// <summary>Coins earned by Coin effects in this battle (paid at the start of the next day).</summary>
        public int Coins { get; internal set; }

        public BattleTeam(string name, List<BattleScoop> scoops)
        {
            Name = name;
            scoops.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            Scoops = scoops;
            foreach (var s in scoops) s.Team = this;
        }

        /// <summary>The scoop in a cone slot, or null.</summary>
        public BattleScoop AtSlot(int slot)
        {
            for (int i = 0; i < Scoops.Count; i++)
                if (Scoops[i].Slot == slot) return Scoops[i];
            return null;
        }
    }

    public class Judge
    {
        readonly int[] stacks = new int[Enum.GetValues(typeof(StatusType)).Length];

        public string Name { get; }
        public BattleSide Seat { get; internal set; }
        public float FrozenTime { get; internal set; }
        public bool IsFrozen => FrozenTime > 0f;
        public float RefreshedTime { get; internal set; }
        public bool IsRefreshed => RefreshedTime > 0f;

        public Judge(string name, BattleSide seat)
        {
            Name = name;
            Seat = seat;
        }

        public int Get(StatusType status) => stacks[(int)status];
        internal void Set(StatusType status, int value) => stacks[(int)status] = Math.Max(0, value);
        internal void Add(StatusType status, int amount) => Set(status, Get(status) + amount);

        /// <summary>TODO: da togliere, solo per test.</summary>
        public void AddStatus(StatusType status, int amount) => Add(status, amount);

        public bool IsSour => Get(StatusType.Astringency) > 0;

        /// <summary>Multiplier on lick liking: halved while sour, boosted while refreshed.</summary>
        public float LikingMultiplier(BattleConfig config) =>
            (IsSour ? config.astringencyMultiplier : 1f) * (IsRefreshed ? config.refreshedMultiplier : 1f);

        /// <summary>Multiplier on Voracity / Tastiness scoring: a sour judge has a cleansed palate and enjoys them more.</summary>
        public float StatusMultiplier(BattleConfig config) => IsSour ? config.sourStatusMultiplier : 1f;
    }
}
