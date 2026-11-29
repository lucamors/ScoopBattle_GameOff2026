using System;
using System.Collections.Generic;

namespace ScoopBattle.Core
{
    public enum ShopResult
    {
        Ok,
        NotEnoughCoins,
        InvalidSlot,
        Empty,
        Occupied,
        MaxLevel
    }

    public class ShopService
    {
        readonly ShopConfig config;
        readonly ScoopDatabase database;
        readonly Random rng;

        public RunState State { get; }

        public event Action Changed;
        /// <summary>A fusion happened (raised before <see cref="Changed"/>; chained fusions raise it once each).</summary>
        public event Action<FusionEvent> Fused;

        public ShopService(ShopConfig config, ScoopDatabase database, int seed)
        {
            this.config = config;
            this.database = database;
            rng = new Random(seed);
            State = new RunState(config);
        }

        // ---------- Day flow ----------

        public void StartDay()
        {
            State.Day++;
            State.BonusCoinsToday = State.PendingCoins;
            State.Coins += config.CoinsForDay(State.Day) + State.PendingCoins;   // unspent coins carry over
            State.PendingCoins = 0;
            RestockUnfrozen();
            Changed?.Invoke();
        }

        /// <summary>Coins the next day starts with (unspent coins + day table + Coin effects earned so far).</summary>
        public int CoinsTomorrow => State.Coins + config.CoinsForDay(State.Day + 1) + State.PendingCoins;

        /// <summary>
        /// After the battle: the Coin effects of the player's team are paid tomorrow, and the Grow bonuses it gained
        /// go to the cone scoops it was built from (TeamBuilder.FromRun, same slot and flavor).
        /// </summary>
        /// <example><code>shop.ApplyBattleRewards(sim.Player);   // before StartDay of the next day</code></example>
        public void ApplyBattleRewards(BattleTeam team)
        {
            if (team == null) return;
            State.PendingCoins += team.Coins;
            foreach (var scoop in team.Scoops)
            {
                if (scoop.Slot < 0 || scoop.Slot >= State.Cone.Length) continue;
                ScoopInstance owned = State.Cone[scoop.Slot];
                if (owned == null || owned.Data != scoop.Data) continue;   // e.g. a practice team
                for (int i = 0; i < ScoopEffects.StatCount; i++) owned.AddGrowth((ScoopStat)i, scoop.Grown((ScoopStat)i));
            }
            Changed?.Invoke();
        }

        /// <summary>Call when the day's battle is won.</summary>
        public void RecordWin()
        {
            State.Wins++;
            Changed?.Invoke();
        }

        /// <summary>
        /// Tutorial: replaces the offers of the first cases (null entries keep the current offer), frozen or not.
        /// </summary>
        public void SetOffers(IList<ScoopData> offers)
        {
            for (int i = 0; i < State.Shop.Length && i < offers.Count; i++)
                if (offers[i] != null) State.Shop[i] = new ShopOffer(offers[i]);
            Changed?.Invoke();
        }

        /// <summary>Tutorial: coins given for free (never lets the guided run get stuck without money).</summary>
        public void GrantCoins(int amount)
        {
            State.Coins += amount;
            Changed?.Invoke();
        }

        public ShopResult Reroll()
        {
            if (State.Coins < config.rerollCost) return ShopResult.NotEnoughCoins;
            State.Coins -= config.rerollCost;
            RestockUnfrozen();
            Changed?.Invoke();
            return ShopResult.Ok;
        }

        public ShopResult ToggleFreeze(int shopIndex)
        {
            if (!State.IsValid(SlotRef.Shop(shopIndex))) return ShopResult.InvalidSlot;
            ShopOffer offer = State.Shop[shopIndex];
            if (offer == null) return ShopResult.Empty;
            offer.Frozen = !offer.Frozen;
            Changed?.Invoke();
            return ShopResult.Ok;
        }

        // ---------- Buying ----------

        public bool CanAfford(ScoopData data) => data != null && State.Coins >= data.cost;

