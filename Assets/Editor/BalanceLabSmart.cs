using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using ScoopBattle.Core;

namespace ScoopBattle.EditorTools
{
    /// <summary>
    /// The "expert" bot of the Balance Lab: a player who knows the rules. It buys by how much a purchase makes
    /// the best arrangement of its scoops stronger (cone positions included: Front, Above, Below... matter),
    /// plans Grow and Coin effects (they pay in the following battles), spends every coin and re-arranges
    /// the cone after each purchase. All fights are real <see cref="BattleSimulation"/> runs against the rivals of the day.
    /// </summary>
    public static partial class BalanceLab
    {
        /// <summary>A scoop of the lab: flavor, level, the Grow it carries and where it sits (cone slot, -1 = tub).</summary>
        internal sealed class Piece
        {
            public ScoopData Data;
            public int Level = 1;
            public int[] Growth = new int[ScoopEffects.StatCount];
            public int Slot = -1;
            public ScoopInstance Inst;   // the real scoop; null for an imagined purchase

            public Piece Clone() => new Piece { Data = Data, Level = Level, Growth = (int[])Growth.Clone(), Slot = Slot, Inst = Inst };
            public int Copies => BalanceLab.Copies(Level);
        }

        /// <summary>Worth of one coin in "fractions of the target" (a Lv1 scoop of 3 coins is worth about 0.12).</summary>
        const float CoinWorth = 0.035f;
        /// <summary>The battle after this one counts this much (Grow bonuses pay then).</summary>
        const float NextBattleWeight = 0.6f;
        const float MinGain = 0.002f;

        /// <summary>Everything one bot run needs to evaluate cones quickly (cache per run: single thread).</summary>
        internal sealed class Ctx
        {
            public readonly Dictionary<string, float> Cache = new Dictionary<string, float>();
            public int Fights;
        }

        static string Key(List<Piece> pieces, int day)
        {
            var sb = new StringBuilder(64);
            sb.Append(day).Append('|');
            foreach (var p in pieces.Where(p => p.Slot >= 0).OrderBy(p => p.Slot))
            {
                sb.Append(p.Slot).Append(p.Data.id).Append(p.Level);
                foreach (int g in p.Growth) if (g != 0) sb.Append(',').Append(g);
                sb.Append(';');
            }
            return sb.ToString();
        }

        internal static BattleTeam TeamOf(List<Piece> pieces, string name = "Player")
        {
            var cfg = Settings.shopConfig;
            var list = new List<BattleScoop>();
            foreach (var p in pieces)
                if (p.Slot >= 0)
                    list.Add(new BattleScoop(p.Data, p.Level, p.Slot, cfg.LikeAt(p.Data, p.Level), (int[])p.Growth.Clone()));
            return new BattleTeam(name, list);
        }

        static bool Grows(List<Piece> pieces) =>
            pieces.Any(p => p.Slot >= 0 && p.Data.effects != null && p.Data.effects.Any(e => e.action == EffectAction.Grow));

        /// <summary>
        /// Strength of the cone of these pieces against the rivals of the day: average margin (player - rival) / target,
        /// plus what the effects pay later (the next battle with the Grow earned in this one, Coin effects in margin units).
        /// </summary>
        internal static float Evaluate(List<Piece> pieces, int day, Ctx ctx, List<OpponentTeam> rivals = null, bool future = true)
        {
            string key = rivals == null ? Key(pieces, day) : null;
            if (key != null && ctx.Cache.TryGetValue(key, out float cached)) return cached;
            rivals = rivals ?? RivalsFor(day);
            if (rivals.Count == 0) return 0f;

            var s = Settings;
            int target = s.battleConfig.TargetForDay(day);
            bool grows = future && Grows(pieces);
            float sum = 0f;
            foreach (var rival in rivals)
            {
                var team = TeamOf(pieces);
                var opp = TeamBuilder.FromOpponent(rival, s.scoopDatabase, s.shopConfig);
                var sim = new BattleSimulation(team, opp, s.battleConfig, target);
                sim.RunToEnd();
                ctx.Fights++;
                float value = (team.Score - opp.Score) / target + (future ? team.Coins * CoinWorth : 0f);
                if (grows)
                {
                    // the Grow of this battle makes the next one (same rival) better
                    var next = pieces.Select(p => p.Clone()).ToList();
                    foreach (var scoop in team.Scoops)
                    {
                        var p = next.First(x => x.Slot == scoop.Slot);
                        for (int i = 0; i < ScoopEffects.StatCount; i++) p.Growth[i] += scoop.Grown((ScoopStat)i);
                    }
                    var team2 = TeamOf(next);
                    var opp2 = TeamBuilder.FromOpponent(rival, s.scoopDatabase, s.shopConfig);
                    var sim2 = new BattleSimulation(team2, opp2, s.battleConfig, target);
                    sim2.RunToEnd();
                    ctx.Fights++;
                    float value2 = (team2.Score - opp2.Score) / target + team2.Coins * CoinWorth;
                    value = (value + NextBattleWeight * value2) / (1f + NextBattleWeight);
                }
                sum += value;
            }
            float result = sum / rivals.Count;
            if (key != null) ctx.Cache[key] = result;
            return result;
        }

