using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 建图要用的步行者和交通部分：节点对位、边落地后的静止轨迹和外框（写进图里）
    internal sealed partial class NavDrive
    {
        internal const float Drift = 2f;

        internal const float AlignOk = 2.5f;

        internal static bool Align(ref NavPhys r, string node, int face, Vector2 off, Action<(int, int, bool), Vector2, Vector2> rec = null)
        {
            char m = node[0];
            if (m == 'D' || m == 'R') return true;
            IntVector2 tile = NavPose.Tile(node);
            float cx = tile.x * 20f + 10f + off.x, cy = tile.y * 20f + 10f + off.y;
            Room room = r.cat.Room;
            bool Tick(ref NavPhys q, int x, int y) { q.Tick(x, y, false); rec?.Invoke((x, y, false), q.c0.pos, q.c1.pos); return !q.Lost; }
            // 对位按键不许把猫带离本节点的姿势：地面按上抓了杆子、杆子往下落地或钻进通道
            bool Leaves(NavPhys q, int x, int y) { NavPhys f = q.Fork(); f.Tick(x, y, false); return m == 'G' ? f.body == 'B' || f.anim == 'P' || f.anim == 'V' : m == 'P' && f.body != 'B'; }
            if (m == 'G' || m == 'W') for (int t = 0; t < 6 && !(m == 'G' && Leaves(r, 0, 1)); t++) if (!Tick(ref r, 0, 1)) return false;
            if (m == 'W') return true;
            bool behind = false, wall = false; float back = float.MaxValue;
            for (int t = 0; t < 60 && "GSHP".IndexOf(m) >= 0; t++)
            {
                NavPhys s = Rest(r);
                if (m == 'P')
                {
                    float dy = cy - s.c0.pos.y;
                    if (Mathf.Abs(dy) < AlignOk || Leaves(r, 0, Math.Sign(dy))) break;
                    if (!Tick(ref r, 0, Math.Sign(dy))) return false;
                    continue;
                }
                float df = (cx - (m == 'H' ? s.c0.pos.x : s.c1.pos.x)) * face;
                bool up = m != 'S' || s.c0.pos.y - s.c1.pos.y > 10f || room.GetTile(new Vector2(cx, s.c1.pos.y + 20f)).Solid;
                if (!behind && !wall)
                {
                    if (df > 5f && up) behind = true;
                    else if (df >= back - 0.5f) wall = true;
                    else { back = df; if (!Tick(ref r, -face, 0)) return false; continue; }
                }
                if (wall ? Mathf.Abs(df) < AlignOk : df < AlignOk && df > -AlignOk && s.flip == face) break;
                if (!wall && df < -AlignOk) { behind = false; back = float.MaxValue; continue; }
                if (!Tick(ref r, (wall ? Math.Sign(df) : 1) * face, 0)) return false;
            }
            bool Settle(ref NavPhys q)
            {
                for (int i = 0; i < 60; i++)
                {
                    Vector2 a = q.c0.pos, b = q.c1.pos;
                    if (!Tick(ref q, 0, 0)) return false;
                    if (i >= 5 && (q.c0.pos - a).sqrMagnitude < 0.0025f && (q.c1.pos - b).sqrMagnitude < 0.0025f) break;
                }
                return true;
            }
            if (!Settle(ref r)) return false;
            if ((m == 'P' || m == 'T' || wall) && r.flip != face && !(Tick(ref r, face, 0) && Settle(ref r))) return false;
            if (m == 'G' && !r.standing && !room.GetTile(r.c1.pos + new Vector2(0f, 20f)).Solid && !Leaves(r, 0, 1) && !(Tick(ref r, 0, 1) && Settle(ref r))) return false;
            return true;
        }

        private static NavPhys Rest(NavPhys p)
        {
            NavPhys q = p.Fork();
            for (int i = 0; i < 30; i++)
            {
                Vector2 a = q.c0.pos, b = q.c1.pos;
                q.Tick(0, 0, false);
                if (q.Lost || (q.c0.pos - a).sqrMagnitude < 0.0025f && (q.c1.pos - b).sqrMagnitude < 0.0025f) break;
            }
            return q;
        }
    }

    internal sealed partial class NavWalker
    {
        internal static (Vector2[] head, Vector2[] foot, int sure) Trail(NavPhys end, Vector2[] head, Vector2[] foot, int sure, NavCat p)
        {
            var (th, tf) = Buf.trail ?? (new List<Vector2>(), new List<Vector2>());
            Buf.trail = null; th.Clear(); tf.Clear();
            try
            {
                int n0 = head.Length;
                bool exact = sure >= n0 && !end.Wet;
                if (!exact) sure = Math.Min(sure, n0);
                if (n0 == 0) { th.Add(end.c0.pos); tf.Add(end.c1.pos); }
                NavPhys q = end.Fork(); int calm = 0;
                for (int t = 0; t < 300 && calm < 10 && (exact || n0 + th.Count - sure < NavTraffic.SpreadEnd); t++)
                {
                    Vector2 a = q.c0.pos, b = q.c1.pos;
                    q.Step(0, 0, false);
                    if (q.Lost) break;
                    th.Add(q.c0.pos); tf.Add(q.c1.pos);
                    if (exact && q.Wet) { exact = false; sure = n0 + th.Count - 1; }
                    calm = (q.c0.pos - a).sqrMagnitude < 1e-4f && (q.c1.pos - b).sqrMagnitude < 1e-4f ? calm + 1 : 0;
                }
                var hd = new Vector2[n0 + th.Count]; var f = new Vector2[hd.Length];
                Array.Copy(head, hd, n0); th.CopyTo(hd, n0); Array.Copy(foot, f, n0); tf.CopyTo(f, n0);
                return (hd, f, exact ? hd.Length : sure);
            }
            finally { Buf.trail = (th, tf); }
        }

        // 单放：NavWalker 静态构造里是运行时的初值，不该算进导航键
        private static class Buf { [ThreadStatic] internal static (List<Vector2>, List<Vector2>)? trail; }

        internal static (Vector2[] head, Vector2[] foot, int sure) Tail(NavEdge e, NavCat p)
        {
            var t = e.Tail;
            if (t == null) { NavPath x = e.P; var r = Trail(x.End, x.Head, x.Foot, x.Sure, p); t = System.Threading.Interlocked.CompareExchange(ref e.Tail, Tuple.Create(r.head, r.foot, r.sure), null) ?? e.Tail; }
            return (t.Item1, t.Item2, t.Item3);
        }
    }

    internal sealed partial class NavTraffic
    {
        internal static Rect Box(Vector2[] a, Vector2[] b)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var arr in new[] { a, b })
                foreach (Vector2 v in arr) { if (v.x < x0) x0 = v.x; if (v.x > x1) x1 = v.x; if (v.y < y0) y0 = v.y; if (v.y > y1) y1 = v.y; }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        internal const int SpreadEnd = 60;
    }
}
