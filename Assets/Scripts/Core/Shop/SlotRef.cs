using System;

namespace ScoopBattle.Core
{
    public enum Zone
    {
        Shop,
        Cone,
        Bench
    }

    public readonly struct SlotRef : IEquatable<SlotRef>
    {
        public readonly Zone Zone;
        public readonly int Index;

        public SlotRef(Zone zone, int index)
        {
            Zone = zone;
            Index = index;
        }

        public static SlotRef Shop(int i) => new SlotRef(Zone.Shop, i);
        public static SlotRef Cone(int i) => new SlotRef(Zone.Cone, i);
        public static SlotRef Bench(int i) => new SlotRef(Zone.Bench, i);

        public bool IsTeamSlot => Zone == Zone.Cone || Zone == Zone.Bench;

        public bool Equals(SlotRef other) => Zone == other.Zone && Index == other.Index;
        public override bool Equals(object obj) => obj is SlotRef other && Equals(other);
        public override int GetHashCode() => ((int)Zone * 397) ^ Index;
        public static bool operator ==(SlotRef a, SlotRef b) => a.Equals(b);
        public static bool operator !=(SlotRef a, SlotRef b) => !a.Equals(b);
        public override string ToString() => $"{Zone}[{Index}]";
    }
}