        /// <summary>
        /// Hill climbing over the arrangement: swaps between scoops, moves to a free cone slot and to the tub, until nothing
        /// improves. Changes the Slot of the pieces; returns the strength reached.
        /// </summary>
        internal static float Optimize(List<Piece> pieces, int day, Ctx ctx, int maxPasses = 4, List<OpponentTeam> rivals = null) =>
            Optimize(pieces, p => Evaluate(p, day, ctx, rivals), maxPasses);

        /// <summary>The same with any strength measure (higher is better), e.g. the speed of a cone for the Rival Forge.</summary>
        internal static float Optimize(List<Piece> pieces, Func<List<Piece>, float> evaluate, int maxPasses = 4)
        {
            int slots = Settings.shopConfig.coneSlots;
            // a legal start: at most one piece per slot; the strongest by cost fill the holes of the cone
            var seen = new HashSet<int>();
            foreach (var p in pieces)
                if (p.Slot >= 0 && (p.Slot >= slots || !seen.Add(p.Slot))) p.Slot = -1;
            foreach (var p in pieces.Where(p => p.Slot < 0).OrderByDescending(p => p.Data.cost * p.Copies))
            {
                for (int slot = 0; slot < slots; slot++)
                    if (seen.Add(slot)) { p.Slot = slot; break; }
            }

            float best = evaluate(pieces);
            for (int pass = 0; pass < maxPasses; pass++)
            {
                bool improved = false;
                // swaps
                for (int a = 0; a < pieces.Count; a++)
                    for (int b = a + 1; b < pieces.Count; b++)
                    {
                        if (pieces[a].Slot < 0 && pieces[b].Slot < 0) continue;
                        (pieces[a].Slot, pieces[b].Slot) = (pieces[b].Slot, pieces[a].Slot);
                        float v = evaluate(pieces);
                        if (v > best + 1e-4f) { best = v; improved = true; }
                        else (pieces[a].Slot, pieces[b].Slot) = (pieces[b].Slot, pieces[a].Slot);
                    }
                // to a free cone slot
                var used = new HashSet<int>(pieces.Where(p => p.Slot >= 0).Select(p => p.Slot));
                foreach (var p in pieces)
                    for (int slot = 0; slot < slots; slot++)
                    {
                        if (used.Contains(slot)) continue;
                        int old = p.Slot;
                        p.Slot = slot;
                        float v = evaluate(pieces);
                        if (v > best + 1e-4f)
                        {
                            best = v;
                            improved = true;
                            if (old >= 0) used.Remove(old);
                            used.Add(slot);
                        }
                        else p.Slot = old;
                        if (p.Slot == slot) break;
                    }
                // out of the cone (a scoop that only gets in the way)
                foreach (var p in pieces.Where(p => p.Slot >= 0).ToList())
                {
                    int old = p.Slot;
                    p.Slot = -1;
                    float v = evaluate(pieces);
                    if (v > best + 1e-4f) { best = v; improved = true; }
                    else p.Slot = old;
                }
                if (!improved) break;
            }
            return best;
        }

        // ---------- The shop ----------

        static List<Piece> PiecesOf(ShopService shop)
        {
            var list = new List<Piece>();
            void Add(ScoopInstance inst, int slot)
            {
                if (inst == null) return;
                var p = new Piece { Data = inst.Data, Level = inst.Level, Slot = slot, Inst = inst };
                for (int i = 0; i < ScoopEffects.StatCount; i++) p.Growth[i] = inst.Growth((ScoopStat)i);
                list.Add(p);
            }
            for (int i = 0; i < shop.State.Cone.Length; i++) Add(shop.State.Cone[i], i);
            foreach (var inst in shop.State.Bench) Add(inst, -1);
            return list;
        }

