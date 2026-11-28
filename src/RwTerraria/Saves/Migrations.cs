using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;

namespace RwTerraria.Saves
{
    // 存档迁移：读档时执行 migrations.json 里比存档新的各段；角色文件与 sav 的 SaveState、DeathPersistent 段各自记版本。
    internal static class Migrations
    {
        internal const string VersionKey = "RWTVER";

        internal sealed class Step
        {
            internal string Kind, Id, Version;
            /// <summary>在本段原始列表里的序号（含格式错误的条目），“版本+n”按它跳过。</summary>
            internal int Index;
            internal object To;
            internal string ToStr => To as string;
            internal int ToInt => Convert.ToInt32(To, CultureInfo.InvariantCulture);
            internal int IdInt => int.Parse(Id, CultureInfo.InvariantCulture);
            internal bool Delete => To == null;
            internal bool Coins => To as string == "coins";
        }

        private static readonly string[] Kinds = { "item", "tile", "wall", "npc", "monster", "boss", "room", "key" };
        private static readonly string[] IntKinds = { "item", "tile", "wall" };

        internal static readonly List<string> Errors = new List<string>();

        private static Dictionary<string, object> Table() => ContentDb.Read("migrations.json");

        internal static int NextCount => ContentDb.List(Table(), SaveVersion.Next).Count;

        internal static List<Step> All()
        {
            var r = new List<Step>();
            Errors.Clear();
            Dictionary<string, object> root = Table();
            if (root == null) return r;
            var versions = new List<string>();
            foreach (string v in root.Keys) if (!v.StartsWith("_")) versions.Add(v);
            versions.Sort(SaveVersion.Compare);
            foreach (string v in versions)
            {
                List<object> list = ContentDb.List(root, v);
                for (int i = 0; i < list.Count; i++)
                {
                    Step s = Parse(list[i] as Dictionary<string, object>, out string error);
                    if (s == null) { Errors.Add($"{v} #{i + 1}: {error}"); continue; }
                    s.Version = v;
                    s.Index = i;
                    r.Add(s);
                }
            }
            foreach (string e in Errors) Log.Error("migrations " + e);
            return r;
        }

        private static bool IsInt(object o) => o is long || o is double d && d == Math.Floor(d);

        private static Step Parse(Dictionary<string, object> e, out string error)
        {
            error = null;
            if (e == null) { error = "not an object"; return null; }
            string kind = Array.Find(Kinds, e.ContainsKey);
            if (kind == null) { error = $"needs one of {string.Join("/", Kinds)}"; return null; }
            object id = e[kind];
            bool ints = Array.IndexOf(IntKinds, kind) >= 0;
            if (ints ? !IsInt(id) : !(id is string)) { error = $"{kind} must be {(ints ? "a number" : "a string")}"; return null; }
            var s = new Step { Kind = kind, Id = Convert.ToString(id, CultureInfo.InvariantCulture) };
            if (!e.TryGetValue("to", out s.To)) { error = "needs \"to\""; return null; }
            object to = s.To;
            bool ok = kind == "item" ? IsInt(to) : ints ? to == null || IsInt(to) : to == null || to is string;
            if (!ok) { error = $"bad \"to\" for {kind}: {Json.Serialize(to)}"; return null; }
            return s;
        }

        internal static List<Step> After(string from)
        {
            string at = SaveVersion.Base(from, out int applied);
            var r = new List<Step>();
            string first = null;
            foreach (Step s in All())
            {
                if (SaveVersion.Compare(s.Version, at) <= 0) continue;
                if (s.Version != SaveVersion.Next && SaveVersion.Compare(s.Version, SaveVersion.Current) > 0) continue;
                first = first ?? s.Version;
                if (s.Version == first && s.Index < applied) continue;
                r.Add(s);
            }
            return r;
        }

