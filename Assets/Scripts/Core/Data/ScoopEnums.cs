namespace ScoopBattle.Core
{
    /// <summary>Statuses that scoops apply to the judge.</summary>
    public enum StatusType
    {
        Voracity,    // gives points equal to its value each tick, then decreases by 1
        Tastiness,   // gives points equal to its value each tick, then grows
        Freeze,      // at threshold the judge freezes (scoop cooldowns pause)
        Astringency, // the judge gives only half of the received liking
        Shift        // not stacked: every <amount> licks of this scoop the two judges swap seats
    }

    public enum ScoopFamily
    {
        Cream,
        Chocolate,
        Sorbet,
        Citrus
    }

    [System.Serializable]
    public struct StatusApplication
    {
        public StatusType status;
        public int amount;
    }
}
