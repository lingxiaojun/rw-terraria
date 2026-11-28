using System;
using System.Collections.Generic;
using System.Globalization;
using RWCustom;
using RwTerraria.Bosses.LcKing;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.City
{
    // 聚落：大都会各街区的施工进度、开工规则和冒犯值，状态存在存档键 city。
    internal static class Settlement
    {
        private const string Region = "LC";
        internal const int MaxStock = 3;
        private const int MaxCatchUp = 8, SaveEvery = 400, Step = 40;
        private const string Key = "city";
        private const int Never = int.MaxValue / 2;

        private sealed class District
        {
            internal string Room;
            internal readonly List<int> Order = new List<int>();
            internal readonly List<string> Kinds = new List<string>();
            internal int Early;
            // Done 建成数（小数是工地进度），Start 周期初的 Done（之前建成的才开张），Idle 看着却没人干落下的量
            internal float Done, Start, Today, Idle, Stock;
            internal readonly List<IntVector2> Broken = new List<IntVector2>();
            internal readonly List<string> DecorBroken = new List<string>();
            internal float Mend;
            internal readonly List<IntVector2> MendedToday = new List<IntVector2>();
        }

        private sealed class State
        {
            internal int Cycle = -1, Clock = -1, Checked = -1;
            internal int Arrived = Never;
            internal float Offense;
            internal bool Dirty;
            // 和存档里的不一样就是被回滚或别处改过，内存里的作废重读
            internal string Written;
            internal readonly Dictionary<string, District> Districts = new Dictionary<string, District>();
        }

        internal struct Progress
        {
            internal List<int> Order;
            internal int Built, Ready;
            internal float Site;
        }

        private static readonly GameTable<SaveState, State> States = new GameTable<SaveState, State>();

        private static Dictionary<string, object> Cfg => ContentDb.Obj(ContentDb.Game, "scavCity");
        private static float Num(string key, float def) => ContentDb.Float(Cfg, key, def);
        private static string Name(Room room) => room.abstractRoom.name.ToUpperInvariant();

        internal static void Enable()
        {
            On.Creature.Die += (orig, self) =>
            {
                bool was = self.dead;
                orig(self);
                Room room = self.room;
                if (was || !self.dead || room?.game == null || room.world.name != Region || !Thriving(room.game)) return;
                if (self is Scavenger && self.killTag?.realizedCreature is Player) Offend(room.game, 1f);
            };
            // 拾荒者攻击监视者，向导跟着玩家进城就老挨打
            On.ScavengerAI.IUseARelationshipTracker_UpdateDynamicRelationship += (orig, self, rel) =>
            {
                CreatureTemplate.Relationship r = orig(self, rel);
                return rel.trackerRep.representedCreature.creatureTemplate.type == CreatureTemplate.Type.Overseer && self.creature.world.name == Region && Thriving(self.creature.world.game)
                    ? new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Ignores, 0f) : r;
            };
            On.ScavengerAI.LikeOfPlayer += (orig, self, rel) =>
            {
                float like = orig(self, rel);
                RainWorldGame game = self.creature.world.game;
                if (self.creature.world.name != Region || !(rel.trackerRep.representedCreature.realizedCreature is Player p) || !ChiefMask.Worn(p) || !Thriving(game)) return like;
                float floor = Mathf.Pow(Mathf.InverseLerp(-1f, 1f, Num("chiefLike", 0.7f)), 1.5f) * (1f - Mathf.Clamp01(Dread(Of(game)) / Num("hideAt", 0.5f)));
                return Mathf.Max(like, floor);
            };
        }

        internal static bool Thriving(RainWorldGame game) => game?.session is StoryGameSession && LcKingBoss.Route(game) == LcKingBoss.Respect;

        internal static bool Fallen(RainWorldGame game) => game?.session is StoryGameSession && LcKingBoss.Route(game) == LcKingBoss.Fear;

        private static State Of(RainWorldGame game)
        {
            if (!(game?.session is StoryGameSession)) return null;
            SaveState save = game.GetStorySession.saveState;
            // 和存档原文比对要扫一遍存档字符串，一拍只比一次
            if (!States.TryGetValue(save, out State s) || s.Checked != game.clock && s.Written != SaveFlags.Value(game, Key))
            {
                States.Remove(save);
                States.Add(save, s = Load(game));
            }
            s.Checked = game.clock;
            Settle(game, s);
            return s;
        }

        internal static int TierOf(string kind)
        {
            List<object> tiers = ContentDb.List(Cfg, "tiers");
            for (int i = 0; i < tiers.Count; i++)
                if (tiers[i] is List<object> kinds && kinds.Contains(kind)) return i + 1;
            return tiers.Count;
        }

        internal static List<int> Order(List<BuildingItem> buildings, string room)
        {
            var left = new List<int>();
            var once = new HashSet<string>();
            for (int i = 0; i < buildings.Count; i++)
                if (buildings[i] != null && (!Buildings.OnePerRoom(buildings[i].Kind, room) || once.Add(buildings[i].Kind))) left.Add(i);
            var order = new List<int>();
            while (left.Count > 0)
            {
                int tier = int.MaxValue, pick = -1;
                foreach (int i in left) tier = Math.Min(tier, TierOf(buildings[i].Kind));
                float best = float.MaxValue;
                foreach (int i in left)
                {
                    if (TierOf(buildings[i].Kind) != tier) continue;
                    float d = order.Count == 0 ? i : Vector2.Distance(buildings[order[order.Count - 1]].Foot, buildings[i].Foot);
                    if (d < best) { best = d; pick = i; }
                }
                order.Add(pick);
                left.Remove(pick);
            }
            return order;
        }

        internal static Progress? Of(Room room) => Of(room.game, room.abstractRoom.name);

        internal static Progress? Of(RainWorldGame game, string room)
        {
            if (!(Of(game) is State s) || !s.Districts.TryGetValue(room.ToUpperInvariant(), out District d)) return null;
            int built = Whole(d.Done);
            return new Progress { Order = d.Order, Built = built, Ready = Whole(d.Start), Site = built < d.Order.Count ? Mathf.Max(0f, d.Done - built) : 0f };
        }

        internal static int CityTier(RainWorldGame game)
        {
            if (!(Of(game) is State s)) return 0;
            int top = 0;
            foreach (District d in s.Districts.Values)
                for (int i = 0; i < Whole(d.Done); i++) top = Math.Max(top, TierOf(d.Kinds[i]));
            return top;
        }

        internal static bool Built(RainWorldGame game, string room, string kind)
        {
            if (!(Of(game) is State s) || !s.Districts.TryGetValue(room.ToUpperInvariant(), out District d)) return false;
            int ready = Whole(d.Start);
            return kind == null ? ready > 0 : d.Kinds.GetRange(0, Mathf.Min(ready, d.Kinds.Count)).Contains(kind);
        }

        internal static IEnumerable<int> Ready(RainWorldGame game, string room)
        {
            if (Fallen(game) || !(Of(game) is State s) || !s.Districts.TryGetValue(room.ToUpperInvariant(), out District d)) yield break;
            for (int i = 0; i < Whole(d.Start) && i < d.Order.Count; i++) yield return d.Order[i];
        }

        internal static int Stock(Room room) => Of(room.game) is State s && s.Districts.TryGetValue(Name(room), out District d) ? Mathf.FloorToInt(d.Stock) : 0;

        internal static void UseStock(RainWorldGame game, string room)
        {
            if (!(Of(game) is State s) || !s.Districts.TryGetValue(room.ToUpperInvariant(), out District d)) return;
            d.Stock = Mathf.Max(0f, d.Stock - Num("stockPerFetch", 0.25f));
            s.Dirty = true;
        }

        private static float Dread(State s) => Mathf.Clamp01(s.Offense / Num("offenseLimit", 20f));

        internal static float Willing(RainWorldGame game) => Of(game) is State s ? Willing(s) : 1f;

        private static float Willing(State s) => Dread(s) >= Num("hideAt", 0.5f) ? 0f : 1f - Dread(s);

        internal static bool Hiding(RainWorldGame game) => Thriving(game) && Willing(Of(game)) <= 0f;

        internal static float LitShare(RainWorldGame game)
        {
            if (!Fallen(game)) return 1f;
            float after = Num("lightsOutAfter", 2f);
            return 1f - Mathf.InverseLerp(after, after + Num("lightsOutCycles", 5f), LcKingBoss.CyclesInFear(game));
        }

        internal static void Offend(RainWorldGame game, float amount)
        {
            if (!Thriving(game)) return;
            State s = Of(game);
            s.Offense += amount;
            if (s.Offense >= Num("offenseLimit", 20f))
            {
                LcKingBoss.ForceRoute(game, LcKingBoss.Fear);
                Log.Info("city: fallen, fear route");
            }
            Save(game, s);
        }

        internal static void Theft(RainWorldGame game) => Offend(game, Num("theft", 0.3f));

        internal static void Break(Room room, IntVector2 t)
        {
            if (!(Of(room.game) is State s) || !s.Districts.TryGetValue(Name(room), out District d) || d.Broken.Contains(t)) return;
            d.Broken.Add(t);
            Save(room.game, s);
            Offend(room.game, Num("dig", 0.1f));
        }

        internal static List<string> BrokenDecor(Room room)=>Of(room.game) is State s && s.Districts.TryGetValue(Name(room),out District d)?d.DecorBroken:new List<string>();
        internal static void BreakDecor(Room room,string key)
        {
            if(!(Of(room.game) is State s)||!s.Districts.TryGetValue(Name(room),out District d)||d.DecorBroken.Contains(key))return;
            d.DecorBroken.Add(key);Save(room.game,s);Offend(room.game,Num("dig",.1f));
        }
        internal static void MendDecor(Room room,string key)
        {
            if(!(Of(room.game) is State s)||!s.Districts.TryGetValue(Name(room),out District d)||!d.DecorBroken.Remove(key))return;
            d.Mend=Mathf.Max(0,d.Mend-1);s.Dirty=true;
        }
        internal static List<IntVector2> Broken(Room room) => Of(room.game) is State s && s.Districts.TryGetValue(Name(room), out District d) ? d.Broken : new List<IntVector2>();

        internal static int Repairs(Room room) => Of(room.game) is State s && s.Districts.TryGetValue(Name(room), out District d) ? Mathf.Min(Whole(d.Mend), d.Broken.Count+d.DecorBroken.Count) : 0;

        internal static void Mended(Room room, IntVector2 t)
        {
            if (!(Of(room.game) is State s) || !s.Districts.TryGetValue(Name(room), out District d) || !d.Broken.Remove(t)) return;
            d.Mend = Mathf.Max(0f, d.Mend - 1f);
            d.MendedToday.Add(t);
            s.Dirty = true;
        }

        internal static bool Closed(Room room, RectInt bounds)
        {
            if (!(Of(room.game) is State s) || !s.Districts.TryGetValue(Name(room), out District d)) return false;
            bool In(IntVector2 t) => bounds.Contains(new Vector2Int(t.x * 20 + 10, t.y * 20 + 10));
            return d.Broken.Exists(In) || d.MendedToday.Exists(In);
        }

        internal static bool Night(Room room) => Night(room.world);

        internal static bool Night(World world) => world.rainCycle.TimeUntilRain <= Num("nightSeconds", 120f) * 40f;

        private static bool Wild(AbstractCreature c)
        {
            CreatureTemplate t = c.creatureTemplate, scav = StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Scavenger);
            if (t.type == TerraTemplate.Type || t.TopAncestor().type == CreatureTemplate.Type.Scavenger || t.type == CreatureTemplate.Type.Slugcat) return false;
            CreatureTemplate.Relationship.Type fear = scav.CreatureRelationship(t).type;
            return fear == CreatureTemplate.Relationship.Type.Afraid || fear == CreatureTemplate.Relationship.Type.Attacks && t.CreatureRelationship(scav).GoForKill;
        }

        private static List<AbstractCreature> Lair(AbstractRoom home)
        {
            var found = new List<AbstractCreature>();
            foreach (AbstractRoom ar in home.world.abstractRooms)
            {
                var here = new List<AbstractWorldEntity>(ar.entitiesInDens);
                foreach (AbstractCreature c in ar.creatures) here.Add(c);
                foreach (AbstractWorldEntity e in here)
                    if (e is AbstractCreature c && c.state != null && !c.state.dead && Wild(c) && (c.spawnDen.room == home.index || ar == home && ar.entitiesInDens.Contains(c)))
                        found.Add(c);
            }
            return found;
        }

        internal static void Evict(Room room)
        {
            AbstractRoom ar = room.abstractRoom;
            if (!(Of(room.game) is State s) || !s.Districts.TryGetValue(Name(room), out District d) || !d.Kinds.GetRange(0, Whole(d.Done)).Exists(k => TierOf(k) > 1)) return;
            if (ar.quantifiedCreatures != null)
                for (int node = 0; node < ar.nodes.Length; node++)
                    ar.quantifiedCreatures[node, StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Spider).quantifiedIndex] = 0;
            foreach (AbstractCreature c in Lair(ar))
            {
                if (c.pos.room != ar.index) continue;
                c.realizedCreature?.Destroy();
                ar.entitiesInDens.Remove(c);
                ar.RemoveEntity(c);
                c.Destroy();
            }
        }

        internal static void Visit(Room room)
        {
            RainWorldGame game = room.game;
            if (game.clock % Step != 0 || room.world.name != Region || !(Of(game) is State s) || s.Clock == game.clock) return;
            s.Clock = game.clock;
            if (s.Arrived == Never) { s.Arrived = s.Cycle; s.Dirty = true; }
            if (!Night(room.world) && Open(s, game, s.Cycle)) Work(s, room.world, Step / (float)DayTicks(room.world));
            if (s.Dirty && game.clock % SaveEvery == 0) Save(game, s);
        }

        private static int DayTicks(World world) => Mathf.Max(Step, world.rainCycle.cycleLength - Mathf.RoundToInt(Num("nightSeconds", 120f) * 40f));

        internal static float Budget(World world, string room) =>
            Of(world.game) is State s && s.Districts.TryGetValue(room.ToUpperInvariant(), out District d) && Open(s, world.game, s.Cycle) && !Night(world) ? Mathf.Clamp(Quota(d) * Willing(s) - d.Today - d.Idle, 0f, Cap(world.game, d) - d.Done) : 0f;

        internal static bool HasYard(RainWorldGame game, string room) => Of(game) is State s && s.Districts.TryGetValue(room.ToUpperInvariant(), out District d) && d.Kinds.Contains("yard");

        internal static void Credit(Room room, float amount)
        {
            if (!(Of(room.game) is State s) || !s.Districts.TryGetValue(Name(room), out District d)) return;
            d.Today += amount;
            Spend(room.game, d, amount);
            s.Dirty = true;
        }

        internal static float MendCost => Num("repairCost", 0.05f);

        internal static bool Building(RainWorldGame game, string room) =>
            Of(game) is State s && s.Districts.TryGetValue(room.ToUpperInvariant(), out District d) && Willing(s) > 0f && Open(s, game, s.Cycle) && d.Done < Cap(game, d) - 0.001f;

        private static bool Open(State s, RainWorldGame game, int day) =>
            !Fallen(game) && (Thriving(game) ? day > LcKingBoss.RouteSince(game) : day >= s.Arrived + Mathf.RoundToInt(Num("startDelay", 2f)));

        private static void Work(State s, World world, float share)
        {
            float will = Willing(s);
            if (will <= 0f) return;
            foreach (District d in s.Districts.Values)
            {
                float max = Quota(d) * will, gain = Mathf.Min(max * share, max - d.Today - d.Idle);
                if (gain <= 0f) continue;
                if (world.GetAbstractRoom(d.Room)?.realizedRoom is Room r) { if (!Workers.Working(r)) d.Idle += gain; continue; }
                d.Today += gain;
                Spend(world.game, d, gain);
            }
            s.Dirty = true;
        }

        // 一天天累加的小数会差一点点，取整时让过去
        private static int Whole(float v) => Mathf.FloorToInt(v + 0.001f);

        private static void Spend(RainWorldGame game, District d, float gain)
        {
            float cost = Num("repairCost", 0.05f), mend = Mathf.Clamp(gain, 0f, (d.Broken.Count+d.DecorBroken.Count - d.Mend) * cost);
            d.Mend += mend / cost;
            d.Done = Mathf.Min(Cap(game, d), d.Done + gain - mend);
        }

        private static float Quota(District d) => d.Order.Count / Mathf.Max(1f, Num("buildCycles", 5f));

        private static float Cap(RainWorldGame game, District d) => Thriving(game) ? d.Order.Count : Fallen(game) ? d.Done : Mathf.Max(d.Early, d.Done);

        private static void Settle(RainWorldGame game, State s)
        {
            int now = Stages.Cycle(game);
            if (s.Cycle < 0) s.Cycle = now;
            else if (now == s.Cycle) return;
            s.Cycle = Math.Max(s.Cycle, now - MaxCatchUp);
            for (; s.Cycle < now; s.Cycle++) NextCycle(s, game, Open(s, game, s.Cycle));
            Save(game, s);
        }

        private static void NextCycle(State s, RainWorldGame game, bool open)
        {
            s.Offense = Mathf.Max(0f, s.Offense - Num("offenseRelief", 1f));
            float will = open ? Willing(s) : 0f;
            foreach (District d in s.Districts.Values)
            {
                Spend(game, d, Mathf.Max(0f, Quota(d) * will - d.Today - d.Idle));
                d.MendedToday.Clear();
                d.Today = d.Idle = 0f;
                d.Start = d.Done;
                if (d.Kinds.GetRange(0, Whole(d.Done)).Contains("yard")) d.Stock = Mathf.Min(MaxStock, d.Stock + Num("stockPerCycle", 1f));
            }
        }

        private static State Load(RainWorldGame game)
        {
            var s = new State();
            int early = Mathf.RoundToInt(Num("beforeChief", 1f));
            foreach (KeyValuePair<string, Dictionary<string, object>> file in ContentDb.ReadAll("city"))
            {
                var d = new District { Room = file.Key.ToUpperInvariant() };
                var buildings = new List<BuildingItem>();
                foreach (object o in ContentDb.List(CityDecor.LayoutOf(game, file.Key, file.Value), "buildings"))
                    buildings.Add(o is Dictionary<string, object> e ? BuildingItem.Read(e) : null);
                foreach (int i in Order(buildings, file.Key))
                {
                    d.Order.Add(i);
                    d.Kinds.Add(buildings[i].Kind);
                    if (TierOf(buildings[i].Kind) <= early) d.Early++;
                }
                s.Districts[d.Room] = d;
            }
            s.Written = SaveFlags.Value(game, Key);
            string[] parts = (s.Written ?? "").Split('|');
            string[] c = parts[0].Split(';');
            if (c.Length < 3) return s;
            float F(string v) => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f;
            int.TryParse(c[0], out s.Cycle);
            // 冒犯值和来访周期在最后两项：旧存档前面多几项买卖、清怪分
            s.Offense = F(c[c.Length - 2]);
            int.TryParse(c[c.Length - 1], out s.Arrived);
            for (int i = 1; i < parts.Length; i++)
            {
                string[] p = parts[i].Split(',');
                // 旧存档的街区段少一个 Idle
                if (p.Length < 7 || p.Length > 9 || !s.Districts.TryGetValue(p[0], out District d)) continue;
                int o = Math.Min(1,p.Length - 7);
                if(p.Length==9)foreach(string key in p[8].Split('/'))if(key.Length>0)d.DecorBroken.Add(key);
                d.Idle = o > 0 ? F(p[4]) : 0f;
                d.Mend = F(p[5 + o]);
                foreach (string t in p[6 + o].Split('/'))
                    if (t.Split('.') is string[] xy && xy.Length == 2 && int.TryParse(xy[0], out int x) && int.TryParse(xy[1], out int y)) d.Broken.Add(new IntVector2(x, y));
                d.Done = Mathf.Min(F(p[1]), d.Order.Count);
                d.Start = Mathf.Min(F(p[2]), d.Done);
                d.Today = F(p[3]);
                d.Stock = F(p[4 + o]);
            }
            return s;
        }

        // 周期;冒犯值;第一次来的周期；街区段：房间,建成,周期初,今日,落下,存量,修理量,结构损坏(x.y/...),装饰损坏(kind:x:y:variant/...)。兼容旧 7/8 字段。
        private static void Save(RainWorldGame game, State s)
        {
            s.Dirty = false;
            string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            string text = $"{s.Cycle};{F(s.Offense)};{s.Arrived}";
            foreach (District d in s.Districts.Values)
                text += $"|{d.Room},{F(d.Done)},{F(d.Start)},{F(d.Today)},{F(d.Idle)},{F(d.Stock)},{F(d.Mend)},{string.Join("/", d.Broken.ConvertAll(t => t.x + "." + t.y).ToArray())},{string.Join("/",d.DecorBroken.ToArray())}";
            SaveFlags.SetValue(game, Key, s.Written = text);
        }
    }
}
