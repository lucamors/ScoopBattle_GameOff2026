using System;
using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    /// <summary>NOTE: One scoop of a saved team. Plain data (flavor id, not an asset) so it can come from a backend.</summary>
    [Serializable]
    public class OpponentScoop
    {
        [Tooltip("ScoopData.id of the flavor")]
        public string flavorId;
        [Range(1, 3)] public int level = 1;
        [Tooltip("Cone slot: 0-2 bottom row (left to right), 3-4 middle, 5 top")]
        [Range(0, 5)] public int slot;
        [Tooltip("Permanent like bonus carried by the scoop (Grow Like, ScoopInstance.LikeBonus)")]
        [Min(0)] public int likeBonus;
        [Tooltip("Permanent Grow bonuses of the other stats (cooldown in percent, negative = faster)")]
        public int cooldownBonus;
        public int voracityBonus;
        public int tastinessBonus;
        public int freezeBonus;
        public int astringencyBonus;

        public int GetGrowth(ScoopStat stat)
        {
            switch (stat)
            {
                case ScoopStat.Like: return likeBonus;
                case ScoopStat.Cooldown: return cooldownBonus;
                case ScoopStat.Voracity: return voracityBonus;
                case ScoopStat.Tastiness: return tastinessBonus;
                case ScoopStat.Freeze: return freezeBonus;
                case ScoopStat.Astringency: return astringencyBonus;
                default: return 0;
            }
        }

        public void SetGrowth(ScoopStat stat, int value)
        {
            switch (stat)
            {
                case ScoopStat.Like: likeBonus = value; break;
                case ScoopStat.Cooldown: cooldownBonus = value; break;
                case ScoopStat.Voracity: voracityBonus = value; break;
                case ScoopStat.Tastiness: tastinessBonus = value; break;
                case ScoopStat.Freeze: freezeBonus = value; break;
                case ScoopStat.Astringency: astringencyBonus = value; break;
            }
        }
    }

    [Serializable]
    public class OpponentTeam
    {
        public string name = "Opponent";
        [Tooltip("Day this team is meant for")]
        [Min(1)] public int day = 1;
        public List<OpponentScoop> scoops = new List<OpponentScoop>();
    }

    public interface IOpponentSource
    {
        OpponentTeam GetOpponent(int day, System.Random rng);
    }

    [CreateAssetMenu(menuName = "ScoopBattle/Opponent Database", fileName = "OpponentDatabase")]
    public class OpponentDatabase : ScriptableObject, IOpponentSource
    {
        public List<OpponentTeam> teams = new List<OpponentTeam>();

        public OpponentTeam GetOpponent(int day, System.Random rng)
        {
            if (teams.Count == 0) return null;

            int bestDay = int.MinValue;
            foreach (var t in teams)
                if (t.day <= day && t.day > bestDay) bestDay = t.day;

            var candidates = new List<OpponentTeam>();
            foreach (var t in teams)
                if (bestDay == int.MinValue || t.day == bestDay) candidates.Add(t);

            return candidates[rng.Next(candidates.Count)];
        }
    }
}
