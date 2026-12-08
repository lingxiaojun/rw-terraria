using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;
using Random = UnityEngine.Random;

namespace RwTerraria.City
{
    // 居民：城里的拾荒者在世界加载时生成，岗位上的人进房后认领岗位当值。
    internal static class Residents
    {
        internal static readonly ScavengerAbstractAI.ScavengerSquad.MissionID CityRole = new ScavengerAbstractAI.ScavengerSquad.MissionID("CityRole", true);

        internal sealed class Post
        {
            internal Room Room;
            internal BuildingItem Building;
            internal int Index;
            internal AbstractCreature Who;
            internal int Timer, Alarm, Shift, Step;
            internal IntVector2? Stray;
            internal PhysicalObject Carry;
            internal string Role => Building.Anchors[Index].Role;
            internal IntVector2 Tile => Building.Anchors[Index].Tile;
            internal IntVector2 Goal => Stray ?? Tile;
            internal bool Hides => Settlement.Hiding(Room.game);
        }

        private sealed class Home
        {
            internal string Room;
            internal int Building, Index;
        }

        private sealed class RoomResidents
        {
            internal readonly List<Post> Posts = new List<Post>();
            internal int Tick;
            internal bool Evicted;
        }

        private static readonly GameTable<Room, RoomResidents> Rooms = new GameTable<Room, RoomResidents>();
        private static readonly GameTable<AbstractCreature, Post> Of = new GameTable<AbstractCreature, Post>();
        private static readonly GameTable<AbstractCreature, Home> Homes = new GameTable<AbstractCreature, Home>();
        private static readonly GameTable<PhysicalObject, object> ScrapSet = new GameTable<PhysicalObject, object>();
        private static readonly GameTable<World, HashSet<string>> Born = new GameTable<World, HashSet<string>>();
        private const int ForgeStrikes = 12;

        private static RoomResidents For(Room room) => Rooms.GetValue(room, _ => new RoomResidents());

        // 须与 Buildings.Build 里 Anchor 的调用顺序一致：世界加载时房间还没地形，按这个数人
        private static string[] Roles(string kind) =>
            kind == "stall" ? new[] { "counter" } : kind == "emporium" ? new[] { "counter", "guard" } : kind == "workshop" ? new[] { "work" } : kind == "nest" ? new[] { "guard", "guard" } : new string[0];

        internal static void Enable()
        {
            On.WorldLoader.GeneratePopulation += (orig, self, fresh) =>
            {
                orig(self, fresh);
                Populate(self.world);
            };
            On.Room.Update += (orig, self) =>
            {
                orig(self);
                if (self.game == null) return;
                Settlement.Visit(self);
                if (self.game.clock % 40 == 0) CityDecor.Advance(self);
                if (self.readyForAI && ++For(self).Tick % 40 == 0) Assign(self);
            };
            On.ScavengerAI.Update += (orig, self) =>
            {
                orig(self);
                if (Of.TryGetValue(self.creature, out Post p)) Tick(self, p);
            };
            On.ScavengerOutpost.ScavToBeTracked += (orig, self, scav) => orig(self, scav) && RoleOf(scav.abstractCreature) == null && !Workers.Is(scav.abstractCreature);
            On.ScavengerAbstractAI.UpdateMissionAppropriateGear += (orig, self) =>
            {
                if (self.squad?.missionType == CityRole) self.missionAppropriateGear = true;
                else orig(self);
            };
            // 雨世界只在脚下是实地时才肯翻找，匠人挨着工作台站会被算成高一格
            On.Scavenger.RummageAnimation.RummagePossible += (orig, scav) =>
                RoleOf(scav.abstractCreature) == "work" ? scav.movMode == Scavenger.MovementMode.StandStill && !scav.moving : orig(scav);
        }

