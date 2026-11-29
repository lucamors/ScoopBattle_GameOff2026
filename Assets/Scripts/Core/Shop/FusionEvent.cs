using System.Collections.Generic;

namespace ScoopBattle.Core
{
    /// <summary>
    /// One fusion resolved by <see cref="ShopService"/>: which copies were merged and where the result landed.
    /// A purchase can chain several fusions (e.g. Lv1 to Lv2, then Lv2 to Lv3): one event each, in order.
    /// </summary>
    /// <example>
    /// <code>
    /// service.Fused += e => Debug.Log($"{e.Result.Data.displayName} Lv{e.Result.Level} at {e.Target}, from {e.Consumed.Count} copies");
    /// </code>
    /// </example>
    public sealed class FusionEvent
    {
        /// <summary>The new scoop (one level higher), already placed in <see cref="Target"/>.</summary>
        public ScoopInstance Result { get; }
        public SlotRef Target { get; }
        /// <summary>Team slots whose copies were merged (Target included). Emptied, except Target.</summary>
        public IReadOnlyList<SlotRef> Consumed { get; }
        /// <summary>
        /// The copy just bought took part without being placed (dropped on a copy, or bought with the team full).
        /// It comes from <see cref="BoughtFrom"/>.
        /// </summary>
        public bool IncludesBoughtCopy { get; }
        public SlotRef BoughtFrom { get; }

        public FusionEvent(ScoopInstance result, SlotRef target, IReadOnlyList<SlotRef> consumed,
                           bool includesBoughtCopy, SlotRef boughtFrom)
        {
            Result = result;
            Target = target;
            Consumed = consumed;
            IncludesBoughtCopy = includesBoughtCopy;
            BoughtFrom = boughtFrom;
        }
    }
}