        /// <summary>The pieces after buying one more scoop of <paramref name="data"/> (fusions resolved, tub full: weakest out).</summary>
        static List<Piece> After(List<Piece> owned, ScoopData data, int capacity, int day, Ctx ctx) =>
            After(owned, data, capacity, p => Evaluate(p, day, ctx));

        internal static List<Piece> After(List<Piece> owned, ScoopData data, int capacity, Func<List<Piece>, float> evaluate)
        {
            var cfg = Settings.shopConfig;
            var list = owned.Select(p => p.Clone()).ToList();
            list.Add(new Piece { Data = data, Level = 1, Slot = -1 });
            for (int level = 1; level < cfg.MaxLevel; level++)
            {
                foreach (var d in list.Select(x => x.Data).Distinct().ToList())
                {
                    int need = cfg.FuseCountFor(level);
                    while (list.Count(x => x.Data == d && x.Level == level) >= need)
                    {
                        var group = list.Where(x => x.Data == d && x.Level == level).Take(need).ToList();
                        // the fused scoop takes the place and the best Grow of the copies (like ShopService)
                        var fused = new Piece { Data = d, Level = level + 1, Slot = group.Select(g => g.Slot).DefaultIfEmpty(-1).Max() };
                        for (int i = 0; i < ScoopEffects.StatCount; i++)
                            fused.Growth[i] = group.Select(g => g.Growth[i]).Aggregate((a, b) => (ScoopStat)i == ScoopStat.Cooldown ? Math.Min(a, b) : Math.Max(a, b));
                        foreach (var g in group) list.Remove(g);
                        list.Add(fused);
                    }
                }
            }
            if (list.Count > capacity)
            {
                var weakest = WeakestPiece(list, evaluate, list.Last());
                if (weakest != null) list.Remove(weakest);
            }
            return list;
        }

        /// <summary>The piece whose loss hurts the least (never the one in <paramref name="keep"/>).</summary>
        static Piece WeakestPiece(List<Piece> pieces, int day, Ctx ctx, Piece keep) =>
            WeakestPiece(pieces, p => Evaluate(p, day, ctx), keep);

        internal static Piece WeakestPiece(List<Piece> pieces, Func<List<Piece>, float> evaluate, Piece keep)
        {
            Piece weakest = null;
            float bestAfter = float.MinValue;
            foreach (var p in pieces)
            {
                if (p == keep || (keep != null && p.Data == keep.Data && p.Level == keep.Level)) continue;
                var rest = pieces.Where(x => x != p).Select(x => x.Clone()).ToList();
                float v = Optimize(rest, evaluate, 1);
                v -= 0.0001f * p.Data.cost * p.Copies;   // ties: the cheapest goes
                if (v > bestAfter) { bestAfter = v; weakest = p; }
            }
            return weakest;
        }

        /// <summary>A reader's placement: the arrangement that makes the cone score fastest alone (no rival knowledge).</summary>
        static void ArrangeBySpeed(ShopService shop)
        {
            var pieces = PiecesOf(shop);
            if (pieces.Count == 0) return;
            int day = shop.State.Day;
            var cache = new Dictionary<string, float>();
            Optimize(pieces, p => OpponentForge.Speed(p, day, cache), 4);
            Apply(shop, pieces);
        }

        static IEnumerable<SlotRef> TubSlots(ShopService shop)
        {
            for (int i = 0; i < shop.State.Bench.Length; i++) yield return SlotRef.Bench(i);
        }

        /// <summary>Plays the arrangement on the real cone: cone slots as planned, the rest in the tubs.</summary>
        static void Apply(ShopService shop, List<Piece> plan)
        {
            // scoops going out of the cone first (to a free tub), then every cone slot gets its scoop (a swap)
            foreach (var p in plan.Where(p => p.Slot < 0 && p.Inst != null))
            {
                var at = TeamSlots(shop).FirstOrDefault(s => shop.State.Get(s) == p.Inst);
                if (at.Zone != Zone.Cone) continue;
                foreach (var tub in TubSlots(shop))
                    if (shop.State.Get(tub) == null) { shop.Move(at, tub); break; }
            }
            foreach (var p in plan.Where(p => p.Slot >= 0 && p.Inst != null).OrderBy(p => p.Slot))
            {
                var at = TeamSlots(shop).First(s => shop.State.Get(s) == p.Inst);
                var to = SlotRef.Cone(p.Slot);
                if (at != to) shop.Move(at, to);
            }
        }