        internal static void Populate(World world)
        {
            RainWorldGame game = world?.game;
            if (game == null || world.name != "LC") return;
            Workers.Populate(world);
            if (!Settlement.Thriving(game) || Settlement.Hiding(game)) return;
            HashSet<string> born = Born.GetValue(world, _ => new HashSet<string>());
            float will = Settlement.Willing(game);
            int citizens = Mathf.RoundToInt(ContentDb.Float(ContentDb.Obj(ContentDb.Game, "scavCity"), "citizensPerHome", 1f)), n = 0;
            foreach (AbstractRoom ar in world.abstractRooms)
            {
                Dictionary<string, object> file = ContentDb.Read("city/" + ar.name.ToUpperInvariant() + ".json");
                if (file == null) continue;
                List<object> buildings = ContentDb.List(CityDecor.LayoutOf(game, ar.name, file), "buildings");
                foreach (int i in Settlement.Ready(game, ar.name))
                {
                    if (i >= buildings.Count || !(buildings[i] is Dictionary<string, object> e)) continue;
                    BuildingItem b = BuildingItem.Read(e);
                    string[] roles = Roles(b.Kind);
                    for (int k = b.Kind == "hut" || b.Kind == "nest" ? -citizens : 0; k < roles.Length; k++)
                    {
                        if (!born.Add($"{ar.name}/{i}/{k}") || Random.value > will) continue;
                        var at = new WorldCoordinate(ar.index, (int)(b.Foot.x / 20f), b.Y, -1);
                        AbstractCreature ac = (k >= 0 && roles[k] == "guard" ? Monsters.Create("ScavengerElite", world, at, game.GetNewID()) : null) ?? Monsters.Create("Scavenger", world, at, game.GetNewID());
                        if (ac == null) continue;
                        ac.saveCreature = false;
                        ((ScavengerAbstractAI)ac.abstractAI).InitGearUp();
                        Homes.Add(ac, new Home { Room = ar.name, Building = i, Index = k < 0 ? -1 : k });
                        if (k >= 0) Station(ac);
                        ar.AddEntity(ac);
                        if (ar.realizedRoom != null) ac.RealizeInRoom();
                        n++;
                    }
                }
            }
        }

        // 小队任务的目标是自己，离屏时就待在所在房间
        private static void Station(AbstractCreature ac)
        {
            var ai = (ScavengerAbstractAI)ac.abstractAI;
            ai.squad?.RemoveMember(ac);
            ai.squad = new ScavengerAbstractAI.ScavengerSquad(ac) { missionType = CityRole, targetCreature = ac };
            ai.UpdateMissionAppropriateGear();
        }

        internal static IEnumerable<Post> Posts(Room room) => For(room).Posts;

        internal static Scavenger Merchant(Room room)
        {
            foreach (Post p in For(room).Posts)
                if (p.Role == "counter" && p.Who?.realizedCreature is Scavenger s && s.room == room && !s.dead) return s;
            // 联机时店在别人那边管：柜台边的拾荒者就是商人
            if (Online.OnlineModule.OwnsRoom(room)) return null;
            foreach (BuildingItem b in CityDecor.For(room).Ready)
                foreach (Anchor a in b.Anchors)
                    if (a.Role == "counter")
                        foreach (AbstractCreature ac in room.abstractRoom.creatures)
                            if (ac.realizedCreature is Scavenger s && !s.dead && Custom.DistLess(s.mainBodyChunk.pos, room.MiddleOfTile(a.Tile), 60f)) return s;
            return null;
        }

        internal static string RoleOf(AbstractCreature ac) => Of.TryGetValue(ac, out Post p) ? p.Role : null;

