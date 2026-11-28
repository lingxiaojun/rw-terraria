using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using MoreSlugcats;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 预测用的藤蔓：没被这只猫碰过的藤取房间共享的时间线。
    internal sealed class NavVine : IClimbableVine
    {
        internal Vector2[] p0, p1, p2;
        internal struct Line { internal Vector2 A, B, lastA, lastB; internal float totalLength; internal List<Rope.Corner> bends; }
        internal Line[] ropes;
        private readonly NavVines set;
        private readonly int id;

        internal NavVine(NavVines set, int id, Vector2[] p0, Vector2[] p1, Vector2[] p2, Line[] ropes) { this.set = set; this.id = id; this.p0 = p0; this.p1 = p1; this.p2 = p2; this.ropes = ropes; }

        public int TotalPositions() => p0.Length;
        public Vector2 Pos(int index) => p0[index];
        public float Rad(int index) => 2f;
        public float Mass(int index) => 0.25f;
        public void Push(int index, Vector2 movement) { p0[index] += movement; p2[index] += movement; }
        public void BeingClimbedOn(Creature crit) { }
        public bool CurrentlyClimbable() => true;

        internal bool Fixed => set.foreign[id];

        internal bool Near(Vector2 pos, float rad)
        {
            float r = rad + 2f;
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (Vector2 q in p0) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y); }
            return pos.x > x0 - r && pos.x < x1 + r && pos.y > y0 - r && pos.y < y1 + r;
        }

        internal NavVine Clone()
        {
            var r = (Line[])ropes.Clone();
            for (int j = 0; j < r.Length; j++) if (r[j].bends != null) r[j].bends = new List<Rope.Corner>(r[j].bends);
            return new NavVine(set, id, (Vector2[])p0.Clone(), (Vector2[])p1.Clone(), (Vector2[])p2.Clone(), r);
        }

        internal static Line Of(Rope r) => new Line { A = r.A, B = r.B, lastA = r.lastA, lastB = r.lastB, totalLength = r.totalLength, bends = r.bends.Count > 0 ? new List<Rope.Corner>(r.bends) : null };

        internal void Step()
        {
            Room room = set.room; int n = p0.Length;
            for (int i = 2; i < n; i++)
            {
                Vector2 vector = Custom.DirVec(p0[i - 2], p0[i]);
                p2[i - 2] -= vector * set.pushApart;
                p2[i] += vector * set.pushApart;
            }
            for (int j = 0; j < n; j++)
            {
                p2[j].y -= 0.9f * room.gravity * Mathf.Min(Mathf.InverseLerp(2f, 5f, j), Mathf.InverseLerp(n - 3, n - 6, j));
                p1[j] = p0[j];
                p0[j] += p2[j];
                p2[j] *= 0.999f;
                if (j > 2 && room.aimap.getTerrainProximity(p0[j]) < 3)
                {
                    SharedPhysics.TerrainCollisionData cd = SharedPhysics.VerticalCollision(room, new SharedPhysics.TerrainCollisionData(p0[j], p1[j], p2[j], 2f, new IntVector2(0, 0), goThroughFloors: true));
                    cd = SharedPhysics.HorizontalCollision(room, cd);
                    p0[j] = cd.pos; p2[j] = cd.vel;
                    if (cd.contactPoint.x != 0) p2[j].y *= 0.6f;
                    if (cd.contactPoint.y != 0) p2[j].x *= 0.6f;
                }
            }
            Walls();
            for (int k = n - 1; k > 0; k--) Connect(k, k - 1);
            Walls();
            for (int k = 1; k < n; k++) Connect(k, k - 1);
            Walls();
            for (int j = 0; j < ropes.Length; j++)
            {
                ref Line r = ref ropes[j];
                if (Bends(r) > 3) r.bends = null;
                Update(ref r, p0[j], p0[j + 1]);
                if (r.totalLength > set.conRad)
                {
                    Vector2 vector = Custom.DirVec(p0[j], AConnect(r)) * ((r.totalLength - set.conRad) * 0.5f);
                    p0[j] += vector; p2[j] += vector;
                    vector = Custom.DirVec(p0[j + 1], BConnect(r)) * ((r.totalLength - set.conRad) * 0.5f);
                    p0[j + 1] += vector; p2[j + 1] += vector;
                }
            }
        }

        private static int Bends(in Line r) => r.bends?.Count ?? 0;
        private static Vector2 AConnect(in Line r) => Bends(r) == 0 ? r.B : r.bends[0].pos;
        private static Vector2 BConnect(in Line r) => Bends(r) == 0 ? r.A : r.bends[r.bends.Count - 1].pos;

        private void Update(ref Line r, Vector2 newA, Vector2 newB)
        {
            r.lastA = r.A; r.lastB = r.B; r.A = newA; r.B = newB;
            if (Bends(r) == 0) Corners(ref r, r.lastA, r.A, r.lastB, r.B, 0);
            else
            {
                Corners(ref r, BConnect(r), BConnect(r), r.lastB, r.B, r.bends.Count);
                Corners(ref r, r.lastA, r.A, AConnect(r), AConnect(r), 0);
            }
            if (Bends(r) > 0)
            {
                var gone = new List<int>();
                for (int i = 0; i < r.bends.Count; i++)
                {
                    Vector2 l = i > 0 ? r.bends[i - 1].pos : r.A, l2 = i < r.bends.Count - 1 ? r.bends[i + 1].pos : r.B;
                    if (!Probe.DoesLineOverlapCorner(l, l2, r.bends[i])) gone.Add(i);
                }
                for (int i = gone.Count - 1; i >= 0; i--) r.bends.RemoveAt(gone[i]);
            }
            if (Bends(r) == 0) r.totalLength = Vector2.Distance(r.A, r.B);
            else
            {
                r.totalLength = Vector2.Distance(r.A, AConnect(r)) + Vector2.Distance(BConnect(r), r.B);
                for (int j = 1; j < r.bends.Count; j++) r.totalLength += Vector2.Distance(r.bends[j - 1].pos, r.bends[j].pos);
            }
            if (Bends(r) > 50) r.bends = null;
        }

        private static readonly Rope Probe = (Rope)FormatterServices.GetUninitializedObject(typeof(Rope));
        [ThreadStatic] private static Rope work;

        private void Corners(ref Line r, Vector2 la, Vector2 a, Vector2 lb, Vector2 b, int bend)
        {
            Room room = set.room;
            IntVector2 t0 = room.GetTilePosition(la), t1 = room.GetTilePosition(a), t2 = room.GetTilePosition(lb), t3 = room.GetTilePosition(b);
            int x0 = Math.Min(Math.Min(t0.x, t1.x), Math.Min(t2.x, t3.x)) - 1, x1 = Math.Max(Math.Max(t0.x, t1.x), Math.Max(t2.x, t3.x)) + 1;
            int y0 = Math.Min(Math.Min(t0.y, t1.y), Math.Min(t2.y, t3.y)) - 1, y1 = Math.Max(Math.Max(t0.y, t1.y), Math.Max(t2.y, t3.y)) + 1;
            if (!set.AnySolid(x0, y0, x1, y1)) return;
            if (work == null) { work = (Rope)FormatterServices.GetUninitializedObject(typeof(Rope)); work._cachedCollideWithCorners = new Rope.Corner[400]; work._cachedMaxSize = 100; work.bends = new List<Rope.Corner>(); }
            work.room = room; work.thickness = set.thickness; work.lastA = r.lastA; work.lastB = r.lastB;
            work.bends.Clear();
            if (r.bends != null) work.bends.AddRange(r.bends);
            work.CollideWithCorners(la, a, lb, b, bend, 0);
            r.bends = work.bends.Count > 0 ? new List<Rope.Corner>(work.bends) : null;
        }

        private void Walls()
        {
            int e = p0.Length - 1;
            p0[0] = set.stuckA[id]; p2[0] *= 0f;
            p0[e] = set.stuckB[id]; p2[e] *= 0f;
        }

        private void Connect(int a, int b)
        {
            Vector2 normalized = (p0[a] - p0[b]).normalized;
            float num = Vector2.Distance(p0[a], p0[b]);
            float num2 = Mathf.InverseLerp(0f, set.conRad, num);
            Vector2 vector = normalized * ((set.conRad - num) * 0.5f * num2);
            p0[a] += vector; p2[a] += vector;
            p0[b] -= vector; p2[b] -= vector;
        }
    }


    internal sealed class NavVineLine
    {
        internal int k0, pushed; internal bool open;
        private NavVine[] st; private int have;

        internal NavVineLine(NavVine first, int k0) { this.k0 = k0; st = new[] { first }; have = 1; }

        internal NavVine First => st[0];

        internal NavVine At(int k)
        {
            k -= k0;
            if (st[0].Fixed) return st[0];
            if (k < System.Threading.Volatile.Read(ref have)) return System.Threading.Volatile.Read(ref st)[k];
            lock (this)
            {
                int c = have;
                var a = st;
                if (k >= a.Length) { a = new NavVine[Math.Max(k + 1, a.Length * 2)]; Array.Copy(st, a, c); }
                for (; c <= k; c++) { a[c] = a[c - 1].Clone(); a[c].Step(); }
                System.Threading.Volatile.Write(ref st, a);
                System.Threading.Volatile.Write(ref have, c);
                return a[k];
            }
        }
    }

    // 一间房的藤蔓，顺序须同原版的藤列表。
    internal sealed class NavVines
    {
        internal readonly Room room;
        internal readonly float conRad, pushApart, thickness;
        internal readonly Vector2[] stuckA, stuckB;
        internal readonly bool[] foreign;
        internal readonly NavVineLine[] line;
        internal int Count => line.Length;
        internal static readonly ClimbableVinesSystem Sys = (ClimbableVinesSystem)FormatterServices.GetUninitializedObject(typeof(ClimbableVinesSystem));

        private NavVines(Room room, List<IClimbableVine> vines)
        {
            this.room = room; solid = Solids(room);
            int n = vines.Count;
            line = new NavVineLine[n]; stuckA = new Vector2[n]; stuckB = new Vector2[n]; foreign = new bool[n];
            for (int i = 0; i < n; i++)
            {
                NavVine v;
                if (vines[i] is ClimbableVine cv && cv.stuckPosA.HasValue && cv.stuckPosB.HasValue && room.gravity == 1f)
                {
                    int k = cv.segments.GetLength(0);
                    var a = new Vector2[k]; var b = new Vector2[k]; var c = new Vector2[k];
                    for (int s = 0; s < k; s++) { a[s] = cv.segments[s, 0]; b[s] = cv.segments[s, 1]; c[s] = cv.segments[s, 2]; }
                    v = new NavVine(this, i, a, b, c, cv.ropes.Select(NavVine.Of).ToArray());
                    stuckA[i] = cv.stuckPosA.Value; stuckB[i] = cv.stuckPosB.Value;
                    conRad = cv.conRad; pushApart = cv.pushApart; if (cv.ropes.Length > 0) thickness = cv.ropes[0].thickness;
                }
                else
                {
                    var a = Enumerable.Range(0, vines[i].TotalPositions()).Select(vines[i].Pos).ToArray();
                    v = new NavVine(this, i, a, (Vector2[])a.Clone(), new Vector2[a.Length], new NavVine.Line[0]);
                    foreign[i] = true;
                }
                line[i] = new NavVineLine(v, 0);
            }
        }

        internal bool Reach(int i, Vector2 pos, float rad)
        {
            Vector2[] q = line[i].First.p0;
            float len = foreign[i] ? 0f : conRad * (q.Length - 1);
            if (foreign[i]) for (int j = 0; j < q.Length - 1; j++) len += Vector2.Distance(q[j], q[j + 1]);
            return Vector2.Distance(pos, q[0]) + Vector2.Distance(pos, q[q.Length - 1]) < 1.5f * len + 2f * (rad + 2f);
        }

        internal bool AnySolid(int x0, int y0, int x1, int y1)
        {
            int w = room.TileWidth, h = room.TileHeight;
            x0 = Custom.IntClamp(x0, 0, w - 1); x1 = Custom.IntClamp(x1, 0, w - 1); y0 = Custom.IntClamp(y0, 0, h - 1); y1 = Custom.IntClamp(y1, 0, h - 1);
            int[,] s = solid;
            return s[x1 + 1, y1 + 1] - s[x0, y1 + 1] - s[x1 + 1, y0] + s[x0, y0] > 0;
        }

        private readonly int[,] solid;

        private static readonly GameTable<Room, Tuple<int, int[,]>> solids = new GameTable<Room, Tuple<int, int[,]>>();

        private static int[,] Solids(Room room)
        {
            int version = NavCat.Stamp(room);
            lock (solids)
            {
                if (solids.TryGetValue(room, out var c) && c.Item1 == version) return c.Item2;
                int w = room.TileWidth, h = room.TileHeight; var s = new int[w + 1, h + 1];
                for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) s[x + 1, y + 1] = s[x, y + 1] + s[x + 1, y] - s[x, y] + (room.GetTile(x, y).Solid ? 1 : 0);
                solids.Remove(room); solids.Add(room, Tuple.Create(version, s));
                return s;
            }
        }

        internal static NavVines Of(Room room) => room.climbableVines == null || room.climbableVines.vines.Count == 0 ? null : new NavVines(room, room.climbableVines.vines);

        private NavVines(NavVines from) { room = from.room; solid = from.solid; thickness = from.thickness; conRad = from.conRad; pushApart = from.pushApart; stuckA = from.stuckA; stuckB = from.stuckB; foreign = from.foreign; line = new NavVineLine[from.Count]; }

        internal NavVines Settled()
        {
            var s = new NavVines(this);
            for (int i = 0; i < Count; i++)
            {
                NavVine v = line[i].First.Clone();
                if (!foreign[i])
                {
                    int n = v.p0.Length;
                    for (int k = 0; k < n; k++) { v.p0[k] = v.p1[k] = Vector2.Lerp(stuckA[i], stuckB[i], k / (float)(n - 1)); v.p2[k] = new Vector2(0f, 0f); }
                    for (int k = 0; k < n - 1; k++) v.ropes[k] = new NavVine.Line { A = v.p0[k], B = v.p0[k + 1], lastA = v.p0[k], lastB = v.p0[k + 1], totalLength = Vector2.Distance(v.p0[k], v.p0[k + 1]) };
                    for (int t = 0; t < 4000; t++)
                    {
                        v.Step();
                        if (v.p0.Zip(v.p1, (a, b) => (a - b).sqrMagnitude).Max() < 1e-6f) break;
                    }
                }
                s.line[i] = new NavVineLine(v, 0);
            }
            return s;
        }
    }
}