        /// <summary>One shopping day of the expert: buy what makes the cone stronger per coin, spend everything, arrange.</summary>
        static void PlaySmartShop(ShopService shop, Ctx ctx, System.Random rng, RunResult result = null)
        {
            var cfg = Settings.shopConfig;
            int day = shop.State.Day;
            int capacity = cfg.coneSlots + cfg.benchSlots;
            int rerolls = 0;
            var shownThisLook = new HashSet<ShopOffer>();

            var owned = PiecesOf(shop);
            float current = owned.Count == 0 ? -1f : Optimize(owned, day, ctx, 3);
            Apply(shop, owned);

            for (int guard = 0; guard < 60; guard++)
            {
                int bestIndex = -1;
                float bestRatio = 0f;
                for (int i = 0; i < shop.State.Shop.Length; i++)
                {
                    var offer = shop.State.Shop[i];
                    if (offer == null || !shop.CanAfford(offer.Data)) continue;
                    if (result != null && shownThisLook.Add(offer)) result.shown[offer.Data.id] = (result.shown.TryGetValue(offer.Data.id, out int sh) ? sh : 0) + 1;
                    var hypothetical = After(owned, offer.Data, capacity, day, ctx);
                    float v = Optimize(hypothetical, day, ctx, 2);
                    float gain = v - current + FusionPotential(hypothetical, offer.Data, v, p => Evaluate(p, day, ctx));
                    float ratio = gain / Math.Max(1, offer.Data.cost);
                    if (gain > MinGain && ratio > bestRatio) { bestRatio = ratio; bestIndex = i; }
                }

                if (bestIndex >= 0)
                {
                    string boughtId = shop.State.Shop[bestIndex].Data.id;
                    if (!BuySmart(shop, bestIndex, owned, day, ctx)) { bestIndex = -1; }
                    else if (result != null) result.bought[boughtId] = (result.bought.TryGetValue(boughtId, out int bt) ? bt : 0) + 1;
                }
                if (bestIndex >= 0)
                {
                    owned = PiecesOf(shop);
                    current = Optimize(owned, day, ctx, 3);
                    Apply(shop, owned);
                    continue;
                }

                // nothing worth buying: reroll while a scoop is still affordable afterwards
                int cheapest = Settings.scoopDatabase.scoops.Where(x => x != null).Min(x => x.cost);
                if (rerolls < 8 && shop.State.Coins >= cfg.rerollCost + cheapest)
                {
                    shop.Reroll();
                    rerolls++;
                    continue;
                }
                break;
            }
            Apply(shop, owned);
        }

        /// <summary>
        /// A player buys the second copy for the third: what the next fusion would add, weighted by how close it is.
        /// Zero when the flavor has no copies waiting (or the fusion just happened).
        /// </summary>
        internal static float FusionPotential(List<Piece> after, ScoopData data, float value, Func<List<Piece>, float> evaluate)
        {
            var cfg = Settings.shopConfig;
            Piece best = null;
            foreach (var p in after)
                if (p.Data == data && p.Level < cfg.MaxLevel && (best == null || p.Level > best.Level)) best = p;
            if (best == null) return 0f;
            int need = cfg.FuseCountFor(best.Level);
            var group = after.Where(x => x.Data == data && x.Level == best.Level).ToList();
            if (group.Count < 2 || group.Count >= need) return 0f;
            // imagine the fusion done: the copies become one scoop of the next level on the best of their slots
            var imagined = after.Where(x => !group.Contains(x)).Select(x => x.Clone()).ToList();
            imagined.Add(new Piece { Data = data, Level = best.Level + 1, Slot = group.Max(g => g.Slot) });
            float fused = Optimize(imagined, evaluate, 1);
            return 0.5f * Math.Max(0f, fused - value) * (group.Count / (float)need) * (group.Count / (float)need);
        }

        static bool BuySmart(ShopService shop, int index, List<Piece> owned, int day, Ctx ctx)
        {
            var data = shop.State.Shop[index].Data;
            if (!shop.TryFindAutoTarget(data, out var target))
            {
                // full: the weakest scoop goes (a copy of the bought flavor stays: it may fuse)
                var weakest = WeakestPiece(owned, day, ctx, new Piece { Data = data, Level = 1 });
                if (weakest?.Inst == null) return false;
                var at = TeamSlots(shop).First(s => shop.State.Get(s) == weakest.Inst);
                shop.Sell(at);
                if (!shop.TryFindAutoTarget(data, out target)) return false;
            }
            return shop.Buy(index, target) == ShopResult.Ok;
        }
    }
}
