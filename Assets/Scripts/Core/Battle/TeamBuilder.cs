using System.Collections.Generic;

namespace ScoopBattle.Core
{
    /// <summary>Converts the run cone to a battle team and to an online snapshot, and a snapshot to a battle team.</summary>
    /// <example>
    /// <code>
    /// BattleTeam player = TeamBuilder.FromRun(shop.State, "You");
    /// BattleTeam rival = TeamBuilder.FromOpponent(snapshot, scoopDatabase, shopConfig);
    /// OpponentTeam upload = TeamBuilder.ToSnapshot(shop.State, playerName);
    /// </code>
    /// </example>
    public static class TeamBuilder
    {
        public static BattleTeam FromRun(RunState state, string name)
        {
            var scoops = new List<BattleScoop>();
            for (int i = 0; i < state.Cone.Length; i++)
            {
                ScoopInstance s = state.Cone[i];
                if (s != null) scoops.Add(new BattleScoop(s.Data, s.Level, i, s.BaseLike, GrowthOf(s)));
            }
            return new BattleTeam(name, scoops);
        }

        public static BattleTeam FromOpponent(OpponentTeam team, ScoopDatabase database, ShopConfig levels = null)
        {
            var scoops = new List<BattleScoop>();
            var usedSlots = new HashSet<int>();
            if (team != null)
            {
                foreach (var s in team.scoops)
                {
                    ScoopData data = database.FindById(s.flavorId);
                    if (data == null || !usedSlots.Add(s.slot)) continue;
                    var growth = new int[ScoopEffects.StatCount];
                    for (int i = 0; i < growth.Length; i++) growth[i] = s.GetGrowth((ScoopStat)i);
                    scoops.Add(new BattleScoop(data, s.level, s.slot, levels != null ? levels.LikeAt(data, s.level) : (int?)null, growth));
                }
            }
            return new BattleTeam(team != null ? team.name : "Opponent", scoops);
        }

        public static OpponentTeam ToSnapshot(RunState state, string name)
        {
            var team = new OpponentTeam { name = name, day = state.Day };
            for (int i = 0; i < state.Cone.Length; i++)
            {
                ScoopInstance s = state.Cone[i];
                if (s == null) continue;
                var scoop = new OpponentScoop { flavorId = s.Data.id, level = s.Level, slot = i };
                for (int g = 0; g < ScoopEffects.StatCount; g++) scoop.SetGrowth((ScoopStat)g, s.Growth((ScoopStat)g));
                team.scoops.Add(scoop);
            }
            return team;
        }

        static int[] GrowthOf(ScoopInstance s)
        {
            var growth = new int[ScoopEffects.StatCount];
            for (int i = 0; i < growth.Length; i++) growth[i] = s.Growth((ScoopStat)i);
            return growth;
        }
    }
}
