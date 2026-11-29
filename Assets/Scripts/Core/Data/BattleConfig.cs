using UnityEngine;
using UnityEngine.Serialization;

namespace ScoopBattle.Core
{
    /// <summary>Tuning of the battle phase and of the run (wins to win, lives, targets).</summary>
    [CreateAssetMenu(menuName = "ScoopBattle/Battle Config", fileName = "BattleConfig")]
    public class BattleConfig : ScriptableObject
    {
        [Header("Run")]
        [Tooltip("Battles to win to complete the run. A loss costs a life; a draw costs nothing (the day still passes)")]
        [FormerlySerializedAs("maxDays")] [Min(1)] public int winsToWin = 10;
        [Min(1)] public int startingLives = 3;
        [Tooltip("Days the run tables (targets, shop odds, opponents) are tuned for: the balance lab and the rival forge " +
                 "cover this many. A run without draws lasts at most winsToWin + startingLives - 1 days")]
        [Min(1)] public int plannedDays = 14;
        [Tooltip("Liking needed to win the battle of each day. Later days reuse the last value")]
        public int[] dayTargets = { 40, 60, 85, 110, 140, 175, 215 };

        [Header("Timing")]
        [Tooltip("Fixed simulation step in seconds")]
        [Min(0.01f)] public float simulationStep = 0.05f;
        [Tooltip("Seconds between two status ticks (Voracity, Tastiness, Astringency)")]
        [Min(0.1f)] public float statusTickInterval = 1f;
        [Tooltip("Hidden safety limit: if nobody reaches the target by then, the higher bar wins")]
        [Min(10f)] public float safetyTimeLimit = 300f;

        [Header("Judge shift")]
        [Tooltip("The first time a bar reaches this fraction of the target, the judges swap seats")]
        [Range(0f, 1f)] public float halfwayShiftFraction = 0.5f;
        [Tooltip("Minimum seconds between two shifts")]
        [Min(0f)] public float shiftCooldown = 3f;

        [Header("Statuses")]
        [Tooltip("Status amounts are multiplied by the scoop level")]
        public bool statusesScaleWithLevel = true;
        [Tooltip("Freeze is multiplied by the level too. Off: a Lv3 freezer would freeze its own cone every lick, " +
                 "so Freeze keeps the base amount (its Like and effects still scale)")]
        public bool freezeScalesWithLevel = false;
        [Tooltip("Voracity lost after each tick")]
        [Min(0)] public int voracityDecay = 1;
        [Tooltip("Tastiness gained after each tick")]
        [Min(0)] public int tastinessGrowth = 1;
        [Tooltip("Freeze stacks that freeze the judge")]
        [Min(1)] public int freezeThreshold = 10;
        [Tooltip("Seconds the judge stays frozen")]
        [Min(0.1f)] public float freezeDuration = 2f;
        [Tooltip("Liking multiplier while the judge has Astringency")]
        [Range(0f, 1f)] public float astringencyMultiplier = 0.5f;
        [Tooltip("Astringency lost after each tick")]
        [Min(0)] public int astringencyDecay = 1;

        [Header("Status perks")]
        [Tooltip("Seconds a judge stays Refreshed after a freeze ends")]
        [Min(0f)] public float refreshedDuration = 3f;
        [Tooltip("Lick liking multiplier while Refreshed")]
        [Min(1f)] public float refreshedMultiplier = 2f;
        [Tooltip("Palate cleanser: Voracity and Tastiness multiplier while the judge is sour")]
        [Min(0f)] public float sourStatusMultiplier = 2f;

        [Header("Scoop effects")]
        [Tooltip("N of Like / Boost / Grow / Coin effects is multiplied by the scoop level")]
        public bool effectsScaleWithLevel = true;
        [Tooltip("Performance safeguard, not a gameplay limit: licks of one scoop in one simulation step " +
                 "(only reached by cooldowns shorter than simulationStep / this, e.g. -98% on a 2 s scoop)")]
        [Min(1)] public int maxLicksPerStep = 10;
        [Tooltip("Effects that trigger effects (Hurry -> On Lick -> ...) stop at this depth. Hurried licks never Hurry")]
        [Min(1)] public int maxEffectDepth = 4;

        public int TargetForDay(int day)
        {
            if (dayTargets == null || dayTargets.Length == 0) return 100;
            int index = Mathf.Clamp(day - 1, 0, dayTargets.Length - 1);
            return dayTargets[index];
        }
    }
}
