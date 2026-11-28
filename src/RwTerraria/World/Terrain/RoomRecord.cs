using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RwTerraria.WorldSys
{
    internal sealed class RoomRecord
    {
        internal struct Furniture { internal int Item, X, Y, FrameX, FrameY, Door; internal string Chest,Text; }
        internal struct Drop { internal int Type, Stack, X, Y, Prefix; internal string Data; }

        internal readonly string Name;
        internal int Next;
        internal int Epoch;
        /// <summary>旧存档为 -1。</summary>
        internal int WornAt = -1;
        internal readonly HashSet<int> Dug = new HashSet<int>();
        internal readonly Dictionary<int, int> Placed = new Dictionary<int, int>();
        internal readonly HashSet<int> Mined = new HashSet<int>();
        internal readonly HashSet<int> Keep = new HashSet<int>();
        internal readonly List<Furniture> Furnitures = new List<Furniture>();
        /// <summary>坐标为碰撞盒左上角（泰拉 px，取整）。</summary>
        internal readonly List<Drop> Drops = new List<Drop>();
        internal readonly Dictionary<int, int> Walls = new Dictionary<int, int>();
        /// <summary>上次检查合格的房屋落脚格（泰拉格，y 向下）。</summary>
        internal readonly List<UnityEngine.Vector2Int> Houses = new List<UnityEngine.Vector2Int>();
        internal readonly Dictionary<int, int> Ropes = new Dictionary<int, int>();
        internal readonly Dictionary<int, int> Shapes = new Dictionary<int, int>();
        internal readonly Dictionary<int, int> Beams = new Dictionary<int, int>();
        internal readonly HashSet<int> RemovedFloors = new HashSet<int>();
        internal readonly HashSet<int> RemovedWalls = new HashSet<int>();
        internal string Shape = "";

        internal const int Unplaced = -1;

        internal RoomRecord(string name) => Name = name;

        // 名;下次刷新;纪元;挖空;放置;挖走的矿;保留墙;家具;掉落物;背景墙;房屋;地形指纹;绳子;磨损周期;形状;杆;拆掉的地台;拆掉的中景墙。序号集合按连续段写成 起点+长度，用 . 分隔
        internal string Encode()
        {
            var b = new StringBuilder();
            b.Append(Name).Append(';').Append(Next).Append(';').Append(Epoch).Append(';').Append(Runs(Dug)).Append(';');
            AppendKinds(b, Placed);
            b.Append(';').Append(Runs(Mined)).Append(';').Append(Runs(Keep)).Append(';');
            for (int i = 0; i < Furnitures.Count; i++)
            {
                Furniture f = Furnitures[i];
                if (i > 0) b.Append('/');
                b.Append(f.Item).Append(',').Append(f.X).Append(',').Append(f.Y).Append(',').Append(f.FrameX).Append(',').Append(f.FrameY).Append(',').Append(f.Door);
                if(f.Text!=null)b.Append(',').Append(f.Chest??"").Append(',').Append(System.Convert.ToBase64String(Encoding.UTF8.GetBytes(f.Text)));
                else if (f.Chest != null) b.Append(',').Append(f.Chest);
            }
            b.Append(';');
            for (int i = 0; i < Drops.Count; i++)
            {
                Drop d = Drops[i];
                if (i > 0) b.Append('/');
                b.Append(d.Type).Append(',').Append(d.Stack).Append(',').Append(d.X).Append(',').Append(d.Y).Append(',').Append(d.Prefix);
                if (d.Data != null) b.Append(',').Append(System.Convert.ToBase64String(Encoding.UTF8.GetBytes(d.Data)).Replace('/', '_'));
            }
            b.Append(';');
            AppendKinds(b, Walls);
            b.Append(';');
            for (int i = 0; i < Houses.Count; i++)
            {
                if (i > 0) b.Append('/');
                b.Append(Houses[i].x).Append(',').Append(Houses[i].y);
            }
            b.Append(';').Append(Shape).Append(';');
            AppendKinds(b, Ropes);
            b.Append(';').Append(WornAt).Append(';');
            AppendKinds(b, Shapes);
            b.Append(';');
            AppendKinds(b, Beams);
            b.Append(';').Append(Runs(RemovedFloors));
            b.Append(';').Append(Runs(RemovedWalls));
            return b.ToString();
        }

        private static void AppendKinds(StringBuilder b, Dictionary<int, int> cells)
        {
            var byKind = new SortedDictionary<int, HashSet<int>>();
            foreach (var kv in cells)
            {
                if (!byKind.TryGetValue(kv.Value, out HashSet<int> set)) byKind[kv.Value] = set = new HashSet<int>();
                set.Add(kv.Key);
            }
            bool first = true;
            foreach (var kv in byKind)
            {
                if (!first) b.Append('/');
                first = false;
                b.Append(kv.Key).Append(':').Append(Runs(kv.Value));
            }
        }

        private static void ReadKinds(string s, Dictionary<int, int> into)
        {
            foreach (string g in Parts(s, '/'))
            {
                int c = g.IndexOf(':');
                if (c <= 0) continue;
                int kind = Int(g.Substring(0, c));
                var set = new HashSet<int>();
                ReadRuns(g.Substring(c + 1), set);
                foreach (int i in set) into[i] = kind;
            }
        }

        internal static RoomRecord Decode(string s)
        {
            string[] p = s.Split(';');
            if (p.Length < 9 || p[0].Length == 0) return null;
            var r = new RoomRecord(p[0]) { Next = Int(p[1]), Epoch = Int(p[2]) };
            ReadRuns(p[3], r.Dug);
            ReadKinds(p[4], r.Placed);
            ReadRuns(p[5], r.Mined);
            ReadRuns(p[6], r.Keep);
            foreach (string f in Parts(p[7], '/'))
            {
                string[] v = f.Split(',');
                if (v.Length >= 6 && v.Length <= 8) r.Furnitures.Add(new Furniture { Item = Int(v[0]), X = Int(v[1]), Y = Int(v[2]), FrameX = Int(v[3]), FrameY = Int(v[4]), Door = Int(v[5]), Chest = v.Length >= 7 ? v[6] : null, Text = v.Length == 8 ? DecodeText(v[7]) : null });
            }
            foreach (string d in Parts(p[8], '/'))
            {
                string[] v = d.Split(',');
                if (v.Length >= 4) r.Drops.Add(new Drop { Type = Int(v[0]), Stack = Int(v[1]), X = Int(v[2]), Y = Int(v[3]), Prefix = v.Length > 4 ? Int(v[4]) : 0, Data = v.Length > 5 ? DecodeText(v[5].Replace('_', '/')) : null });
            }
            if (p.Length > 9) ReadKinds(p[9], r.Walls);
            if (p.Length > 10)
                foreach (string h in Parts(p[10], '/'))
                {
                    string[] v = h.Split(',');
                    if (v.Length == 2) r.Houses.Add(new UnityEngine.Vector2Int(Int(v[0]), Int(v[1])));
                }
            if (p.Length > 11) r.Shape = p[11];
            if (p.Length > 12) ReadKinds(p[12], r.Ropes);
            if (p.Length > 13) r.WornAt = Int(p[13]);
            if (p.Length > 14) ReadKinds(p[14], r.Shapes);
            if (p.Length > 15) ReadKinds(p[15], r.Beams);
            if (p.Length > 16) ReadRuns(p[16], r.RemovedFloors);
            if (p.Length > 17) ReadRuns(p[17], r.RemovedWalls);
            return r;
        }

        internal int Reset()
        {
            Dug.Clear();
            Placed.Clear();
            Mined.Clear();
            Keep.Clear();
            Walls.Clear();
            Ropes.Clear();
            Shapes.Clear();
            Beams.Clear();
            RemovedFloors.Clear();
            RemovedWalls.Clear();
            Houses.Clear();
            foreach (Furniture f in Furnitures)
            {
                Drops.Add(new Drop { Type = f.Item, Stack = 1 });
                foreach (Items.ItemStack s in Items.Chests.Decode(f.Chest, out _))
                    if (s != null) Drops.Add(new Drop { Type = s.Type, Stack = s.Stack, Prefix = s.Prefix, Data = s.Data });
            }
            Furnitures.Clear();
            for (int i = 0; i < Drops.Count; i++)
            {
                Drop d = Drops[i];
                d.X = d.Y = Unplaced;
                Drops[i] = d;
            }
            Shape = "";
            return Drops.Count;
        }

        internal RoomRecord Terrain()
        {
            RoomRecord t = Decode(Encode());
            t.Furnitures.Clear();
            t.Drops.Clear();
            t.Houses.Clear();
            return t;
        }

        internal bool HasTerrain => Dug.Count + Placed.Count + Walls.Count + Ropes.Count + Beams.Count + RemovedFloors.Count + RemovedWalls.Count + Mined.Count + Keep.Count > 0;

        internal void TakeTerrain(RoomRecord t)
        {
            Dug.UnionWith(t.Dug);
            RemovedFloors.UnionWith(t.RemovedFloors);
            RemovedWalls.UnionWith(t.RemovedWalls);
            foreach (var kv in t.Placed) Placed[kv.Key] = kv.Value;
            foreach (var kv in t.Walls) Walls[kv.Key] = kv.Value;
            foreach (var kv in t.Ropes) Ropes[kv.Key] = kv.Value;
            foreach (var kv in t.Shapes) Shapes[kv.Key] = kv.Value;
            foreach (var kv in t.Beams) Beams[kv.Key] = kv.Value;
            if (t.Epoch == Epoch)
            {
                Mined.UnionWith(t.Mined);
                Keep.UnionWith(t.Keep);
            }
            Shape = t.Shape;
        }

        private static string Runs(IEnumerable<int> cells)
        {
            var l = new List<int>(cells);
            l.Sort();
            var b = new StringBuilder();
            for (int i = 0; i < l.Count;)
            {
                int j = i;
                while (j + 1 < l.Count && l[j + 1] == l[j] + 1) j++;
                if (b.Length > 0) b.Append('.');
                b.Append(l[i]);
                if (j > i) b.Append('+').Append(j - i + 1);
                i = j + 1;
            }
            return b.ToString();
        }

        private static void ReadRuns(string s, HashSet<int> into)
        {
            foreach (string run in Parts(s, '.'))
            {
                int k = run.IndexOf('+');
                int start = Int(k < 0 ? run : run.Substring(0, k)), n = k < 0 ? 1 : Int(run.Substring(k + 1));
                for (int i = 0; i < n; i++) into.Add(start + i);
            }
        }

        private static IEnumerable<string> Parts(string s, char sep)
        {
            foreach (string x in s.Split(sep)) if (x.Length > 0) yield return x;
        }

        private static string DecodeText(string s)
        {try{return Encoding.UTF8.GetString(System.Convert.FromBase64String(s));}catch(System.FormatException){return "";}}
        private static int Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
    }

    /// <summary>本局的房间记录：冬眠成功时写回存档，死亡不写。</summary>
    internal sealed class RoomStore
    {
        internal static RoomRecord Peek(SaveState save, string room)
        {
            string prefix = Key + "<svB>" + room + ";";
            string e = save.unrecognizedSaveStrings.Find(x => x.StartsWith(prefix));
            return e == null ? null : RoomRecord.Decode(e.Substring(Key.Length + 5));
        }

        internal const string Key = "RWTROOM";
        internal const string ShelfKey = "RWTROOMSHELF";
        private static readonly GameTable<RainWorldGame, RoomStore> Stores = new GameTable<RainWorldGame, RoomStore>();

        private readonly Dictionary<string, RoomRecord> _rooms = new Dictionary<string, RoomRecord>();

        internal IEnumerable<RoomRecord> Records => _rooms.Values;

        internal static RoomStore For(RainWorldGame game)
        {
            if (!(game?.session is StoryGameSession s)) return null;
            return Stores.GetValue(game, g => Load(s.saveState));
        }

        internal static void Reset(RainWorldGame game) => Stores.Remove(game);

        internal RoomRecord Get(string room) => _rooms.TryGetValue(room, out RoomRecord r) ? r : null;

        internal RoomRecord Add(RoomRecord r) => _rooms[r.Name] = r;

        private readonly List<RoomRecord> _shelf = new List<RoomRecord>();

        internal void Shelve(RoomRecord t)
        {
            _shelf.RemoveAll(s => s.Name == t.Name && s.Shape == t.Shape);
            if (t.HasTerrain) _shelf.Add(t);
        }

        internal RoomRecord Unshelve(string room, string shape)
        {
            RoomRecord t = _shelf.Find(s => s.Name == room && s.Shape == shape);
            if (t != null) _shelf.Remove(t);
            return t;
        }

        private static RoomStore Load(SaveState save)
        {
            var st = new RoomStore();
            foreach (string e in save.unrecognizedSaveStrings)
                if (e.StartsWith(Key + "<svB>"))
                {
                    RoomRecord r = RoomRecord.Decode(e.Substring(Key.Length + 5));
                    if (r != null && !st._rooms.ContainsKey(r.Name)) st._rooms[r.Name] = r;
                    else st._raw.Add(e);
                }
                else if (e.StartsWith(ShelfKey + "<svB>"))
                {
                    RoomRecord r = RoomRecord.Decode(e.Substring(ShelfKey.Length + 5));
                    if (r != null) st._shelf.Add(r);
                    else st._raw.Add(e);
                }
            return st;
        }

        private readonly List<string> _raw = new List<string>();

        internal void WriteTo(SaveState save)
        {
            save.unrecognizedSaveStrings.RemoveAll(e => e.StartsWith(Key + "<svB>") || e.StartsWith(ShelfKey + "<svB>"));
            save.unrecognizedSaveStrings.AddRange(_raw);
            foreach (RoomRecord r in _rooms.Values) save.unrecognizedSaveStrings.Add(Key + "<svB>" + r.Encode());
            foreach (RoomRecord r in _shelf) save.unrecognizedSaveStrings.Add(ShelfKey + "<svB>" + r.Encode());
        }
    }
}
