using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.City
{
    internal sealed class DecorItem
    {
        internal string Kind = "post", Item = "Spear";
        internal float X, Y;
        internal int Stage = 1, Depth = 4, W = 60, Variant;
        internal bool Flip, Lit;
        internal BuildingItem Owner;
        internal int Stock;
        internal float Tilt;
        internal bool Temp;
        internal Rect Bounds;

        internal static DecorItem Read(Dictionary<string, object> d) => new DecorItem
        {
            Kind = ContentDb.Str(d, "kind", "post"), Item = ContentDb.Str(d, "item", "Spear"),
            X = ContentDb.Float(d, "x", 0f), Y = ContentDb.Float(d, "y", 0f),
            Stage = ContentDb.Int(d, "stage", 1), Depth = ContentDb.Int(d, "depth", 4), W = ContentDb.Int(d, "w", 60), Variant = ContentDb.Int(d, "variant", 0),
            Flip = ContentDb.Bool(d, "flip"), Lit = ContentDb.Bool(d, "lit"),
        };
    }

    // 拾荒者城市的显示：按聚落进度挂装饰、建建筑、显示工地。
    internal static partial class CityDecor
    {
        internal static int ShowStage;

        internal sealed class RoomDecor
        {
            internal readonly List<DecorItem> Items = new List<DecorItem>();
            internal readonly List<BuildingItem> Buildings = new List<BuildingItem>();
            internal readonly List<BuildingItem> Built = new List<BuildingItem>();
            internal readonly HashSet<BuildingItem> Ready = new HashSet<BuildingItem>();
            internal BuildingItem Site;
            internal int SiteTiles, SiteDecor, SiteEarned;
            internal readonly Dictionary<DecorItem, PhysicalObject> Hung = new Dictionary<DecorItem, PhysicalObject>();
            internal readonly HashSet<DecorItem> Taken = new HashSet<DecorItem>();
            internal readonly HashSet<DecorItem> Detached = new HashSet<DecorItem>();
            internal DecorView View;
            internal bool Dirty = true;
            internal bool Unchecked;
            internal int Stage;
            internal string DecorDamage="";
        }

        private static readonly GameTable<Room, RoomDecor> Rooms = new GameTable<Room, RoomDecor>();

        internal static void Enable()
        {
            Treasury.Enable();
            On.Room.Loaded += (orig, self) =>
            {
                orig(self);
                if (self.game != null && Shown(self)) Sync(self);
            };
            On.Room.Update += (orig, self) =>
            {
                orig(self);
                if (Rooms.TryGetValue(self, out RoomDecor d))
                    foreach (KeyValuePair<DecorItem, PhysicalObject> kv in d.Hung) DecorView.Pin(kv.Key, kv.Value);
            };
            // 拾荒者手里的零分物会一直想换掉，零分物也会被就近选中，所以拿挂件那一下也拦
            On.ScavengerAI.CollectScore_PhysicalObject_bool += (orig, self, obj, weaponFiltered) => Fixed(self.scavenger.room, obj) || Residents.IsScrap(obj) && obj.grabbedBy.Count == 0 ? 0 : orig(self, obj, weaponFiltered);
            On.Scavenger.PickUpAndPlaceInInventory += (orig, self, obj, lethalityBypass) =>
            {
                if (!Fixed(self.room, obj)) orig(self, obj, lethalityBypass);
            };
        }

        internal static string FileOf(Room room) => "city/" + room.abstractRoom.name.ToUpperInvariant() + ".json";

        private static readonly Dictionary<string, Dictionary<string, object>> Files = new Dictionary<string, Dictionary<string, object>>();

        private static Dictionary<string, object> FileFor(Room room)
        {
            string f = FileOf(room);
            if (!Files.TryGetValue(f, out Dictionary<string, object> d)) Files[f] = d = ContentDb.Read(f);
            return d;
        }

        internal static RoomDecor For(Room room) => Rooms.GetValue(room, Load);
        internal static bool TryGet(Room room, out RoomDecor d) => Rooms.TryGetValue(room, out d);

        internal static Dictionary<string, object> LayoutOf(RainWorldGame game, string room, Dictionary<string, object> file)
        {
            var all = ContentDb.List(file, "layouts");
            if (all == null || all.Count == 0) return file;
            return all[WorldGen.Hash(WorldGen.Seed(game), room.ToUpperInvariant()) % all.Count] as Dictionary<string, object>;
        }

        private static RoomDecor Load(Room room)
        {
            var d = new RoomDecor();
            Dictionary<string, object> file = LayoutOf(room.game, room.abstractRoom.name, FileFor(room));
            foreach (object o in ContentDb.List(file, "items"))
                if (o is Dictionary<string, object> e) d.Items.Add(DecorItem.Read(e));
            foreach (object o in ContentDb.List(file, "buildings"))
                if (o is Dictionary<string, object> e) d.Buildings.Add(BuildingItem.Read(e));
            return d;
        }

        private static bool Shown(Room room) => ShowStage > 0 || FileFor(room) != null;
        internal static bool Shown(RoomDecor d, DecorItem i) => !d.Detached.Contains(i) && (i.Owner != null || i.Stage <= d.Stage);

        internal static void Sync(Room room, bool rebuild = false)
        {
            RoomDecor d = For(room);
            SyncBuildings(room, d, rebuild, false);
            BindUnits(room,d);
            d.Unchecked = true;
            if (d.View == null || d.View.slatedForDeletetion) room.AddObject(d.View = new DecorView(d));
            d.Dirty = true;
        }

        internal static void Advance(Room room)
        {
            if (!Rooms.TryGetValue(room, out RoomDecor d)) return;
            if (Structures.Freed(room))
            {
                Sync(room, true);
                return;
            }
            if (!SyncBuildings(room, d, false, true)) return;
            BindUnits(room,d);
            d.Unchecked = true;
            d.Dirty = true;
        }

        private static void Plan(Room room, RoomDecor d, List<BuildingItem> built, out BuildingItem site, out float done, HashSet<BuildingItem> ready)
        {
            site = null;
            done = 0f;
            if (ShowStage > 0)
            {
                foreach (int i in Settlement.Order(d.Buildings, room.abstractRoom.name))
                    if (Settlement.TierOf(d.Buildings[i].Kind) <= ShowStage) built.Add(d.Buildings[i]);
                ready.UnionWith(built);
                return;
            }
            if (!(Settlement.Of(room) is Settlement.Progress p)) return;
            for (int n = 0; n < p.Order.Count && p.Order[n] < d.Buildings.Count; n++)
            {
                BuildingItem b = d.Buildings[p.Order[n]];
                if (n < p.Built) built.Add(b);
                else if (n == p.Built && p.Site > 0f) { site = b; done = p.Site; }
                if (n < p.Ready && !Settlement.Closed(room, b.Bounds)) ready.Add(b);
            }
        }

        internal static int Pending(Room room) => Settlement.Repairs(room) + (Rooms.TryGetValue(room, out RoomDecor d) && d.Site != null ? d.SiteEarned - SiteShown(room, d) : 0);

        internal static bool NextIsRepair(Room room) => Settlement.Repairs(room) > 0;

        internal static void Repair(Room room)
        {
            if (!NextIsRepair(room)) return;
            RoomDecor d=For(room);
            IntVector2 t=default;bool found=false;
            var broken=Settlement.Broken(room);
            if(broken.Count>0){t=broken[0];Structures.Mend(room,t.x,t.y);Settlement.Mended(room,t);found=true;}
            else foreach(DecorItem i in d.Items)
                if(d.Detached.Contains(i)&&Settlement.BrokenDecor(room).Contains(DecorKey(i))&&CityCheck.Attached(room,d,i))
                {t=UnitAnchor(i);Settlement.MendDecor(room,DecorKey(i));d.Detached.Remove(i);found=true;break;}
            if(!found)return;
            BindUnits(room,d);d.Dirty=true;
            Items.TileSounds.PlaceTile(room, room.MiddleOfTile(t), 30);
        }

        internal static bool Breakable(Room room, int tx, int ty) =>
            Rooms.TryGetValue(room, out RoomDecor d) && !(d.Site != null && d.Site.Bounds.Contains(new Vector2Int(tx * 20 + 10, ty * 20 + 10))) && Structures.Breakable(room, tx, ty);

        internal static void Dig(Room room, int tx, int ty)
        {
            Structures.Break(room, tx, ty);
            Settlement.Break(room, new IntVector2(tx, ty));
            if (Rooms.TryGetValue(room, out RoomDecor d)) d.Dirty = true;
        }

        // 联机时别人挖坏、修好的格随聚落记录同步，以记录为准
        private static bool ApplyDamage(Room room)
        {
            if (!(Settlement.Of(room) is Settlement.Progress)) return false;
            List<IntVector2> broken = Settlement.Broken(room), shown = Structures.BrokenTiles(room);
            bool changed = false;
            foreach (IntVector2 t in shown) if (!broken.Contains(t)) { Structures.Mend(room, t.x, t.y); changed = true; }
            foreach (IntVector2 t in broken) if (!shown.Contains(t)) { Structures.Break(room, t.x, t.y); changed = true; }
            return changed;
        }

        private static int SiteShown(Room room, RoomDecor d) => Mathf.Max(0, Structures.SiteShown(room)) + d.SiteDecor;
        private static int SiteTotal(RoomDecor d) => d.SiteTiles + d.Site.Decor.Count;

        internal static bool NextIsStructure(Room room) => Rooms.TryGetValue(room, out RoomDecor d) && d.Site != null && Structures.SiteShown(room) < d.SiteTiles;

        internal static Vector2? NextSpot(Room room, int ahead = 0)
        {
            Vector2? foot = null;
            if (NextIsRepair(room))
            {
                if(ahead>=Settlement.Repairs(room))return foot;
                var broken=Settlement.Broken(room);if(ahead<broken.Count)return room.MiddleOfTile(broken[ahead]);
                ahead-=broken.Count;
                if(Rooms.TryGetValue(room,out RoomDecor repair))foreach(DecorItem decor in repair.Detached)if(Settlement.BrokenDecor(room).Contains(DecorKey(decor))&&ahead--==0)return new Vector2(decor.X,decor.Y);
                return foot;
            }
            if (!Rooms.TryGetValue(room, out RoomDecor d) || d.Site == null) return null;
            if (ahead == 0) foot = d.Site.Foot;
            if (NextIsStructure(room)) return Structures.NextCell(room, ahead) ?? foot;
            int i = d.SiteDecor + ahead;
            return i < d.Site.Decor.Count ? new Vector2(d.Site.Decor[i].X, d.Site.Decor[i].Y) : foot;
        }

        internal static void Step(Room room)
        {
            if (NextIsRepair(room)) { Repair(room); return; }
            if (Settlement.Broken(room).Count > Settlement.Repairs(room)) { Settlement.Credit(room, Settlement.MendCost); return; }
            if (!Rooms.TryGetValue(room, out RoomDecor d)) return;
            // 记一点点进度让工地出现
            Settlement.Credit(room, d.Site == null ? 0.0001f : 1f / SiteTotal(d));
            if (d.Site != null && NextIsStructure(room)) Structures.Place(room, Structures.SiteShown(room) + 1, true);
            else if (d.Site != null) PlaceDecor(room);
            Advance(room);
        }

        internal static int SiteSize(Room room) => Rooms.TryGetValue(room, out RoomDecor d) && d.Site != null ? SiteTotal(d) : 0;

        internal static Vector2? NextFoot(Room room)
        {
            if (!Rooms.TryGetValue(room, out RoomDecor d)) return null;
            if (d.Site != null) return d.Site.Foot;
            if (!(Settlement.Of(room) is Settlement.Progress p) || p.Built >= p.Order.Count || p.Order[p.Built] >= d.Buildings.Count) return null;
            return d.Buildings[p.Order[p.Built]].Foot;
        }

        internal static void PlaceDecor(Room room)
        {
            if (!Rooms.TryGetValue(room, out RoomDecor d) || d.Site == null || d.SiteDecor >= d.Site.Decor.Count) return;
            DecorItem i = d.Site.Decor[d.SiteDecor++];
            d.Items.Add(i);
            d.Dirty = true;
            room.PlaySound(SoundID.Spear_Stick_In_Wall, new Vector2(i.X, i.Y), 0.6f, 1f);
        }

        private static void ShowDecor(RoomDecor d, int upTo)
        {
            for (; d.SiteDecor < Mathf.Min(upTo, d.Site.Decor.Count); d.SiteDecor++) d.Items.Add(d.Site.Decor[d.SiteDecor]);
        }

        private static bool SyncBuildings(Room room, RoomDecor d, bool rebuild, bool live)
        {
            int before = d.Built.Count, shown = SiteShown(room, d);
            BuildingItem had = d.Site;
            var built = new List<BuildingItem>();
            var ready = new HashSet<BuildingItem>();
            Plan(room, d, built, out BuildingItem site, out float done, ready);
            var planned = new List<BuildingItem>(built);
            if (site != null) planned.Add(site);
            int k = d.Built.Count;
            bool onPlan = k <= built.Count && d.Built.TrueForAll(b => built[d.Built.IndexOf(b)] == b) && (d.Site == null || k < planned.Count && planned[k] == d.Site);
            if (live && !rebuild && onPlan)
            {
                if (d.Site != null && k < built.Count && SiteShown(room, d) >= SiteTotal(d)) { Finish(room, d); k++; }
                if (d.Site == null && k < planned.Count) StartSite(room, d, planned[k], 0f);
                if (d.Site != null) d.SiteEarned = k < built.Count ? SiteTotal(d) : Mathf.FloorToInt(done * SiteTotal(d));
            }
            else
            {
                int tier = ShowStage;
                if (tier == 0) foreach (BuildingItem b in built) tier = Mathf.Max(tier, Settlement.TierOf(b.Kind));
                rebuild |= tier != d.Stage || !onPlan;
                d.Stage = tier;
                if (!rebuild && d.Site != null && k < built.Count) Finish(room, d);
                if (rebuild || d.Built.Count != built.Count)
                {
                    rebuild = true;
                    Treasury.Reset(room, d);
                    Structures.Clear(room);
                    if (d.Site != null) d.Built.Add(d.Site);
                    foreach (BuildingItem b in d.Built)
                        foreach (DecorItem i in b.Decor) { Unhang(d, i); d.Items.Remove(i); d.Taken.Remove(i); d.Detached.Remove(i); }
                    d.Built.Clear();
                    d.Site = null;
                    foreach (BuildingItem b in built)
                    {
                        Buildings.Build(room, b, d.Built);
                        Complete(d, b);
                    }
                }
                if (site != null && d.Site == null) StartSite(room, d, site, done);
                else if (site != null)
                {
                    d.SiteEarned = Mathf.FloorToInt(done * SiteTotal(d));
                    Structures.Place(room, d.SiteEarned, false);
                    ShowDecor(d, d.SiteEarned - d.SiteTiles);
                }
                if (rebuild) for (int n = Mathf.Min(Settlement.Repairs(room),Settlement.Broken(room).Count); n > 0; n--) Settlement.Mended(room, Settlement.Broken(room)[0]);
            }
            bool changed = ApplyDamage(room) | rebuild || d.DecorDamage!=string.Join("/",Settlement.BrokenDecor(room).ToArray()) || d.Built.Count != before || d.Site != had || SiteShown(room, d) != shown;
            if (!rebuild && ready.SetEquals(d.Ready)) return changed;
            d.Ready.Clear();
            d.Ready.UnionWith(ready);
            Shop.Bind(room, d.Built.FindAll(d.Ready.Contains));
            return true;
        }

        private static void Finish(Room room, RoomDecor d)
        {
            Structures.Reveal(room, int.MaxValue);
            Structures.FinishSite(room);
            Complete(d, d.Site);
            d.Site = null;
        }

        private static void StartSite(Room room, RoomDecor d, BuildingItem b, float done)
        {
            Structures.BeginSite(room);
            Buildings.Build(room, b, d.Built);
            d.SiteTiles = Structures.EndSite(room, done, b.Decor.Count);
            d.SiteDecor = 0;
            d.Site = b;
            d.SiteEarned = Mathf.FloorToInt(done * SiteTotal(d));
            ShowDecor(d, d.SiteEarned - d.SiteTiles);
        }

        internal static bool Footprint(Room room, int tx, int ty)
        {
            if (!Rooms.TryGetValue(room, out RoomDecor d)) return false;
            Vector2Int at = new Vector2Int(tx * 20 + 10, ty * 20 + 10);
            if (d.Site != null && d.Site.Bounds.Contains(at)) return true;
            foreach (BuildingItem b in d.Built) if (b.Bounds.Contains(at)) return true;
            return false;
        }

        private static void Complete(RoomDecor d, BuildingItem b)
        {
            d.Built.Add(b);
            foreach (DecorItem i in b.Decor) if (!d.Items.Contains(i)) d.Items.Add(i);
            d.SiteDecor = 0;
        }

        internal static void SyncHung(Room room, RoomDecor d)
        {
            foreach (DecorItem i in d.Items)
            {
                bool post = i.Kind == "post", ware = i.Kind == "ware";
                bool want = Shown(d, i) && (post ? i.Lit && Burning(room, i) : ware ? Shop.Stocked(i) : i.Kind == "hang" && !d.Taken.Contains(i) && (i.Item != "Lantern" || Burning(room, i)));
                d.Hung.TryGetValue(i, out PhysicalObject o);
                if (i.Kind == "stored")
                {
                    if (o != null && (o.slatedForDeletetion || o.room != room || o.grabbedBy.Count > 0)) Free(d, i);
                    continue;
                }
                if (o != null && (o.slatedForDeletetion || o.room != room || o.grabbedBy.Count > 0))
                {
                    if (post) i.Lit = false;
                    else if (ware) Shop.Lost(room, i, o);
                    else d.Taken.Add(i);
                    Free(d, i);
                    continue;
                }
                if (want && o == null && Online.OnlineModule.OwnsRoom(room))
                {
                    o = ware ? Shop.Spawn(room, i) : Spawn(room, i, post ? "Lantern" : i.Item);
                    if (o == null) continue;
                    o.abstractPhysicalObject.destroyOnAbstraction = true;
                    d.Hung[i] = o;
                }
                else if (!want && o != null) Unhang(d, i);
            }
        }

        internal static bool Burning(Room room, DecorItem i) =>
            ShowStage > 0 || WorldSys.LevelPixel.Hash(Mathf.RoundToInt(i.X * 7f + i.Y * 13f), 90) / 256f < Settlement.LitShare(room.game);

        private static DecorItem HungOn(Room room, PhysicalObject o)
        {
            if (room == null || !Rooms.TryGetValue(room, out RoomDecor d)) return null;
            foreach (KeyValuePair<DecorItem, PhysicalObject> kv in d.Hung)
                if (kv.Value == o) return kv.Key;
            return null;
        }

        internal static bool IsHung(Room room, PhysicalObject o) => HungOn(room, o) != null;

        internal static bool IsWare(Room room, PhysicalObject o) => HungOn(room, o)?.Kind == "ware";

        private static bool Fixed(Room room, PhysicalObject o) => HungOn(room, o) is DecorItem i && i.Kind != "stored";

        internal static Vector2 HangPoint(DecorItem i) =>
            i.Kind != "post" ? new Vector2(i.X, i.Y - 8f)
            : i.Variant == 1 ? new Vector2(i.X + (i.Flip ? -6f : 6f), i.Y + 61f)
            : new Vector2(i.X + (i.Flip ? -12f : 12f), i.Y + 46f);

        private static PhysicalObject Spawn(Room room, DecorItem i, string item)
        {
            if (!ExtEnumBase.TryParse(typeof(AbstractPhysicalObject.AbstractObjectType), item, true, out ExtEnumBase t)) return null;
            RwItem r = null;
            foreach (RwItem c in RwItems.All.Values)
                if (c.Object == (AbstractPhysicalObject.AbstractObjectType)t && !c.Explosive && (r == null || c.Type < r.Type)) r = c;
            return r == null ? null : RwItems.SpawnObject(room, r, HangPoint(i));
        }

        internal static void Free(RoomDecor d, DecorItem i)
        {
            if (d.Hung.TryGetValue(i, out PhysicalObject o)) o.CollideWithObjects = true;
            d.Hung.Remove(i);
        }

        private static void Unhang(RoomDecor d, DecorItem i)
        {
            if (d.Hung.TryGetValue(i, out PhysicalObject o) && !o.slatedForDeletetion) RwItems.Delete(o);
            d.Hung.Remove(i);
        }

        internal static void Remove(Room room, DecorItem i)
        {
            RoomDecor d = For(room);
            Unhang(d, i);
            d.Items.Remove(i);
            d.Taken.Remove(i);d.Detached.Remove(i);
            Sync(room);
        }

        internal static void Add(Room room, BuildingItem b)
        {
            For(room).Buildings.Add(b);
            Sync(room);
        }

        internal static void SetStage(Room room, int stage)
        {
            ShowStage = Mathf.Clamp(stage, 0, ContentDb.List(ContentDb.Obj(ContentDb.Game, "scavCity"), "tiers").Count);
            foreach (Room r in room.world.activeRooms) Sync(r);
        }
    }
}
