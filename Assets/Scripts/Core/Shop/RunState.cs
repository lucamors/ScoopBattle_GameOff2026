using System.Collections.Generic;

namespace ScoopBattle.Core
{
    public class ShopOffer
    {
        public ScoopData Data;
        public bool Frozen;

        public ShopOffer(ScoopData data)
        {
            Data = data;
        }
    }

    public class RunState
    {
        public int Day { get; internal set; }
        public int Coins { get; internal set; }
        /// <summary>Days won so far (see ShopService.RecordWin).</summary>
        public int Wins { get; internal set; }
        /// <summary>Coins from Coin effects, paid at the start of the next day.</summary>
        public int PendingCoins { get; internal set; }
        /// <summary>Coin effect coins paid at the start of the current day (for the shop message).</summary>
        public int BonusCoinsToday { get; internal set; }
        public ScoopInstance[] Cone { get; }
        public ScoopInstance[] Bench { get; }
        public ShopOffer[] Shop { get; }

        public RunState(ShopConfig config)
        {
            Cone = new ScoopInstance[config.coneSlots];
            Bench = new ScoopInstance[config.benchSlots];
            Shop = new ShopOffer[config.shopSlots];
        }

        public bool IsValid(SlotRef slot)
        {
            switch (slot.Zone)
            {
                case Zone.Cone:
                    return slot.Index >= 0 && slot.Index < Cone.Length;
                case Zone.Bench:
                    return slot.Index >= 0 && slot.Index < Bench.Length;
                case Zone.Shop:
                    return slot.Index >= 0 && slot.Index < Shop.Length;
                default:
                    return false;
            }
        }

        public ScoopInstance Get(SlotRef slot)
        {
            if (!IsValid(slot))
                return null;

            switch (slot.Zone)
            {
                case Zone.Cone:
                    return Cone[slot.Index];
                case Zone.Bench:
                    return Bench[slot.Index];
                default:
                    return null;
            }
        }

        internal void Set(SlotRef slot, ScoopInstance value)
        {
            if (slot.Zone == Zone.Cone)
                Cone[slot.Index] = value;
            else if (slot.Zone == Zone.Bench)
                Bench[slot.Index] = value;
        }

        public List<ScoopInstance> GetIceCream()
        {
            var iceCream = new List<ScoopInstance>();
            foreach (var s in Cone)
                if (s != null) iceCream.Add(s);
            return iceCream;
        }
    }
}