        /// <summary>What Buy would return, without changing anything.</summary>
        public ShopResult CanBuy(int shopIndex, SlotRef target)
        {
            if (!State.IsValid(SlotRef.Shop(shopIndex)) || !target.IsTeamSlot || !State.IsValid(target))
                return ShopResult.InvalidSlot;
            ShopOffer offer = State.Shop[shopIndex];
            if (offer == null) return ShopResult.Empty;
            if (!CanAfford(offer.Data)) return ShopResult.NotEnoughCoins;

            if (State.Get(target) == null) return ShopResult.Ok;
            bool fusionCompleted = CompletesFusion(offer.Data);

            return fusionCompleted ? ShopResult.Ok : ShopResult.Occupied;
        }

        public ShopResult Buy(int shopIndex, SlotRef target)
        {
            ShopResult check = CanBuy(shopIndex, target);
            if (check != ShopResult.Ok) return check;

            ShopOffer offer = State.Shop[shopIndex];
            var bought = new ScoopInstance(offer.Data) { Levels = config };
            bool placed = State.Get(target) == null;
            if (placed) State.Set(target, bought);

            State.Coins -= offer.Data.cost;
            State.Shop[shopIndex] = null;
            ResolveFusions(offer.Data, placed ? null : bought, SlotRef.Shop(shopIndex));
            Changed?.Invoke();
            return ShopResult.Ok;
        }

        public bool TryFindAutoTarget(ScoopData data, out SlotRef slot)
        {
            foreach (var s in AllTeamSlots())
                if (State.Get(s) == null) { slot = s; return true; }

            if (CompletesFusion(data))
            {
                slot = FindCopies(data, 1)[0];
                return true;
            }
            slot = default;
            return false;
        }

        // ---------- Team management ----------

        /// <summary>What Move would return, without changing anything.</summary>
        public ShopResult CanMove(SlotRef from, SlotRef to)
        {
            if (!from.IsTeamSlot || !to.IsTeamSlot || !State.IsValid(from) || !State.IsValid(to) || from == to)
                return ShopResult.InvalidSlot;
            return State.Get(from) == null ? ShopResult.Empty : ShopResult.Ok;
        }

        public ShopResult Move(SlotRef from, SlotRef to)
        {
            ShopResult check = CanMove(from, to);
            if (check != ShopResult.Ok) return check;

            ScoopInstance src = State.Get(from);
            ScoopInstance dst = State.Get(to);

            if (dst == null)
            {
                State.Set(to, src);
                State.Set(from, null);
            }
            else
            {
                State.Set(to, src);
                State.Set(from, dst);
            }

            Changed?.Invoke();
            return ShopResult.Ok;
        }

        public int SellValue(ScoopInstance scoop) => config.sellValuePerLevel * scoop.Level;

        public ShopResult Sell(SlotRef slot)
        {
            if (!slot.IsTeamSlot || !State.IsValid(slot)) return ShopResult.InvalidSlot;
            ScoopInstance scoop = State.Get(slot);
            if (scoop == null) return ShopResult.Empty;
            State.Coins += SellValue(scoop);
            State.Set(slot, null);
            Changed?.Invoke();
            return ShopResult.Ok;
        }

        // ---------- Internals ----------

        void RestockUnfrozen()
        {
            float[] odds = config.TierOddsForDay(State.Day);
            for (int i = 0; i < State.Shop.Length; i++)
            {
                ShopOffer current = State.Shop[i];
                if (current != null && current.Frozen) continue;
                ScoopData data = RollFlavor(odds);
                State.Shop[i] = data == null ? null : new ShopOffer(data);
            }
        }

        ScoopData RollFlavor(float[] odds)
        {
            var pools = new List<ScoopData>[odds.Length];
            float total = 0f;
            for (int t = 0; t < odds.Length; t++)
            {
                pools[t] = database.GetTier(t + 1);
                if (pools[t].Count > 0) total += odds[t];
            }
            if (total <= 0f)
            {
                var any = database.GetPool(int.MaxValue);
                return any.Count == 0 ? null : any[rng.Next(any.Count)];
            }

            double roll = rng.NextDouble() * total;
            int last = -1;
            for (int t = 0; t < odds.Length; t++)
            {
                if (pools[t].Count == 0 || odds[t] <= 0f) continue;
                last = t;
                if (roll < odds[t]) return pools[t][rng.Next(pools[t].Count)];
                roll -= odds[t];
            }
            return pools[last][rng.Next(pools[last].Count)];   // rounding leftovers
        }

