using System;

namespace ScoopBattle.Core
{
    /// <summary>A scoop owned by the player (cone or bench), with its level and its permanent Grow bonuses.</summary>
    /// <example>
    /// <code>
    /// scoop.AddGrowth(ScoopStat.Cooldown, -5);   // licks 5% faster for the rest of the run
    /// int like = scoop.Like;                     // level Like + Grow Like
    /// float cd = scoop.Cooldown;                 // with the Grow Cooldown bonus
    /// </code>
    /// </example>
    public class ScoopInstance
    {
        readonly int[] growth = new int[ScoopEffects.StatCount];

        public ScoopData Data { get; }
        public int Level { get; internal set; } = 1;

        internal ShopConfig Levels { get; set; }

        public ScoopInstance(ScoopData data)
        {
            Data = data;
        }

        /// <summary>Permanent bonus to a stat, from Grow effects (Cooldown in percent).</summary>
        public int Growth(ScoopStat stat) => growth[(int)stat];

        public void AddGrowth(ScoopStat stat, int amount) => growth[(int)stat] += amount;

        public void SetGrowth(ScoopStat stat, int value) => growth[(int)stat] = value;

        public bool HasGrowth
        {
            get
            {
                foreach (int g in growth) if (g != 0) return true;
                return false;
            }
        }

        /// <summary>The Grow Like bonus (saved as likeBonus in the online snapshots).</summary>
        public int LikeBonus
        {
            get => growth[(int)ScoopStat.Like];
            set => growth[(int)ScoopStat.Like] = value;
        }

        public int BaseLike => Levels != null ? Levels.LikeAt(Data, Level) : Data.like * Level;

        public int Like => Math.Max(0, BaseLike + LikeBonus);

        public float Cooldown => ScoopEffects.Cooldown(Data.cooldown, Growth(ScoopStat.Cooldown));

        /// <summary>Fusion: the fused scoop keeps the best Grow bonus of each stat among the copies.</summary>
        internal void KeepBestGrowth(ScoopInstance other)
        {
            if (other == null) return;
            for (int i = 0; i < growth.Length; i++)
                growth[i] = ScoopEffects.Best((ScoopStat)i, growth[i], other.growth[i]);
        }

        public override string ToString() => $"{Data.displayName} Lv{Level}";
    }
}