        internal static void Assign(Room room)
        {
            if (!Online.OnlineModule.OwnsRoom(room)) return;
            RoomResidents d = For(room);
            CityDecor.RoomDecor decor = CityDecor.For(room);
            if (decor.Buildings.Count == 0 && d.Posts.Count == 0) return;
            HashSet<BuildingItem> built = Settlement.Fallen(room.game) && CityDecor.ShowStage == 0 ? new HashSet<BuildingItem>() : decor.Ready;
            foreach (Post p in d.Posts)
                if (!built.Contains(p.Building) || p.Index >= p.Building.Anchors.Count) Release(p, "closed");
                else if (p.Who != null && Gone(p.Who, room) is string why) Release(p, why);
            d.Posts.RemoveAll(p => !built.Contains(p.Building) || p.Index >= p.Building.Anchors.Count);
            foreach (BuildingItem b in built)
                for (int i = 0; i < b.Anchors.Count; i++)
                    if (!d.Posts.Exists(p => p.Building == b && p.Index == i)) d.Posts.Add(new Post { Room = room, Building = b, Index = i });
            foreach (AbstractCreature ac in ScavengerSquads.In(room))
                if (!Of.TryGetValue(ac, out _) && Homes.TryGetValue(ac, out Home h) && h.Index >= 0 && h.Room == room.abstractRoom.name && h.Building < decor.Buildings.Count
                    && d.Posts.Find(p => p.Who == null && p.Building == decor.Buildings[h.Building] && p.Index == h.Index) is Post post)
                    Take(post, ac);
            if (CityDecor.ShowStage > 0) return;
            if (d.Evicted || d.Posts.Count == 0 || !Settlement.Thriving(room.game)) return;
            d.Evicted = true;
            Settlement.Evict(room);
        }

        internal static int Fill(Room room)
        {
            Assign(room);
            int n = 0;
            foreach (Post p in For(room).Posts)
            {
                if (p.Who != null || !(Monsters.Create(p.Role == "guard" ? "ScavengerElite" : "Scavenger", room.world, room.GetWorldCoordinate(p.Tile), room.game.GetNewID()) is AbstractCreature ac)) continue;
                ac.saveCreature = false;
                room.abstractRoom.AddEntity(ac);
                ac.RealizeInRoom();
                Take(p, ac);
                n++;
            }
            return n;
        }

        private static string Gone(AbstractCreature ac, Room room) =>
            ac.slatedForDeletion ? "deleted" : ac.state.dead ? "dead" : ac.realizedCreature?.room != room && !(ac.realizedCreature is Creature c && c.inShortcut && ac.pos.room == room.abstractRoom.index) ? $"left for {ac.Room?.name}" : null;

        private static void Take(Post p, AbstractCreature ac)
        {
            Station(ac);
            p.Who = ac;
            p.Timer = Random.Range(40, 160);
            p.Shift = 0;
            p.Step = 0;
            p.Stray = null;
            p.Carry = null;
            Of.Remove(ac);
            Of.Add(ac, p);
            Duty.Assign(ac, () => p.Hides ? (Duty.Spot?)null : new Duty.Spot { At = p.Room.GetWorldCoordinate(p.Goal), Rad = 20f });
        }

        private static void Release(Post p, string why)
        {
            if (p.Who == null) return;
            Of.Remove(p.Who);
            Duty.Release(p.Who);
            p.Who = null;
        }

        private static void Tick(ScavengerAI ai, Post p)
        {
            Scavenger s = ai.scavenger;
            Room room = p.Room;
            var abs = (ScavengerAbstractAI)ai.creature.abstractAI;
            if (s.room != room || s.dead || abs.squad?.missionType != CityRole)
            {
                Release(p, s.room != room ? "left" : s.dead ? "dead" : "mission " + abs.squad?.missionType);
                return;
            }
            if (p.Hides) { abs.GoToDen(); return; }
            if (p.Timer > 0) p.Timer--;
            if (p.Alarm > 0) p.Alarm--;
            bool at = Custom.DistLess(s.mainBodyChunk.pos, room.MiddleOfTile(p.Goal), 50f);
            if (p.Role == "work") Smith(room, p, s, at, at && s.animation == null && p.Timer == 0);
        }

