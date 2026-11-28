using System;
using System.Collections.Generic;
using System.Globalization;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.UI;
using RwTerraria.WorldSys;
using UnityEngine;
using Random = UnityEngine.Random;

namespace RwTerraria.City
{
    internal sealed class Ware
    {
        internal ItemStack Stack;
        internal int Stock;
        internal bool Sale;
        internal bool Blank;
    }

    // 摊位的买卖和作坊产出，每房间的账存在 shop:<房间>。
    internal static class Shop
    {
        private const int MaxCatchUp = 8, FlashTicks = 30, MaxMarks = 40;
        private const string DonatedKey = "scavTip";
        internal const int Misc = -1, Forge = -2;

        private sealed class Book
        {
            internal long Credit;
            internal int Cycle = -1, FlashUntil, Forged = -1;
            internal string Written;
            internal Ware Flashing;
            internal readonly List<Ware> Stall = new List<Ware>(), Works = new List<Ware>();
            internal string[] SavedStall = new string[0], SavedWorks = new string[0];
        }

        private static readonly GameTable<Room, Book> Books = new GameTable<Room, Book>();
        private static readonly GameTable<DecorItem, Ware> Wares = new GameTable<DecorItem, Ware>();

        private static Dictionary<string, object> Cfg => ContentDb.Obj(ContentDb.Game, "scavShop");
        private static float Num(string key, float def) => ContentDb.Float(Cfg, key, def);
        private static string Key(Room room) => "shop:" + room.abstractRoom.name;

        internal static Ware Of(DecorItem i) => Wares.TryGetValue(i, out Ware w) ? w : null;

        private static List<KeyValuePair<int, float>> Pool(Room room, int source)
        {
            List<object> list = null;
            if (source == Forge) list = ContentDb.List(Cfg, "forge");
            else
                foreach (object o in ContentDb.List(Cfg, "zones"))
                {
                    if (!(o is Dictionary<string, object> z)) continue;
                    bool here = Array.Exists(ContentDb.Strs(z, "rooms"), r => string.Equals(r, room.abstractRoom.name, StringComparison.OrdinalIgnoreCase));
                    if (list == null || here) list = ContentDb.List(z, "pool");
                    if (here) break;
                }
            var pool = new List<KeyValuePair<int, float>>();
            foreach (object o in list ?? new List<object>())
                if (o is Dictionary<string, object> e) pool.Add(new KeyValuePair<int, float>(ContentDb.Int(e, "item", 0), ContentDb.Float(e, "weight", 1f)));
            return pool;
        }

        private static int Pick(List<KeyValuePair<int, float>> pool, double roll)
        {
            float total = 0f;
            foreach (KeyValuePair<int, float> e in pool) total += e.Value;
            double pick = roll * total;
            int item = 0;
            foreach (KeyValuePair<int, float> e in pool)
            {
                item = e.Key;
                if ((pick -= e.Value) < 0) break;
            }
            return item;
        }

        private static bool Make(Room room, Book book)
        {
            Ware made = book.Works.Find(w => w.Stack == null);
            int item = made != null ? Pick(Pool(room, Forge), Chance(room, "forge:" + book.Cycle + ":" + book.Works.IndexOf(made))) : 0;
            if (item != 0) made.Stack = new ItemStack(item);
            return item != 0;
        }

        internal static bool CanForge(Room room) => Books.TryGetValue(room, out Book book) && book.Forged != book.Cycle && book.Works.Exists(w => w.Stack == null);

        internal static bool Forged(Room room)
        {
            if (!CanForge(room) || !Books.TryGetValue(room, out Book book) || !Make(room, book)) return false;
            book.Forged = book.Cycle;
            Changed(room);
            return true;
        }

        private static int Roll(Room room, Book book)
        {
            int seed = book.Cycle * 7919, n = 0;
            foreach (char ch in room.abstractRoom.name) seed = seed * 31 + ch;
            var rng = new System.Random(seed);
            var taken = new HashSet<int> { 0 };
            foreach (Ware w in book.Stall)
            {
                if (w.Stock >= 0) continue;
                List<KeyValuePair<int, float>> pool = Pool(room, w.Stock), left = pool.FindAll(e => !taken.Contains(e.Key));
                int item = Pick(left.Count > 0 ? left : pool, rng.NextDouble());
                w.Stack = item != 0 ? new ItemStack(item) : null;
                w.Blank = w.Stack?.Base == null;
                taken.Add(item);
                n++;
            }
            return n;
        }

