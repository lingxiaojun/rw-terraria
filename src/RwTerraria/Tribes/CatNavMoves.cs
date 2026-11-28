using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    internal sealed class NavMove
    {
        internal NavGen.KeyTree Line;
        internal string Name;
        internal (int x, int y, bool j)[] Keys;
        internal bool Whole;
        internal bool Swim;
        internal IntVector2? Npc;
        internal int Face { get { foreach (var k in Keys) if (k.x != 0) return k.x; return 1; } }

        internal string Kind((int x, int y, bool j)[] kick)
        {
            lock (this)
            {
                if (kinds == null) kinds = new Dictionary<object, string>();
                object k = (object)kick ?? this;
                if (!kinds.TryGetValue(k, out string s)) kinds[k] = s = Name + string.Join(",", Keys) + "|" + (kick == null ? "" : string.Join(",", kick)) + (Npc is IntVector2 d ? "@" + d.x + "," + d.y : "");
                return s;
            }
        }
        private Dictionary<object, string> kinds;
    }

    // 动作表：每种停稳姿势下的起跳类动作
    internal static class NavMoves
    {
        internal const string Modes = "GPHSTVWRCDK";
        private static readonly Dictionary<char, List<NavMove>> table = new Dictionary<char, List<NavMove>>();

        internal static List<NavMove> For(char mode)
        {
            if (!table.TryGetValue(mode, out List<NavMove> l)) table[mode] = l = Build(mode);
            return l;
        }

        private static IEnumerable<(int, int, bool)> Hold(int x, int y, bool j, int n) => Enumerable.Repeat((x, y, j), n);

        private static IEnumerable<(int, int, bool)> Flight(int jmp, int x0, int sw, int x1, int y)
        {
            for (int t = 0; t < 90; t++) yield return (t >= sw ? x1 : x0, y, t < jmp);
        }

        private static (int x0, int sw, int x1)[] Steers(int d) => d == 0
            ? new[] { (0, 9999, 0), (0, 8, 1), (0, 8, -1) }
            : new[] { (d, 9999, d), (d, 6, 0), (d, 14, 0), (d, 8, -d), (0, 8, d) };

        private static NavMove Of(string name, IEnumerable<(int, int, bool)> keys) => new NavMove { Name = name, Keys = keys.ToArray() };

        private static List<NavMove> Build(char m)
        {
            var l = new List<NavMove>();
            if (Modes.IndexOf(m) < 0) return l;
            if (m == 'D')
            {
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) })
                {
                    l.Add(new NavMove { Name = "冲刺", Keys = new[] { (dx, dy, true) }.Concat(Hold(dx, dy, false, 19)).ToArray(), Swim = true });
                    int ax = Math.Sign(dx - dy), ay = Math.Sign(dx + dy), bx = Math.Sign(dx + dy), by = Math.Sign(dy - dx);
                    foreach (int k in new[] { 2, 4, 8 })
                        l.Add(new NavMove { Name = "扭动", Keys = Hold(ax, ay, false, k).Concat(Hold(bx, by, false, k)).ToArray(), Swim = true });
                }
                return l;
            }
            if (m == 'C' || m == 'K')
            {
                foreach (int y in new[] { 1, -1 })
                    l.Add(new NavMove { Name = "爬出", Keys = Hold(0, y, false, 50).ToArray(), Whole = true });
                foreach (int n in new[] { 10, 20, 30 })
                    l.Add(new NavMove { Name = "爬出", Keys = Hold(0, -1, false, n).Concat(Hold(0, 1, false, 60)).ToArray(), Whole = true });
                foreach (int x in new[] { 1, -1 })
                {
                    l.Add(new NavMove { Name = "爬出", Keys = Hold(x, 0, false, 50).ToArray(), Whole = true });
                    foreach (int n in new[] { 10, 20 })
                        foreach (int y in new[] { 0, -1 })
                            l.Add(new NavMove { Name = "爬出", Keys = Hold(x, 0, false, n).Concat(Hold(-x, y, false, 50 - n)).ToArray(), Whole = true });
                }
                return l;
            }
            if ("HSTV".IndexOf(m) >= 0)
                foreach (int d in new[] { 1, 3, 8 })
                    foreach (var (x, y) in new[] { (0, 1), (-1, 1), (1, 1), (0, 0), (-1, 0), (1, 0), (0, -1) })
                        l.Add(Of("松手", Hold(0, -1, false, d).Concat(Hold(x, y, false, 90 - d))));
            if (m == 'H')
                foreach (int face in new[] { 1, -1 })
                    l.Add(Of("翻上横杆", Hold(face, 0, false, 1).Concat(Hold(0, 1, false, 40))));
            if (m != 'H')
            foreach (int dir in new[] { 1, -1, 0 })
                foreach (int run in (m == 'G' || m == 'W') && dir != 0 ? new[] { 0, 5, 10, 18 } : m == 'G' ? new[] { 0, 5 } : new[] { 0 })
                    foreach (int jmp in new[] { 2, 12 })
                        foreach (var (x0, sw, x1) in Steers(dir))
                            foreach (int y in new[] { 0, 1 })
                                l.Add(Of("跳", Hold(dir, 0, false, run).Concat(Flight(jmp, x0, sw, x1, y))));
            if (m == 'P')
                foreach (int x in new[] { 1, -1 })
                    l.Add(new NavMove { Name = "杆顶钻", Keys = Hold(0, 1, false, 12).Concat(Hold(x, 1, false, 4)).Concat(Hold(0, 1, true, 8)).Concat(Hold(0, 0, false, 40)).ToArray(), Whole = true });
            if (m == 'R')
                foreach (int dir in new[] { 1, -1, 0 })
                    l.Add(Of("跳", Flight(2, dir, 9999, dir, -1)));
            if (m == 'G')
                foreach (int dir in new[] { 1, -1, 0 })
                    foreach (var (x0, sw, x1) in Steers(dir))
                        foreach (int y in new[] { 0, 1 })
                            l.Add(Of("蓄力跳", Hold(0, -1, false, 4).Concat(Hold(0, 0, true, 22)).Concat(Flight(0, x0, sw, x1, y))));
            if (m == 'G')
                foreach (int d in new[] { 6, 10 })
                    foreach (int x in new[] { 1, -1 })
                        l.Add(new NavMove { Name = "趴下爬", Keys = Hold(0, -1, false, d).Concat(Hold(x, 0, false, 50)).ToArray(), Whole = true });
            if (m == 'G')
                foreach (int d in new[] { 14, 20 })
                {
                    foreach (var (x, y) in new[] { (0, -1), (0, 1), (-1, 1), (1, 1), (0, 0) })
                        l.Add(new NavMove { Name = "下穿", Keys = Hold(0, -1, false, d).Concat(Hold(x, y, false, 40)).ToArray(), Whole = true });
                    foreach (int x in new[] { 1, -1 })
                        foreach (int n in new[] { 6, 12, 18, 24 })
                            l.Add(new NavMove { Name = "下穿", Keys = Hold(0, -1, false, d).Concat(Hold(x, 0, false, n)).Concat(Hold(0, 0, false, 40 - n)).ToArray(), Whole = true });
                }
            return l;
        }

        internal static IEnumerable<NavMove> Npc(Room room, IntVector2 at)
        {
            if (room.GetTile(at).Terrain != Room.Tile.TerrainType.ShortcutEntrance || room.shortcutData(at).shortCutType != ShortcutData.Type.NPCTransportation) yield break;
            foreach (ShortcutData s in room.shortcuts)
                if (s.shortCutType == ShortcutData.Type.NPCTransportation && s.StartTile != at)
                    yield return new NavMove { Name = "NPC管", Npc = s.StartTile, Keys = Hold(0, 0, false, 20).ToArray(), Whole = true };
        }

        internal static readonly (int x, int y, bool j)[][] Kicks = BuildKicks();

        private static (int, int, bool)[][] BuildKicks()
        {
            var l = new List<(int, int, bool)[]>();
            foreach (int slide in new[] { 0, 4, 10, 20 })
                foreach (var (a0, s0, a1) in new[] { (1, 9999, 0), (0, 9999, 0), (0, 6, -1), (0, 12, -1), (1, 8, -1), (-1, 9999, 0) })
                    foreach (int y in new[] { 0, 1 })
                        l.Add(Hold(-1, 0, false, slide).Concat(Flight(2, a0, s0, a1, y)).ToArray());
            return l.ToArray();
        }
    }
}