        private static void Smith(Room room, Post p, Scavenger s, bool at, bool idle)
        {
            BuildingItem b = p.Building;
            CityDecor.RoomDecor d = CityDecor.For(room);
            DecorItem blank = b.Decor.Find(i => i.Kind == "hang" && i.Variant == 1);
            if (p.Step == 0)
            {
                if (p.Alarm == 1 && blank != null) d.Taken.Remove(blank);
                if (s.animation is Scavenger.RummageAnimation work)
                {
                    if (work.rummageAtPos.HasValue) work.rummageAtPos = room.MiddleOfTile(p.Tile) + new Vector2(b.Flip ? -16f : 16f, 10f);
                    if (!work.Active || p.Timer > 0) return;
                    Strike(room, b);
                    p.Timer = Random.Range(30, 70);
                    if (++p.Shift < ForgeStrikes || blank == null || !d.Hung.TryGetValue(blank, out PhysicalObject spear) || !Shop.CanForge(room) || Near(room, s.mainBodyChunk.pos, 600f) == null) return;
                    CityDecor.Free(d, blank);
                    d.Taken.Add(blank);
                    s.animation = null;
                    s.PickUpAndPlaceInInventory(spear, true);
                    p.Carry = spear;
                    p.Stray = new IntVector2(room.GetTilePosition(Decor(b, "rack")).x + (b.Flip ? 1 : -1), b.Y);
                    p.Step = 1;
                }
                else if (idle && Scavenger.RummageAnimation.RummagePossible(s)) s.animation = new Scavenger.RummageAnimation(s) { sitPos = room.GetWorldCoordinate(p.Tile) };
                return;
            }
            if (p.Step == 1 && at)
            {
                if (p.Carry != null && !p.Carry.slatedForDeletetion) Items.RwItems.Delete(p.Carry);
                p.Carry = null;
                Shop.Forged(room);
                Look(s, Decor(b, "rack") + new Vector2(0f, 30f));
                p.Timer = 80;
                p.Step = 2;
            }
            else if (p.Step == 2 && p.Timer == 0)
            {
                p.Stray = null;
                p.Step = 0;
                p.Shift = 0;
                p.Alarm = 400;
            }
        }

        internal static void Strike(Room room, BuildingItem b)
        {
            Vector2 mouth = Decor(b, "furnace");
            for (int k = 0; k < 5; k++)
                room.AddObject(new Spark(mouth, new Vector2((b.Flip ? -1f : 1f) * Random.Range(1f, 6f), Random.Range(3f, 9f)), new Color(1f, 0.55f, 0.2f), null, 14, 30));
            room.PlaySound(SoundID.Spear_Bounce_Off_Wall, mouth, 0.5f, Random.Range(0.9f, 1.3f));
        }

        internal static bool IsScrap(PhysicalObject o) => o != null && ScrapSet.TryGetValue(o, out _);

        internal static PhysicalObject Scrap(Room room, object owner, Vector2 at)
        {
            PhysicalObject rock = Items.RwItems.SpawnObject(room, Items.RwItems.All[Items.RwItems.Rock], at);
            rock.abstractPhysicalObject.destroyOnAbstraction = true;
            ScrapSet.Add(rock, owner);
            return rock;
        }

        internal static void Look(Scavenger s, Vector2 at) => s.animation = new Scavenger.LookAnimation(s, null, at, 0.5f, true);

        private static Vector2 Decor(BuildingItem b, string kind)
        {
            DecorItem d = b.Decor.Find(i => i.Kind == kind);
            return d != null ? new Vector2(d.X, d.Y) : b.Foot;
        }

        private static Player Near(Room room, Vector2 at, float dist)
        {
            foreach (AbstractCreature ac in room.game.Players)
                if (ac.realizedCreature is Player p && p.room == room && Custom.DistLess(p.mainBodyChunk.pos, at, dist)) return p;
            return null;
        }
    }
}