        private static readonly long[] Ladder = Rungs();

        private static long[] Rungs()
        {
            var l = new List<long>();
            for (long unit = 100; unit <= 1000000; unit *= 100)
                for (int n = 1; n <= 40; n += n < 10 ? 1 : 10) l.Add(n * unit);
            return l.ToArray();
        }

        private static int Rung(long v)
        {
            int best = 0;
            for (int i = 1; i < Ladder.Length; i++)
                if (Math.Abs(Ladder[i] - v) <= Math.Abs(Ladder[best] - v)) best = i;
            return best;
        }

        internal static long Worth(ItemStack s)
        {
            Dictionary<string, object> table = ContentDb.Obj(Cfg, "items");
            string type = s.Type.ToString(CultureInfo.InvariantCulture);
            return ContentDb.Has(table, type) ? Math.Max(1, (long)(ContentDb.Int(table, type, 0) * Num("resale", 0.2f))) : s.Def?.Value ?? 0;
        }

        internal static long Tag(Ware w)
        {
            if (w.Stack == null || !w.Sale) return 0;
            return Ladder[Rung(ContentDb.Int(ContentDb.Obj(Cfg, "items"), w.Stack.Type.ToString(CultureInfo.InvariantCulture), w.Stack.Def?.Value ?? 0))];
        }

        internal static int Marks(Room room)
        {
            long tally = Math.Max(1, (long)Num("tally", 500f));
            return Books.TryGetValue(room, out Book b) ? (int)Math.Min(MaxMarks, (b.Credit + tally - 1) / tally) : 0;
        }

        internal static bool Flashing(Room room, Ware w) => Books.TryGetValue(room, out Book b) && b.Flashing == w;

        private static float Chance(Room room, string what) => WorldGen.Hash(WorldGen.Seed(room.game), room.abstractRoom.name + ":" + what) / (float)int.MaxValue;

        internal static void Tick(Room room, CityDecor.RoomDecor d)
        {
            if (!Books.TryGetValue(room, out Book b)) return;
            if (b.Written != SaveFlags.Value(room.game, Key(room)))
            {
                Books.Remove(room);
                Bind(room, d.Built.FindAll(d.Ready.Contains));
                d.Dirty = true;
                return;
            }
            if (Settlement.Fallen(room.game) && CityDecor.ShowStage == 0 && (b.Stall.Exists(Stocked) || b.Works.Exists(Stocked)))
            {
                foreach (Ware w in b.Stall) w.Stack = null;
                foreach (Ware w in b.Works) w.Stack = null;
                Changed(room);
            }
            if (b.Flashing == null || room.game.clock < b.FlashUntil) return;
            b.Flashing = null;
            d.Dirty = true;
        }

        private static bool Stocked(Ware w) => w.Stack != null;

        private static bool Real(ItemStack s) => s?.Base?.Rw?.Object != null;

        internal static bool Stocked(DecorItem i) => Real(Of(i)?.Stack);

        internal static PhysicalObject Spawn(Room room, DecorItem i)
        {
            ItemStack s = Of(i).Stack;
            PhysicalObject o = RwItems.SpawnObject(room, s.Base.Rw, CityDecor.HangPoint(i), s.Data);
            if (o != null) o.CollideWithObjects = false;
            return o;
        }

        internal static void Lost(Room room, DecorItem i, PhysicalObject o)
        {
            if (!(Of(i) is Ware w) || w.Stack == null) return;
            Player thief = w.Sale && o.grabbedBy.Count > 0 ? o.grabbedBy[0].grabber as Player : null;
            w.Stack = null;
            o.CollideWithObjects = true;
            o.abstractPhysicalObject.destroyOnAbstraction = false;
            if (thief != null) RwPickup.Theft(thief, o);
            Changed(room);
        }