        private static IEnumerable<Step> Retired(IEnumerable<int> types)
        {
            Recipe.EnsureLoaded();
            HashSet<int> ok = Recipe.Obtainable;
            if (ok == null) yield break;
            foreach (int t in new HashSet<int>(types))
                if (t > 0 && (t >= RwItems.FirstId ? ItemDef.Get(t) == null : !ok.Contains(t)))
                    yield return new Step { Kind = "item", Id = t.ToString(CultureInfo.InvariantCulture), To = "coins", Version = "auto" };
        }

        private static bool Try(Step s, Action a)
        {
            try { a(); return true; }
            catch (Exception e) { Log.Error($"migrations {s.Version} #{s.Index + 1} ({s.Kind} {s.Id}) failed, skipped: {e}"); return false; }
        }


        internal static List<string> Character(CharacterData c)
        {
            List<Step> steps = After(c.SavedBy);
            PlayerInventory inv = c.Inventory == null ? null : InventorySave.Decode(c.Inventory);
            if (inv != null && SaveVersion.Compare(c.SavedBy, SaveVersion.Stamp) < 0)
            {
                var types = new List<int>();
                EachSlot(inv, it => { if (it != null) types.Add(it.Type); return it; });
                steps.AddRange(Retired(types));
            }
            if (steps.Count == 0) return null;
            var notes = new List<string>();
            if (inv != null && steps.Exists(s => s.Kind == "item"))
            {
                long refund = 0;
                foreach (Step s in steps)
                    if (s.Kind == "item")
                    {
                        string before = InventorySave.Encode(inv);
                        int noted = notes.Count;
                        long r = 0;
                        if (!Try(s, () => r = MapSlots(inv, s, notes))) { inv = InventorySave.Decode(before); notes.RemoveRange(noted, notes.Count - noted); }
                        else refund += r;
                    }
                if (refund > 0 && !Npcs.Coins.Earn(inv, refund))
                {
                    c.PendingCoins += refund;
                    notes.Add(Lang.Get("save.note.refundPending", "coins", Npcs.Coins.Text(refund)));
                }
                c.Inventory = InventorySave.Encode(inv);
            }
            Log.Info($"character {c.Id}: migrated {c.SavedBy} -> {SaveVersion.Stamp}, {notes.Count} change(s)");
            return notes;
        }

        private static long Refund(Step s, int prefix) => Math.Max(1, (Prefixes.Apply(ItemDef.Get(s.IdInt), (byte)prefix)?.Value ?? 0) / 5);

        private static void EachSlot(PlayerInventory inv, Func<ItemStack, ItemStack> map)
        {
            var arrays = new List<ItemStack[]> { inv.Slots, inv.Armor, inv.Accessories, inv.VanityArmor, inv.VanityAccessories, inv.Misc };
            foreach (PlayerInventory.Outfit o in inv.Outfits) arrays.AddRange(new[] { o.Armor, o.Accessories, o.VanityArmor, o.VanityAccessories });
            foreach (ItemStack[] a in arrays)
                for (int i = 0; i < a.Length; i++) a[i] = map(a[i]);
            inv.Mouse = map(inv.Mouse);
            inv.Trash = map(inv.Trash);
        }

        private static long MapSlots(PlayerInventory inv, Step s, List<string> notes)
        {
            int id = s.IdInt, count = 0, overflow = 0;
            long refund = 0;
            ItemStack first = null;
            ItemStack Map(ItemStack it)
            {
                if (it == null || it.Type != id) return it;
                count += it.Stack;
                if (s.Coins)
                {
                    refund += Refund(s, it.Prefix) * it.Stack;
                    return null;
                }
                int max = Math.Max(1, ItemDef.Get(s.ToInt)?.MaxStack ?? it.Stack);
                var r = new ItemStack(s.ToInt, Math.Min(it.Stack, max)) { Favorited = it.Favorited };
                if (Prefixes.Valid(r.Base, it.Prefix)) r.Prefix = it.Prefix;
                overflow += it.Stack - r.Stack;
                first = first ?? r;
                return r;
            }
            EachSlot(inv, Map);
            if (overflow > 0)
            {
                int left = inv.Add(s.ToInt, overflow);
                if (left > 0) first.Stack += left;
            }
            if (count > 0) notes.Add(ItemNote(s, count));
            return refund;
        }

