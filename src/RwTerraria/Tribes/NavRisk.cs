using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 运行时的险：怪的威胁、虫草剂量和被缠住的代价，不写进图
    internal sealed class NavThreat
    {
        internal const int Every = 10;
        internal readonly Peril Peril;
        private readonly Dictionary<string, Peril.Trip> trips;

        private NavThreat(Peril peril, Dictionary<string, Peril.Trip> trips) { Peril = peril; this.trips = trips; }

        internal static NavThreat Of(Player p, NavGraph g, NavThreat last)
        {
            if (p.room == null || g == null) return null;
            Peril peril = Peril.Of(p, g, last?.Peril);
            if (peril == null || peril.Count == 0) return null;
            var (trips, _) = CatRoute.TripsFrom(p);
            if (last != null && last.Peril == peril && peril.Flights == 0 && last.trips == trips) return last;
            return new NavThreat(peril, trips);
        }

        internal static IntVector2 TileOf(Vector2 v) => NavPhys.T(v);

        internal static float After(NavThreat t, NavGraph g, string node, long at, float[] had) => t == null || node == null ? 0f : NavWorms.Rate(t.Peril.Sum(t.Peril.Wait(Peril.Head(g, node), at, NavWalker.Pause, had))) - NavWorms.Rate(t.Peril.Sum(had));

        internal static (float risk, float[] caught) Cost(NavThreat t, NavEdge e, long at, float[] had)
        {
            if (t == null) return (0f, null);
            float[] now = t.Peril.Edge(e, at, had);
            return (NavWorms.Rate(t.Peril.Sum(now)) - NavWorms.Rate(t.Peril.Sum(had)), now);
        }

        internal const float PupRise = 12f;

        internal static int Cell(Vector2 v) { IntVector2 t = TileOf(v); return (t.x & 0xFFFF) | (t.y << 16); }

        internal static int[] Runs(Vector2[] head)
        {
            int n = 0;
            for (int i = 0; i < head.Length; i++) if (i == 0 || Cell(head[i]) != Cell(head[i - 1])) n++;
            var r = new int[2 * n]; int at = -2;
            foreach (Vector2 v in head)
            {
                int k = Cell(v);
                if (at < 0 || r[at] != k) { at += 2; r[at] = k; }
                r[at + 1]++;
            }
            return r;
        }


        internal bool Near(IntVector2 c, long now) => Peril.Soonest(c, now) < Peril.Within;

        internal float Area(IntVector2 c, long now)
        {
            float sum = 0f;
            for (int i = 0; i < 9; i++) sum += Peril.Now(c + Custom.eightDirectionsAndZero[i], now);
            return sum / 9f;
        }
    }

    internal static partial class NavWorms
    {
        // 份·拍只增不减，worst 与 now 同值
        internal static (float worst, float now) Dose((float worst, float now) s, NavEdge e, NavCat p) => Dose(s, e.Danger + Plant(e, p));
        internal static (float worst, float now) Dose((float worst, float now) s, NavEdge e, NavCat p, Plants pl) => Dose(s, e.Danger + Plant(e, p, pl));

        internal static (float worst, float now) Dose((float worst, float now) s, float add) => (s.worst + add, s.now + add);

        internal static float Carried(NavEdge e, NavCat pup)
        {
            NavPath x = e.P; int n = Math.Min(e.Ticks, x.Head.Length); float d = 0f;
            for (int t = 0; t < n; t++) d += Shares(pup, x.Head[t] + new Vector2(0f, NavThreat.PupRise), x.Head[t]);
            return d;
        }

        // 不取站姿：读进来的边取站姿要重放
        internal static float Stay(NavGraph g, string n)
        {
            Plants pl = PlantsOf(g.Cat.Room);
            if (GrassOf(g.Cat.Room) == null && pl.Parts.Length == 0) return 0f;
            var (head, foot) = g.Rest(n);
            return Shares(g.Cat, head, foot) + PlantShares(pl, g.Cat, head, foot);
        }

        // 会抓猫的植物随位置和醒度变，只在运行时叠在虫草份数上（图里只存虫）。
        internal sealed class Plants { internal int Version; internal long At = -1; internal (Vector2 a, Vector2 b, float r, float w)[] Parts = new (Vector2, Vector2, float, float)[0]; internal string State = ""; }
        private static readonly GameTable<Room, Plants> plants = new GameTable<Room, Plants>();

        // 主线程每拍至多刷新一次，后台只读刷新好的那份
        internal static Plants PlantsOf(Room room, bool refresh = false)
        {
            Plants pl = plants.GetOrCreateValue(room);
            if (!refresh) return pl;
            long now = room.game.clock;
            lock (pl)
            {
                if (!refresh || pl.At == now) return pl;
                pl.At = now;
                var found = room.abstractRoom.creatures.Select(a => a.realizedCreature).Where(c => c != null && c.room == room && !c.dead && (c is PoleMimic || c is TentaclePlant)).ToList();
                string state = string.Join(",", found.Select(c => c.abstractCreature.ID.number + ":" + (c is PoleMimic m ? Mathf.RoundToInt(m.WakeUp * 4f) : 0)));
                if (state == pl.State) return pl;
                var parts = new List<(Vector2, Vector2, float, float)>();
                foreach (Creature c in found)
                    if (c is TentaclePlant t) parts.Add((t.rootPos, t.rootPos, t.tentacle.idealLength, CatHunt.W("clutchKelp")));
                    else if (c is PoleMimic m)
                    {
                        float r = Mathf.Lerp(14f, 20f + 5f * m.WakeUp, m.AnyWakeUp) + m.WakeUp * CatHunt.W("mimicSpread"), w = Mathf.Lerp(CatHunt.W("clutchPole"), CatHunt.W("clutchMimic"), m.WakeUp);
                        var ch = m.tentacle.tChunks;
                        for (int i = 0; i < ch.Length; i++) parts.Add((i == 0 ? m.rootPos : ch[i - 1].pos, ch[i].pos, r, w));
                    }
                pl.Parts = parts.ToArray(); pl.State = state; pl.Version++;
                return pl;
            }
        }

        internal static float PlantShares(Plants pl, NavCat p, Vector2 head, Vector2 foot)
        {
            if (pl.Parts.Length == 0) return 0f;
            float rad = Mathf.Max(p.Rad0, p.Rad1), n = 0f;
            foreach (var (a, b, r, w) in pl.Parts) if (Custom.DistLess(Custom.ClosestPointOnLineSegment(a, b, head), head, r + rad) || Custom.DistLess(Custom.ClosestPointOnLineSegment(a, b, foot), foot, r + rad)) n = Mathf.Max(n, w);
            return n;
        }

        internal static float Plant(NavEdge e, NavCat p) => Plant(e, p, PlantsOf(p.Room));

        internal static float Plant(NavEdge e, NavCat p, Plants pl)
        {
            if (pl.Parts.Length == 0) return 0f;
            var memo = e.PlantMemo;
            if (memo != null && memo.Item1 == pl.Version) return memo.Item2;
            NavPath x = e.P; float d = 0f;
            for (int t = 0; t < x.Head.Length; t++) d += PlantShares(pl, p, x.Head[t], x.Foot[t]);
            e.PlantMemo = Tuple.Create(pl.Version, d);
            return d;
        }

        internal static bool Touches(NavGraph g, string n) => NavPlan.Linger(g).TryGetValue(n, out var l) && l.dose > 0f;
    }

    internal static partial class NavPlan
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, StrongBox<(int v, Dictionary<string, float> d)>> rates = new System.Runtime.CompilerServices.ConditionalWeakTable<object, StrongBox<(int, Dictionary<string, float>)>>();
        internal static Dictionary<string, float> Rates(NavGraph g)
        {
            int v = NavWorms.PlantsOf(g.Cat.Room).Version;
            var box = rates.GetValue(g.Ix, _ => new StrongBox<(int, Dictionary<string, float>)>((-1, null)));
            if (box.Value.v != v) box.Value = (v, g.Ix.node.ToDictionary(n => n, n => NavWorms.Stay(g, n)));
            return box.Value.d;
        }

        internal static Dictionary<string, (float dose, float cost)> Linger(NavGraph g)
        {
            var ix = g.Ix;
            int v = NavWorms.PlantsOf(g.Cat.Room).Version;
            if (ix.linger != null && ix.lingerAt == v) return ix.linger;
            ix.lingerAt = v;
            var stay = ix.node.ToDictionary(n => n, n => NavWorms.Stay(g, n) * NavWalker.Pause);
            var safe = new HashSet<string>(stay.Where(kv => kv.Value == 0f).Select(kv => kv.Key));
            Est exit = safe.Count == stay.Count ? null : ToGoal(g, safe);
            return ix.linger = stay.ToDictionary(kv => kv.Key, kv => kv.Value == 0f ? (0f, 0f) : exit.Of(kv.Key) is float o && o < float.MaxValue
                ? (kv.Value + exit.Route(null, kv.Key).Sum(e => e.Danger), kv.Value + o) : (float.MaxValue, float.MaxValue));
        }
    }
}