        internal static void Bind(Room room, List<BuildingItem> built)
        {
            Book book = null;
            bool fresh = false, works = false;
            int stallAt = 0, worksAt = 0;
            foreach (BuildingItem b in built)
            {
                bool stall = b.Kind == "stall" || b.Kind == "emporium";
                if (!stall && b.Kind != "workshop") continue;
                book = book ?? Books.GetValue(room, Load);
                List<Ware> list = stall ? book.Stall : book.Works;
                string[] saved = stall ? book.SavedStall : book.SavedWorks;
                int k = stall ? stallAt : worksAt;
                foreach (DecorItem i in b.Decor)
                {
                    if (i.Kind != "ware") continue;
                    if (k == list.Count)
                    {
                        fresh |= stall && k >= saved.Length;
                        works |= !stall && saved.Length == 0;
                        list.Add(Decode(k < saved.Length ? saved[k] : ""));
                    }
                    Ware w = list[k++];
                    w.Stock = i.Stock;
                    w.Sale = stall;
                    Wares.Remove(i);
                    Wares.Add(i, w);
                }
                if (stall) stallAt = k; else worksAt = k;
            }
            if (book == null) return;
            int now = Stages.Cycle(room.game);
            if (book.Cycle < 0) book.Cycle = now;
            if (fresh) Roll(room, book);
            if (works && book.Works.TrueForAll(w => w.Stack == null)) Make(room, book);
            if (now == book.Cycle) return;
            for (int n = Math.Min(now - book.Cycle, MaxCatchUp); n > 0; n--) Advance(room);
            book.Cycle = now;
            Save(room, book);
        }

        internal static void Advance(Room room)
        {
            Book book = Books.GetValue(room, Load);
            if (book.Stall.Count + book.Works.Count == 0 || Settlement.Fallen(room.game)) return;
            book.Cycle++;
            Roll(room, book);
            bool made = Make(room, book);
            Changed(room);
            CityDecor.For(room).Unchecked = true;
        }

        private static Rect Box(CityDecor.RoomDecor d, DecorItem i)
        {
            if (d.Hung.TryGetValue(i, out PhysicalObject o)) return RwPickup.Box(o, 1f);
            Vector2 at = CityDecor.HangPoint(i);
            return new Rect(at.x - 9f, at.y - 9f, 18f, 18f);
        }

        private static DecorItem Find(Player p, Vector2 mouse, bool reach)
        {
            Room room = p.room;
            if (room == null || !Books.TryGetValue(room, out _) || !CityDecor.TryGet(room, out CityDecor.RoomDecor d)) return null;
            DecorItem best = null;
            float bestD = float.MaxValue;
            foreach (DecorItem i in d.Items)
            {
                if (i.Kind != "ware" || !(Of(i) is Ware w) || w.Stack == null) continue;
                Rect box = Box(d, i);
                float dist = Vector2.Distance(box.center, mouse);
                if (dist >= bestD || !new Rect(box.x - 3f, box.y - 3f, box.width + 6f, box.height + 6f).Contains(mouse)) continue;
                if (reach && !PipeInteract.InReach(p, room.GetTilePosition(box.center))) continue;
                best = i;
                bestD = dist;
            }
            return best;
        }

        private static bool Tradable(PlayerInventory inv) =>
            inv.Held is ItemStack s && !PlayerInventory.IsCoin(s.Type) && !(s.Favorited && inv.Mouse == null) && Worth(s) > 0;

        private static Scavenger MerchantAt(Player p, Vector2 mouse) =>
            Residents.Merchant(p.room) is Scavenger m && Custom.DistLess(mouse, m.mainBodyChunk.pos, 28f) && Custom.DistLess(p.mainBodyChunk.pos, m.mainBodyChunk.pos, 110f) ? m : null;

        internal static bool Takes(Player p, Vector2 mouse) => Find(p, mouse, true) != null;

        internal static Rect? HoverBox(Player p, Vector2 mouse)
        {
            DecorItem i = Find(p, mouse, true);
            return i != null && CityDecor.TryGet(p.room, out CityDecor.RoomDecor d) ? Box(d, i) : (Rect?)null;
        }

        internal static bool Take(Player p, Vector2 mouse)
        {
            DecorItem i = Find(p, mouse, true);
            if (i == null) return false;
            Room room = p.room;
            Book book = Books.GetValue(room, Load);
            Ware w = Of(i);
            PlayerInventory inv = PlayerInventory.For(p);
            long price = Tag(w), credit = Math.Min(book.Credit, price), coins = Coins.Available(inv);
            Scavenger merchant = Residents.Merchant(room);
            if (price > 0 && (merchant == null || coins < price - credit))
            {
                book.Flashing = w;
                book.FlashUntil = room.game.clock + FlashTicks;
                CityDecor.For(room).Dirty = true;
                return true;
            }
            if (!Coins.Spend(inv, price - credit)) return true;
            if (price > 0) Audio.TerraSound.PlayUi(Audio.TerraSoundID.Coins);
            Send(p, Op.Buy, i, (int)(price - credit), null);
            return true;
        }

