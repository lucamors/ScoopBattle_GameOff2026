using ScoopBattle.Core;

namespace ScoopBattle.Online
{
    /// <summary>Serves the opponent prefetched from Supabase at day start; falls back to the local
    /// database when offline, when the request is still in flight, or when the pool is empty.</summary>
    public class OnlineOpponentSource : IOpponentSource
    {
        readonly SupabaseClient client;
        readonly IOpponentSource fallback;

        OpponentTeam prefetched;
        int prefetchedDay;
        int requestId;

        public OnlineOpponentSource(SupabaseClient client, IOpponentSource fallback)
        {
            this.client = client;
            this.fallback = fallback;
        }

        public void Prefetch(int day, int wins)
        {
            prefetched = null;
            int id = ++requestId;
            client.FetchOpponent(day, wins, team =>
            {
                if (id != requestId || team == null || team.scoops == null || team.scoops.Count == 0) return;
                prefetched = team;
                prefetchedDay = day;
            });
        }

        public OpponentTeam GetOpponent(int day, System.Random rng)
        {
            if (prefetched != null && prefetchedDay == day)
            {
                OpponentTeam team = prefetched;
                prefetched = null;   // NOTE: one battle per prefetch; later calls (practice team) use the fallback.
                return team;
            }
            return fallback?.GetOpponent(day, rng);
        }
    }
}
