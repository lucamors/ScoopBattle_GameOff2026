using System;
using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    [CreateAssetMenu(menuName = "ScoopBattle/Shop Config", fileName = "ShopConfig")]
    public class ShopConfig : ScriptableObject
    {
        [Header("Economy")]
        [Tooltip("Coins of each day when Day Coins is empty")]
        public int coinsPerDay = 10;
        [Tooltip("Coins at the start of each day (index 0 = day 1). Later days reuse the last value. " +
                 "Unspent coins carry over to the next day; Coin effects add to the next day")]
        public int[] dayCoins = { 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23 };
        public int rerollCost = 1;
        [Tooltip("Coins gained when selling = value x level")]
        public int sellValuePerLevel = 1;

        [Header("Slots")]
        public int shopSlots = 4;
        public int coneSlots = 6;
        public int benchSlots = 4;

        [Header("Fusion")]
        [Tooltip("Identical scoops (same flavor and level) that fuse into one scoop of the next level. " +
                 "Index 0 = level 1 to 2, index 1 = level 2 to 3... The max level is the length + 1")]
        public int[] fuseCounts = { 3, 2 };
        [Tooltip("Like of a scoop = flavor like x this multiplier (index 0 = level 1), rounded")]
        public float[] levelLikeMultipliers = { 1f, 2.5f, 5f };

        [Serializable]
        public class DayOdds
        {
            [Tooltip("Chance of each tier on this day. Row will be normalized so arbitrary scale here")]
            public float[] tierWeights = { 100f, 0f, 0f };

            public DayOdds(params float[] weights) { tierWeights = weights; }
        }

        [Header("Shop odds")]
        [Tooltip("Display name of each tier (index 0 = tier 1)")]
        public string[] tierNames = { "Common", "Rare", "Legendary" };
        [Tooltip("One row per day (row 0 = day 1); later days reuse the last row. Each shop offer rolls a tier with " +
                 "these odds, then a random flavor of that tier. Tiers with no flavor are skipped")]
        public List<DayOdds> dayOdds = new List<DayOdds>
        {
            new DayOdds(100f, 0f, 0f),
            new DayOdds(100f, 0f, 0f),
            new DayOdds(90f, 10f, 0f),
            new DayOdds(75f, 22f, 3f),
            new DayOdds(55f, 33f, 12f),
            new DayOdds(40f, 38f, 22f),
            new DayOdds(30f, 38f, 32f),
        };

        /// <summary>Coins the shop gives at the start of a day (without Coin effects).</summary>
        /// <example><code>int coins = shopConfig.CoinsForDay(3);   // 12 with the default table</code></example>
        public int CoinsForDay(int day)
        {
            if (dayCoins == null || dayCoins.Length == 0) return coinsPerDay;
            return dayCoins[Mathf.Clamp(day - 1, 0, dayCoins.Length - 1)];
        }

        public int MaxLevel => (fuseCounts != null ? fuseCounts.Length : 0) + 1;

        /// <summary>Scoops of this level needed to fuse into the next one (0 at max level).</summary>
        public int FuseCountFor(int level) =>
            level >= 1 && level < MaxLevel ? Mathf.Max(1, fuseCounts[level - 1]) : 0;

        public int LikeAt(ScoopData data, int level)
        {
            if (levelLikeMultipliers == null || levelLikeMultipliers.Length == 0) return data.like * level;
            float multiplier = levelLikeMultipliers[Mathf.Clamp(level, 1, levelLikeMultipliers.Length) - 1];
            return Mathf.FloorToInt(data.like * multiplier + 0.5f);
        }

        public int TierCount => tierNames != null && tierNames.Length > 0 ? tierNames.Length : 3;

        public string TierName(int tier) =>
            tierNames != null && tier >= 1 && tier <= tierNames.Length ? tierNames[tier - 1] : "Tier " + tier;

        public float[] TierOddsForDay(int day)
        {
            var odds = new float[TierCount];
            if (dayOdds == null || dayOdds.Count == 0) { odds[0] = 1f; return odds; }
            var row = dayOdds[Mathf.Clamp(day - 1, 0, dayOdds.Count - 1)].tierWeights;
            float total = 0f;
            for (int i = 0; i < odds.Length; i++)
            {
                odds[i] = row != null && i < row.Length ? Mathf.Max(0f, row[i]) : 0f;
                total += odds[i];
            }
            if (total <= 0f) { odds[0] = 1f; return odds; }
            for (int i = 0; i < odds.Length; i++) odds[i] /= total;
            return odds;
        }
    }
}