        internal static bool TryUse(Player p, PlayerInventory inv)
        {
            Room room = p.room;
            if (!TerraInput.Pressed(TerraAction.UseItem) || !Books.TryGetValue(room, out _) || !Tradable(inv)) return false;
            ItemStack held = inv.Held.Copy(1);
            Scavenger m = MerchantAt(p, TerraInput.MouseRoom(room.game.cameras[0]));
            if (m == null) return false;
            inv.ConsumeHeld();
            TerraInput.Consume(TerraAction.UseItem);
            long credit = Credit(held);
            PopupText.Message(room, m.mainBodyChunk.pos + new Vector2(0f, 30f), Lang.Get("shop.credited", "credit", Coins.Text(credit)), Coins.Color(credit));
            Send(p, Op.Barter, null, 0, held);
            return true;
        }

        private static long Credit(ItemStack s) => Math.Max(1, (long)(Worth(s) * Num("barterScale", 0.5f)));

        internal enum Op { Buy, Barter }

        // 货位号：店的第 k 个为 k，作坊的为 ~k
        private static int Slot(Book b, Ware w) => b.Stall.Contains(w) ? b.Stall.IndexOf(w) : ~b.Works.IndexOf(w);

        private static Ware At(Book b, int slot) =>
            slot >= 0 ? (slot < b.Stall.Count ? b.Stall[slot] : null) : (~slot < b.Works.Count ? b.Works[~slot] : null);

        // 联机时账只由房间控制者改
        private static void Send(Player p, Op op, DecorItem i, int paid, ItemStack item)
        {
            Room room = p.room;
            Book b = Books.GetValue(room, Load);
            int slot = i == null ? 0 : Slot(b, Of(i));
            string seen = i == null ? "" : Code(Of(i));
            if (!Online.OnlineModule.OwnsRoom(room))
            {
                Online.OnlineModule.ShopRequest(room, (int)op, slot, seen, paid, item?.Encode() ?? "");
                return;
            }
            Apply(room, op, slot, seen, paid, item, out long coins, out ItemStack give);
            if (give != null && i != null && op == Op.Buy && CityDecor.For(room).Hung.TryGetValue(i, out PhysicalObject o) && RwPickup.Pickup(p, o)) give = null;
            WorldItem.Receive(p, coins, give);
        }

        internal static void Apply(Room room, Op op, int slot, string seen, int paid, ItemStack item, out long coins, out ItemStack give)
        {
            coins = paid;
            give = item;
            Book b = Books.GetValue(room, Load);
            Ware w = op == Op.Barter ? null : At(b, slot);
            if (op != Op.Barter && (w == null || Code(w) != seen)) return;
            Scavenger m = Residents.Merchant(room);
            switch (op)
            {
                case Op.Buy:
                    long price = Tag(w), credit = Math.Min(b.Credit, price);
                    if (paid != price - credit || price > 0 && m == null) return;
                    b.Credit -= credit;
                    coins = 0;
                    give = w.Stack.Copy(1);
                    w.Stack = null;
                    break;
                case Op.Barter:
                    if (m == null) return;
                    b.Credit += Credit(item);
                    if (Real(item) && Array.Exists(m.grasps, g => g == null)) m.PickUpAndPlaceInInventory(RwItems.SpawnObject(room, item.Base.Rw, m.mainBodyChunk.pos, item.Data));
                    give = null;
                    break;
            }
            Changed(room);
        }