        private static string ItemNote(Step s, int count, bool inWorld = false)
        {
            string name = UI.UiStrings.Name(new ItemStack(s.IdInt)), w = inWorld ? "World" : "";
            return s.Coins ? Lang.Get("save.note.refunded" + w, "count", count, "name", name)
                : Lang.Get("save.note.replaced" + w, "count", count, "name", name, "to", UI.UiStrings.Name(new ItemStack(s.ToInt)));
        }


        internal static void World(SaveState save, bool fresh)
        {
            var notes = new List<string>();
            Migrate(save.unrecognizedSaveStrings, "<svB>", fresh, (l, steps) => MigrateState(l, steps, notes));
            Migrate(save.deathPersistentSaveData.unrecognizedSaveStrings, "<dpB>", fresh, (l, steps) =>
            {
                foreach (Step s in steps) Try(s, () => SaveFlags.Remap(l, true, KeyMap(s)));
            });
            if (notes.Count > 0) UI.TerraChat.Add(Lang.Get("save.worldUpdated", "notes", string.Join(Lang.Get("save.noteSep"), notes.ToArray())), new UnityEngine.Color(1f, 0.85f, 0.4f));
        }

        internal static void PartVersions(string sav, out string state, out string deathPersistent)
        {
            state = Marker(sav, "svB");
            deathPersistent = Marker(sav, "dpB");
        }