        // ---------- Odds (what the shop shows to the player) ----------

        /// <summary>
        /// Chance (0-1) that one shop case rolls each tier on <paramref name="day"/> (index 0 = tier 1),
        /// exactly as restocks roll them: tiers without any flavor are skipped and the others renormalized.
        /// </summary>
        /// <example>
        /// <code>
        /// var odds = new float[config.TierCount];
        /// shop.GetTierOdds(shop.State.Day, odds);   // e.g. { 0.75, 0.22, 0.03 }
        /// </code>
        /// </example>
        public void GetTierOdds(int day, float[] into)
        {
            float[] weights = config.TierOddsForDay(day);
            float total = 0f;
            for (int t = 0; t < into.Length; t++)
            {
                into[t] = t < weights.Length && database.GetTier(t + 1).Count > 0 ? weights[t] : 0f;
                total += into[t];
            }
            if (total > 0f)
            {
                for (int t = 0; t < into.Length; t++) into[t] /= total;
                return;
            }
            // no weighted tier has flavors: RollFlavor picks any flavor, so each tier weighs its flavor count
            int all = database.GetPool(int.MaxValue).Count;
            for (int t = 0; t < into.Length; t++)
                into[t] = all > 0 ? database.GetTier(t + 1).Count / (float)all : 0f;
        }

        /// <summary>
        /// First day, from <paramref name="fromDay"/> on, when the shop can roll <paramref name="tier"/>; -1 if never.
        /// </summary>
        /// <example>
        /// <code>
        /// int day = shop.FirstDayWithTier(3, shop.State.Day);   // e.g. 4: "Legendary from day 4"
        /// </code>
        /// </example>
        public int FirstDayWithTier(int tier, int fromDay)
        {
            var odds = new float[config.TierCount];
            if (tier < 1 || tier > odds.Length) return -1;
            // rows past the last one repeat it: one day past the table is enough
            int lastDay = Math.Max(fromDay, config.dayOdds != null ? config.dayOdds.Count : 0);
            for (int day = Math.Max(1, fromDay); day <= lastDay; day++)
            {
                GetTierOdds(day, odds);
                if (odds[tier - 1] > 0f) return day;
            }
            return -1;
        }

        public int CountOwned(ScoopData data, int level) => FindCopies(data, level).Count;

        public bool CompletesFusion(ScoopData data) =>
            config.MaxLevel > 1 && CountOwned(data, 1) + 1 >= config.FuseCountFor(1);

        List<SlotRef> FindCopies(ScoopData data, int level)
        {
            var copies = new List<SlotRef>();
            foreach (var s in AllTeamSlots())
            {
                ScoopInstance inst = State.Get(s);
                if (inst != null && inst.Data == data && inst.Level == level) copies.Add(s);
            }
            return copies;
        }


        void ResolveFusions(ScoopData data, ScoopInstance unplaced, SlotRef boughtFrom)
        {
            for (int level = 1; level < config.MaxLevel; level++)
            {
                List<SlotRef> copies = FindCopies(data, level);
                int needed = config.FuseCountFor(level) - (unplaced != null ? 1 : 0);
                if (copies.Count < needed) break;

                bool includesBought = unplaced != null;
                var fused = new ScoopInstance(data) { Level = level + 1, Levels = config };
                fused.KeepBestGrowth(unplaced);
                var consumed = new List<SlotRef>(needed);
                for (int i = 0; i < needed; i++)
                {
                    fused.KeepBestGrowth(State.Get(copies[i]));
                    State.Set(copies[i], null);
                    consumed.Add(copies[i]);
                }
                unplaced = null;

                State.Set(copies[0], fused);
                Fused?.Invoke(new FusionEvent(fused, copies[0], consumed, includesBought, boughtFrom));
            }
        }

        IEnumerable<SlotRef> AllTeamSlots()
        {
            for (int i = 0; i < State.Cone.Length; i++) yield return SlotRef.Cone(i);
            for (int i = 0; i < State.Bench.Length; i++) yield return SlotRef.Bench(i);
        }
    }
}