        internal static List<TipLine> Tip(Player p, Vector2 mouse)
        {
            if (p.room == null || !Books.TryGetValue(p.room, out Book book)) return null;
            var tip = new List<TipLine>();
            TipLine Money(string key, long v) => new TipLine(Lang.Get(key, "coins", Coins.Text(v)), Coins.Color(v));
            if (Find(p, mouse, false) is DecorItem i)
            {
                Ware w = Of(i);
                tip.Add(new TipLine(UiStrings.Name(w.Stack)));
                if (Tag(w) > 0) tip.Add(Money("shop.price", Tag(w)));
                if (Tag(w) > 0 && book.Credit > 0) tip.Add(Money("shop.credit", book.Credit));
            }
            else if (MerchantAt(p, mouse) != null)
            {
                tip.Add(new TipLine(Lang.Get("shop.merchant")));
                if (book.Credit > 0) tip.Add(Money("shop.credit", book.Credit));
            }
            return tip.Count > 0 ? tip : null;
        }

        internal static string Describe(Room room)
        {
            Book b = Books.GetValue(room, Load);
            string stall = string.Join(" ", b.Stall.ConvertAll(w => w.Stack == null ? "-" : w.Stack.Type.ToString()).ToArray());
            return $"credit {b.Credit}, stall [{stall}], workshop {b.Works.FindAll(w => w.Stack != null).Count}/{b.Works.Count}";
        }

        private static float Donated(RainWorldGame game)
        {
            string[] s = (SaveFlags.Value(game, DonatedKey) ?? "").Split(';');
            return s.Length == 2 && s[0] == Stages.Cycle(game).ToString(CultureInfo.InvariantCulture) && float.TryParse(s[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float used) ? used : 0f;
        }

        internal static int Donatable(Player p, int coinType)
        {
            float per = Num("coinLike", 0f) * Coins.Value(coinType) / 10000f;
            return p.room?.world.name != "LC" || per <= 0f ? 0 : Mathf.CeilToInt((Num("coinLikeCap", 0f) - Donated(p.room.game)) / per - 0.001f);
        }

        internal static void Donate(Player p, Scavenger s, int coinType, int count)
        {
            Room room = p.room;
            float used = Donated(room.game), gain = Math.Min(Num("coinLike", 0f) * Coins.Value(coinType) * count / 10000f, Num("coinLikeCap", 0f) - used);
            room.game.session.creatureCommunities.InfluenceLikeOfPlayer(CreatureCommunities.CommunityID.Scavengers, room.world.RegionNumber, p.playerState.playerNumber, gain, 0.75f, 0f);
            SaveFlags.SetValue(room.game, DonatedKey, Stages.Cycle(room.game).ToString(CultureInfo.InvariantCulture) + ";" + (used + gain).ToString(CultureInfo.InvariantCulture));
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.CoinPickup);
            PopupText.Message(room, s.mainBodyChunk.pos + new Vector2(0f, 30f), Lang.Get("shop.donated"), Coins.Color(Coins.Value(coinType) * count));
        }

        private static void Changed(Room room)
        {
            Save(room, Books.GetValue(room, Load));
            CityDecor.For(room).Dirty = true;
        }

        // 周期;赊账;店的货位;作坊货位。货位用 | 分隔：空串为空位，s,物品号 现货；
        private static void Save(Room room, Book b)
        {
            if (!Online.OnlineModule.OwnsRoom(room)) return;
            string Slots(List<Ware> l, string[] saved)
            {
                List<string> s = l.ConvertAll(Code);
                for (int k = s.Count; k < saved.Length; k++) s.Add(saved[k]);
                return string.Join("|", s.ToArray());
            }
            SaveFlags.SetValue(room.game, Key(room), b.Written = $"{b.Cycle};{b.Credit};{Slots(b.Stall, b.SavedStall)};{Slots(b.Works, b.SavedWorks)}");
        }

        private static string Code(Ware w) => w.Stack == null ? "" : "s," + w.Stack.Type;

        private static Book Load(Room room)
        {
            var b = new Book { Written = SaveFlags.Value(room.game, Key(room)) };
            string[] p = (b.Written ?? "").Split(';');
            if (p.Length < 4) return b;
            int.TryParse(p[0], out b.Cycle);
            long.TryParse(p[1], out b.Credit);
            if (p[2].Length > 0) b.SavedStall = p[2].Split('|');
            if (p[3].Length > 0) b.SavedWorks = p[3].Split('|');
            return b;
        }

        private static Ware Decode(string s)
        {
            var w = new Ware();
            string[] p = s.Split(',');
            if (p[0] == "s") w.Stack = p.Length > 1 && int.TryParse(p[1], out int type) ? new ItemStack(type) : null;
            return w;
        }
    }
}