        private static string Marker(string sav, string sep)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(sav ?? "", VersionKey + "(?:<|&lt;)" + sep + "(?:>|&gt;)([0-9.+]+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static void Migrate(List<string> strings, string sep, bool fresh, Action<List<string>, List<Step>> apply)
        {
            string key = VersionKey + sep;
            string at = strings.Find(e => e.StartsWith(key))?.Substring(key.Length) ?? (fresh ? SaveVersion.Stamp : SaveVersion.Oldest);
            if (SaveVersion.TooNew(at)) { Log.Error($"world save part {sep} is from {at}, newer than {SaveVersion.Stamp}; not migrated"); return; }
            List<Step> steps = After(at);
            if (SaveVersion.Compare(at, SaveVersion.Stamp) < 0)
            {
                apply(strings, steps);
                Log.Info($"world save part {sep}: migrated {at} -> {SaveVersion.Stamp}, {steps.Count} step(s)");
            }
            strings.RemoveAll(e => e.StartsWith(key));
            strings.Add(key + SaveVersion.Stamp);
        }

        private static void MigrateState(List<string> strings, List<Step> steps, List<string> notes)
        {
            foreach (Step s in steps) Try(s, () => SaveFlags.Remap(strings, false, KeyMap(s)));
            var counts = new Dictionary<Step, int>();
            Rewrite(strings, RoomStore.Key, RoomRecord.Decode, r => r.Encode(), rooms =>
            {
                foreach (Step s in WithRetired(steps, rooms)) Try(s, () => MapRooms(rooms, s, counts));
            });
            Rewrite(strings, RoomStore.ShelfKey, RoomRecord.Decode, r => r.Encode(), shelf =>
            {
                foreach (Step s in WithRetired(steps, shelf))
                    Try(s, () =>
                    {
                        var mapped = new List<RoomRecord>();
                        foreach (RoomRecord r in shelf)
                        {
                            var one = new List<RoomRecord> { r };
                            MapRooms(one, s, new Dictionary<Step, int>());
                            mapped.AddRange(one);
                        }
                        shelf.Clear();
                        shelf.AddRange(mapped.FindAll(r => r.HasTerrain));
                    });
            });
            Rewrite(strings, NpcWorld.Key, Resident.Decode, r => r.Encode(), residents =>
            {
                foreach (Step s in steps) Try(s, () => MapResidents(residents, s));
            });
            foreach (var kv in counts) notes.Add(ItemNote(kv.Key, kv.Value, true));
        }

        private static List<Step> WithRetired(List<Step> steps, List<RoomRecord> rooms)
        {
            var types = new List<int>();
            foreach (RoomRecord r in rooms)
            {
                foreach (RoomRecord.Drop d in r.Drops) types.Add(d.Type);
                foreach (RoomRecord.Furniture f in r.Furnitures)
                {
                    types.Add(f.Item);
                    if (f.Chest != null)
                        foreach (ItemStack it in Chests.Decode(f.Chest, out _))
                            if (it != null) types.Add(it.Type);
                }
            }
            var all = new List<Step>(steps);
            all.AddRange(Retired(types));
            return all;
        }

        private static void Rewrite<T>(List<string> strings, string key, Func<string, T> decode, Func<T, string> encode, Action<List<T>> edit) where T : class
        {
            string head = key + "<svB>";
            var items = new List<T>();
            var raw = new List<string>();
            foreach (string e in strings)
                if (e.StartsWith(head))
                {
                    T t = decode(e.Substring(head.Length));
                    if (t != null) items.Add(t);
                    else raw.Add(e);
                }
            if (items.Count == 0) return;
            edit(items);
            strings.RemoveAll(e => e.StartsWith(head) && !raw.Contains(e));
            foreach (T t in items) strings.Add(head + encode(t));
        }

        private static SaveFlags.KeyMap KeyMap(Step s)
        {
            switch (s.Kind)
            {
                case "key":
                    bool prefix = s.Id.EndsWith("*");
                    string src = s.Id.TrimEnd('*'), dst = s.ToStr?.TrimEnd('*');
                    return (string k, ref string v) => !(prefix ? k.StartsWith(src) : k == src) ? k : dst == null ? null : dst + k.Substring(src.Length);
                case "monster":
                    return ById(SaveKeys.Ref.Monster, s);
                case "boss":
                    return ById(SaveKeys.Ref.Boss, s);
                case "room":
                    return (string k, ref string v) =>
                    {
                        SaveKeys.Entry e = SaveKeys.Of(k);
                        switch (e?.Ref)
                        {
                            case SaveKeys.Ref.Room:
                                return k != e.Pattern + s.Id ? k : s.Delete ? null : e.Pattern + s.ToStr;
                            case SaveKeys.Ref.RoomValue:
                                if (v == null || !v.StartsWith(s.Id + ",")) return k;
                                if (s.Delete) return null;
                                v = s.ToStr + v.Substring(s.Id.Length);
                                return k;
                            case SaveKeys.Ref.RoomList:
                                if (v == null) return k;
                                var rooms = new List<string>(v.Split(','));
                                int i = rooms.IndexOf(s.Id);
                                if (i >= 0)
                                {
                                    if (s.Delete) rooms.RemoveAt(i);
                                    else rooms[i] = s.ToStr;
                                    v = string.Join(",", rooms.ToArray());
                                }
                                return k;
                        }
                        return k;
                    };
                default:
                    return (string k, ref string v) => k;
            }
        }

        private static SaveFlags.KeyMap ById(SaveKeys.Ref kind, Step s) => (string k, ref string v) =>
        {
            SaveKeys.Entry e = SaveKeys.Of(k);
            return e?.Ref != kind || k != e.Pattern + s.Id ? k : s.Delete ? null : e.Pattern + s.ToStr;
        };

        private static void MapRooms(List<RoomRecord> rooms, Step s, Dictionary<Step, int> counts)
        {
            switch (s.Kind)
            {
                case "room":
                    RoomRecord old = rooms.Find(r => r.Name == s.Id);
                    if (old == null) break;
                    rooms.Remove(old);
                    if (s.Delete) break;
                    if (rooms.Exists(r => r.Name == s.ToStr)) { Log.Error($"migrations: room {s.Id} -> {s.ToStr}, target already has a record; dropped the old one"); break; }
                    rooms.Add(RoomRecord.Decode(s.ToStr + old.Encode().Substring(old.Name.Length)));
                    break;
                case "item":
                    int id = s.IdInt, n = 0;
                    ItemDef to = s.Coins ? null : ItemDef.Get(s.ToInt);
                    foreach (RoomRecord r in rooms)
                    {
                        var drops = new List<RoomRecord.Drop>();
                        foreach (RoomRecord.Drop d in r.Drops)
                        {
                            if (d.Type != id) { drops.Add(d); continue; }
                            n += d.Stack;
                            drops.AddRange(Replace(s, d.Stack, d.Prefix, d.X, d.Y));
                        }
                        for (int i = r.Furnitures.Count - 1; i >= 0; i--)
                        {
                            RoomRecord.Furniture f = r.Furnitures[i];
                            if (f.Chest != null)
                            {
                                ItemStack[] items = Chests.Decode(f.Chest, out string name);
                                for (int k = 0; k < items.Length; k++)
                                {
                                    if (items[k]?.Type != id) continue;
                                    n += items[k].Stack;
                                    drops.AddRange(Replace(s, items[k].Stack, items[k].Prefix, f.X * TerraTiles.Tile, f.Y * TerraTiles.Tile));
                                    items[k] = null;
                                }
                                f.Chest = Chests.Encode(items, name);
                                r.Furnitures[i] = f;
                            }
                            if (f.Item != id) continue;
                            n++;
                            if (to?.Place != null)
                            {
                                f.Item = s.ToInt;
                                r.Furnitures[i] = f;
                                continue;
                            }
                            r.Furnitures.RemoveAt(i);
                            drops.AddRange(Replace(s, 1, 0, f.X * TerraTiles.Tile, f.Y * TerraTiles.Tile));
                            foreach (ItemStack it in Chests.Decode(f.Chest, out _))
                                if (it != null) drops.Add(new RoomRecord.Drop { Type = it.Type, Stack = it.Stack, X = f.X * TerraTiles.Tile, Y = f.Y * TerraTiles.Tile, Prefix = it.Prefix });
                        }
                        r.Drops.Clear();
                        r.Drops.AddRange(drops);
                    }
                    if (n > 0) counts[s] = n;
                    break;
                case "tile":
                case "wall":
                    int from = s.IdInt;
                    foreach (RoomRecord r in rooms)
                        foreach (Dictionary<int, int> cells in s.Kind == "wall" ? new[] { r.Walls } : new[] { r.Placed, r.Ropes })
                            foreach (int c in new List<int>(cells.Keys))
                                if (cells[c] == from)
                                {
                                    if (s.Delete) cells.Remove(c);
                                    else cells[c] = s.ToInt;
                                }
                    break;
            }
        }

        private static IEnumerable<RoomRecord.Drop> Replace(Step s, int stack, int prefix, int x, int y)
        {
            if (!s.Coins)
            {
                ItemDef to = ItemDef.Get(s.ToInt);
                int max = Math.Max(1, to?.MaxStack ?? stack);
                for (int left = stack; left > 0; left -= max)
                    yield return new RoomRecord.Drop { Type = s.ToInt, Stack = Math.Min(left, max), X = x, Y = y, Prefix = Prefixes.Valid(to, prefix) ? prefix : 0 };
                yield break;
            }
            long copper = Refund(s, prefix) * stack;
            for (int t = 0; t < 4 && copper > 0; t++)
            {
                long n = t == 3 ? copper : copper % 100;
                copper = t == 3 ? 0 : copper / 100;
                for (; n > 0; n -= 9999) yield return new RoomRecord.Drop { Type = 71 + t, Stack = (int)Math.Min(n, 9999), X = x, Y = y };
            }
        }

        private static void MapResidents(List<Resident> residents, Step s)
        {
            switch (s.Kind)
            {
                case "npc":
                    if (s.Delete || residents.Exists(r => r.Id == s.ToStr)) residents.RemoveAll(r => r.Id == s.Id);
                    else foreach (Resident r in residents) if (r.Id == s.Id) r.Id = s.ToStr;
                    break;
                case "room":
                    foreach (Resident r in residents)
                    {
                        if (r.Room != s.Id) continue;
                        r.Room = s.ToStr;
                        if (s.Delete) { r.HomeX = r.HomeY = -1; r.X = r.Y = -1f; }
                    }
                    break;
            }
        }
    }
}
