using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 腐化：菌球被喷死、贴图蓝点喷灰，清掉的记存档；房间清完的下个周期起换成干净的房间设置与关卡图。
    internal static class RotGrowth
    {
        private const string Key = "rot:", SpeckKey = "rotSpeck:", DoneKey = "rotDone:", GravityRoom = "SS_D05";
        private static readonly Color DeadColor = new Color(0.36f, 0.36f, 0.38f);
        private const float BlackFade = 0.15f;
        private const int CrumbleTicks = 20;

        private enum Status { Active, Dead, Gone }

        private sealed class Growth
        {
            internal DaddyCorruption Dc;
            internal readonly HashSet<int> Gone = new HashSet<int>();
            internal readonly Dictionary<int, int> Dead = new Dictionary<int, int>();
            internal readonly List<(DaddyCorruption.CorruptionTube tube, int tile)> Hangers = new List<(DaddyCorruption.CorruptionTube, int)>();
            internal readonly HashSet<int> Dirty = new HashSet<int>();
            internal readonly Dictionary<int, List<DaddyCorruption.Bulb>> Bulbs = new Dictionary<int, List<DaddyCorruption.Bulb>>();
        }

        private static readonly GameTable<Room, Growth> Table = new GameTable<Room, Growth>();

        internal static void Enable()
        {
            On.DaddyCorruption.AIMapReady += (orig, self) =>
            {
                orig(self);
                if (self.room?.game?.session is StoryGameSession) Load(self);
            };
            On.DaddyCorruption.Bulb.Update += (orig, self) =>
            {
                if (Of(self) == Status.Active) orig(self);
                else self.eatChunk = null;
            };
            On.DaddyCorruption.LittleLeg.Update += (orig, self, eu) =>
            {
                if (Of(self.myBulb) == Status.Active) { orig(self, eu); return; }
                if (self.grabChunk?.owner is Creature c) c.GrabbedByDaddyCorruption = false;
                self.grabChunk = null;
            };
            On.DaddyCorruption.ClimbableCorruptionTube.CurrentlyClimbable += (orig, self) =>
                orig(self) && !(self.room != null && Table.TryGetValue(self.room, out Growth g) && g.Gone.Contains(TubeIndex(g.Dc.climbTubes.IndexOf(self))));
            On.DaddyCorruption.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Tick(self);
            };
            On.DaddyCorruption.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                orig(self, sLeaser, rCam, timeStacker, camPos);
                Paint(self, sLeaser, rCam);
            };
            On.DaddyCorruption.Bulb.ApplyPalette += (orig, self, sLeaser, rCam, palette) =>
            {
                float f = Fac(self);
                Dim(self.owner, f, () => orig(self, sLeaser, rCam, Faded(palette, f)));
            };
            On.DaddyCorruption.Bulb.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                float f = self.hasEye ? Fac(self) : 0f;
                if (f <= 0f) orig(self, sLeaser, rCam, timeStacker, camPos);
                else DrawDimmed(orig, self, f, sLeaser, rCam, timeStacker, camPos);
            };
            On.DaddyCorruption.CorruptionTube.TubeGraphic.ApplyPalette += (orig, self, sLeaser, rCam, palette) =>
            {
                if (!(self.owner is DaddyCorruption.ClimbableCorruptionTube t)) { orig(self, sLeaser, rCam, palette); return; }
                float f = Fac(t.owner, TubeIndex(t.owner.climbTubes.IndexOf(t)));
                Dim(t.owner, f, () => orig(self, sLeaser, rCam, Faded(palette, f)));
            };
            LevelPainter.Uncolored = Greyed;
            Conditions.Extra["rotLeft"] = (v, game) => InRange(Remaining(game).Count, v);
            DialogueScript.Vars["rotLeft"] = game => Remaining(game).Count.ToString(CultureInfo.InvariantCulture);
            On.WorldLoader.HowManyOfThisCritterShouldRespawn += (orig, self, spawner, max) => DenStopped(self, spawner) ? 0 : orig(self, spawner, max);
            On.WorldLoader.ShouldThisCritterRespawn += (orig, self, spawner) => !DenStopped(self, spawner) && orig(self, spawner);
            On.AntiGravity.BrokenAntiGravity.Update += (orig, self) =>
            {
                if (!GravityFixed(self.game)) { orig(self); return; }
                self.on = true;
                self.from = self.to = self.progress = self.lights = self.lightsGetTo = 1f;
                self.counter = 400;
            };
            On.Redlight.Update += (orig, self, eu) =>
            {
                if (GravityFixed(self.room?.game)) { self.gravityDependent = true; self.powered = false; }
                orig(self, eu);
            };
            // SBCameraScroll 按房间名跳过重载关卡图，每局开始清掉它的记录，否则旧图挡住干净版
            On.RainWorldGame.ctor += (orig, self, manager) =>
            {
                Latest.SetTarget(self);
                foreach (List<string> names in SBCameraScroll.RoomCameraMod.level_texture_room_name_lists) names?.Clear();
                orig(self, manager);
            };
            On.WorldLoader.FindRoomFile += (orig, roomName, root, append, warn) =>
                (CleanImage(roomName, append) is string clean ? orig(roomName, root, clean, false) : null) ?? orig(roomName, root, append, warn);
            On.RoomSettings.Load_Timeline += (orig, self, timeline) =>
            {
                if (self.room?.game?.session is StoryGameSession && CleanFile(self.room) is string file) self.filePath = file;
                return orig(self, timeline);
            };
        }

        internal static (int total, int gone)? Progress(RainWorldGame game, string room)
        {
            if (!Read(game, room, out int tiles, out int tubes, out List<int> gone)) return null;
            return (tiles + tubes, gone.Count);
        }

        internal static float Tuning(string key) => ContentDb.Float(ContentDb.Obj(ContentDb.Game, "rotSpray"), key, 0f);

        internal static void Spray(Room room, Vector2 at)
        {
            if (room == null) return;
            SpraySpecks(room, at);
            if (!Table.TryGetValue(room, out Growth g)) return;
            IntVector2 c = room.GetTilePosition(at);
            var hit = new HashSet<int>();
            // 不用 Occupied：它漏掉四周对称的格（如一格宽竖井）
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    IntVector2 t = c + new IntVector2(dx, dy);
                    if (t.x >= 0 && t.x < room.TileWidth && g.Bulbs.ContainsKey(Index(room, t))) hit.Add(Index(room, t));
                }
            foreach (var h in g.Hangers) if (Near(h.tube, at)) hit.Add(h.tile);
            for (int k = 0; k < g.Dc.climbTubes.Count; k++) if (Near(g.Dc.climbTubes[k], at)) hit.Add(TubeIndex(k));
            bool changed = false;
            foreach (int i in hit) changed = Kill(g, i) || changed;
            if (changed) Save(room, g);
        }

        private static readonly Dictionary<string, HashSet<int>> SpeckFiles = new Dictionary<string, HashSet<int>>();
        private static readonly GameTable<Room, HashSet<int>> Greys = new GameTable<Room, HashSet<int>>();

        private static HashSet<int> SpeckTiles(string room)
        {
            if (!room.StartsWith("SS_", System.StringComparison.OrdinalIgnoreCase)) return null;
            if (SpeckFiles.TryGetValue(room, out HashSet<int> t)) return t;
            string file = AssetManager.ResolveFilePath("world" + System.IO.Path.DirectorySeparatorChar + "ss-rooms" + System.IO.Path.DirectorySeparatorChar
                + room.ToLowerInvariant() + "_rotspecks.txt");
            return SpeckFiles[room] = System.IO.File.Exists(file) ? new HashSet<int>(Cells(System.IO.File.ReadAllText(file).Trim())) : null;
        }

        private static ICollection<int> Greyed(Room room) =>
            room.game?.session is StoryGameSession && SpeckTiles(room.abstractRoom.name) != null
                ? Greys.GetValue(room, r => new HashSet<int>(Cells(SaveFlags.Value(r.game, SpeckKey + r.abstractRoom.name) ?? ""))) : null;

        private static void SpraySpecks(Room room, Vector2 at)
        {
            IntVector2 c = room.GetTilePosition(at);
            var near = new List<int>();
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++) near.Add(Index(room, c + new IntVector2(dx, dy)));
            GreySpecks(room, near);
        }

        private static void GreySpecks(Room room, IEnumerable<int> cells)
        {
            HashSet<int> tiles = SpeckTiles(room.abstractRoom.name);
            if (tiles == null || !(Greyed(room) is HashSet<int> grey)) return;
            List<int> hit = cells.Where(i => tiles.Contains(i) && grey.Add(i)).ToList();
            if (hit.Count == 0) return;
            LevelPainter.Repaint(room, hit);
            SaveFlags.SetValue(room.game, SpeckKey + room.abstractRoom.name, string.Join(".", grey.Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray()));
            MarkDone(room);
        }

        internal static bool Mine(Room room, Vector2 at)
        {
            if (room == null || !Table.TryGetValue(room, out Growth g)) return false;
            int i = int.MinValue;
            float best = float.MaxValue;
            foreach (DaddyCorruption.Bulb b in g.Dc.allBulbs)
            {
                float d = Vector2.Distance(b.pos, at);
                if (d < b.rad + 10f && d < best && g.Dead.ContainsKey(Index(room, b.tile))) { best = d; i = Index(room, b.tile); }
            }
            for (int k = 0; k < g.Dc.climbTubes.Count; k++)
                if (g.Dead.ContainsKey(TubeIndex(k)) && Near(g.Dc.climbTubes[k], at)) { i = TubeIndex(k); break; }
            if (i == int.MinValue) return false;
            Crumble(g, i);
            return true;
        }

        private static Status Of(DaddyCorruption.Bulb b)
        {
            if (b.owner.room == null || !Table.TryGetValue(b.owner.room, out Growth g)) return Status.Active;
            int i = Index(b.owner.room, b.tile);
            return g.Gone.Contains(i) ? Status.Gone : g.Dead.ContainsKey(i) ? Status.Dead : Status.Active;
        }


        private static bool Kill(Growth g, int i)
        {
            if (g.Dead.ContainsKey(i) || g.Gone.Contains(i)) return false;
            Room room = g.Dc.room;
            g.Dead[i] = room.game.clock + Mathf.RoundToInt(Tuning("crumbleSeconds") * 40f * Random.Range(1f, 1.5f));
            g.Dirty.Add(i);
            return true;
        }

        private static void Crumble(Growth g, int i)
        {
            if (!g.Dead.Remove(i)) return;
            g.Gone.Add(i);
        }

        private static void Tick(DaddyCorruption dc)
        {
            if (dc.room == null || !Table.TryGetValue(dc.room, out Growth g) || g.Dead.Count == 0) return;
            int clock = dc.room.game.clock;
            foreach (KeyValuePair<int, int> kv in g.Dead.ToList())
            {
                if (clock == kv.Value) Flakes(g, kv.Key);
                if (clock < kv.Value + CrumbleTicks) continue;
                Crumble(g, kv.Key);
            }
        }

        private static void Flakes(Growth g, int i)
        {
            var at = new List<Vector2>();
            if (i < 0)
            {
                DaddyCorruption.ClimbableCorruptionTube t = g.Dc.climbTubes[-1 - i];
                for (int j = 0; j < t.segments.GetLength(0); j += 3) at.Add(t.segments[j, 0]);
            }
            else if (g.Bulbs.TryGetValue(i, out List<DaddyCorruption.Bulb> bs)) at.AddRange(bs.Select(b => b.pos));
            foreach (Vector2 p in at)
                for (int n = 0; n < 2; n++) g.Dc.room.AddObject(new Spark(p + Custom.RNV() * Random.value * 6f, Custom.RNV() * Random.Range(0.5f, 2f), DeadColor, null, 10, 25));
        }

        private static float Fac(DaddyCorruption.Bulb b) => b.owner.room == null ? 0f : Fac(b.owner, Index(b.owner.room, b.tile));

        private static float Fac(DaddyCorruption dc, int i) =>
            dc.room != null && Table.TryGetValue(dc.room, out Growth g) && g.Dead.ContainsKey(i) ? 1f : 0f;

        private static void DrawDimmed(On.DaddyCorruption.Bulb.orig_DrawSprites orig, DaddyCorruption.Bulb self, float f, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos) =>
            Dim(self.owner, f, () => orig(self, sLeaser, rCam, timeStacker, camPos));

        private static void Dim(DaddyCorruption dc, float f, System.Action draw)
        {
            if (f <= 0f) { draw(); return; }
            Color e = dc.effectColor, y = dc.eyeColor, a = dc.effectColorA, b = dc.effectColorB;
            dc.effectColor = Color.Lerp(e, DeadColor, f);
            dc.eyeColor = Color.Lerp(y, DeadColor, f);
            dc.effectColorA = Color.Lerp(a, DeadColor, f);
            dc.effectColorB = Color.Lerp(b, DeadColor, f);
            try { draw(); }
            finally
            {
                dc.effectColor = e;
                dc.eyeColor = y;
                dc.effectColorA = a;
                dc.effectColorB = b;
            }
        }

        private static RoomPalette Faded(RoomPalette palette, float f)
        {
            palette.blackColor = Color.Lerp(palette.blackColor, DeadColor, BlackFade * f);
            return palette;
        }

        private static int Index(Room room, IntVector2 t) => t.x + t.y * room.TileWidth;

        private static int TubeIndex(int k) => -1 - k;

        private static bool Near(DaddyCorruption.CorruptionTube t, Vector2 at)
        {
            for (int j = 0; j < t.segments.GetLength(0); j++)
                if (Custom.DistLess(t.segments[j, 0], at, 15f)) return true;
            return false;
        }


        // rot:<房间> = 菌球格数:垂管数:清掉的.号（菌球格号 = x + y × 房间格宽）。

        private static bool Read(RainWorldGame game, string room, out int tiles, out int tubes, out List<int> gone)
        {
            string[] p = SaveFlags.Value(game, Key + room)?.Split(':');
            tiles = tubes = 0;
            gone = null;
            if (p == null || p.Length != 3) return false;
            tiles = Int(p[0]);
            tubes = Int(p[1]);
            gone = Cells(p[2]);
            return true;
        }

        internal static string MergeElsewhere(RainWorldGame game, string key, string value)
        {
            if (value != null && key.StartsWith(SpeckKey)) return MergeSpecks(game, key.Substring(SpeckKey.Length), value);
            if (value == null || !key.StartsWith(Key)) return value;
            string room = key.Substring(Key.Length);
            string[] p = value.Split(':');
            if (p.Length != 3) return value;
            var all = new List<int>(Cells(p[2]));
            if (Read(game, room, out _, out _, out List<int> had))
                foreach (int i in had) if (!all.Contains(i)) all.Add(i);
            Room r = game.world?.GetAbstractRoom(room)?.realizedRoom;
            if (r != null && Table.TryGetValue(r, out Growth g))
                foreach (int i in all) Kill(g, i);
            return p[0] + ":" + p[1] + ":" + string.Join(".", all.ConvertAll(i => i.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        private static string MergeSpecks(RainWorldGame game, string room, string value)
        {
            var all = new HashSet<int>(Cells(value));
            all.UnionWith(Cells(SaveFlags.Value(game, SpeckKey + room) ?? ""));
            Room r = game.world?.GetAbstractRoom(room)?.realizedRoom;
            if (r != null && Greyed(r) is HashSet<int> grey)
            {
                var added = all.Where(grey.Add).ToList();
                if (added.Count > 0) LevelPainter.Repaint(r, added);
            }
            return string.Join(".", all.Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        private static void Load(DaddyCorruption dc)
        {
            Room room = dc.room;
            var g = new Growth { Dc = dc };
            Table.Remove(room);
            Table.Add(room, g);
            foreach (DaddyCorruption.Bulb b in dc.allBulbs)
            {
                int i = Index(room, b.tile);
                if (!g.Bulbs.TryGetValue(i, out List<DaddyCorruption.Bulb> list)) g.Bulbs[i] = list = new List<DaddyCorruption.Bulb>();
                list.Add(b);
                if (b.leg != null) g.Hangers.Add((b.leg, Index(room, b.tile)));
                if (b.tendril != null) g.Hangers.Add((b.tendril, Index(room, b.tile)));
            }
            if (Read(room.game, room.abstractRoom.name, out _, out _, out List<int> gone))
            {
                g.Gone.UnionWith(gone);
                MarkDone(room);
            }
            else Save(room, g);
        }

        private static void Save(Room room, Growth g)
        {
            var gone = new List<string>();
            foreach (int i in g.Gone.Concat(g.Dead.Keys)) gone.Add(i.ToString(CultureInfo.InvariantCulture));
            string name = room.abstractRoom.name;
            SaveFlags.SetValue(room.game, Key + name, g.Dc.tiles.Count + ":" + g.Dc.climbTubes.Count + ":" + string.Join(".", gone.ToArray()));
            MarkDone(room);
        }

        private static void MarkDone(Room room)
        {
            string name = room.abstractRoom.name;
            if (room.world != null && SaveFlags.Value(room.game, DoneKey + name) == null && Cleared(room.world, room.game, name))
                SaveFlags.SetValue(room.game, DoneKey + name, Stages.Cycle(room.game).ToString(CultureInfo.InvariantCulture));
        }

        private static string CleanFile(Room room)
        {
            string file = AssetManager.ResolveFilePath("world" + System.IO.Path.DirectorySeparatorChar + "ss-rooms" + System.IO.Path.DirectorySeparatorChar
                + room.abstractRoom.name.ToLowerInvariant() + "_settings-rwclean.txt");
            return room.world != null && System.IO.File.Exists(file) && Cleaned(room.game, room.world, room.abstractRoom) ? file : null;
        }

        private static bool Cleaned(RainWorldGame game, World w, AbstractRoom room)
        {
            List<string> anchors = NearestRotRooms(w, game, room);
            return anchors.Count > 0 && anchors.All(a => DoneBefore(game, a));
        }

        /// <summary>出生房间在淡入期间就载入关卡图，这时新局还不是当前主循环，所以记最近创建的一局。</summary>
        private static readonly System.WeakReference<RainWorldGame> Latest = new System.WeakReference<RainWorldGame>(null);

        /// <summary>去腐化关卡图；雨世界与 SBCameraScroll 都经 FindRoomFile 找关卡图。</summary>
        private static string CleanImage(string roomName, string append)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(append ?? "", @"^_\d+\.png$")) return null;
            Latest.TryGetTarget(out RainWorldGame game);
            AbstractRoom room = game?.world?.GetAbstractRoom(roomName.ToUpperInvariant());
            return game?.session is StoryGameSession && game.world.region?.name == "SS" && room != null && Cleaned(game, game.world, room) ? "_rwclean" + append : null;
        }

        private static bool DoneBefore(RainWorldGame game, string room) =>
            int.TryParse(SaveFlags.Value(game, DoneKey + room), NumberStyles.Integer, CultureInfo.InvariantCulture, out int c) && c < Stages.Cycle(game);

        private static bool GravityFixed(RainWorldGame game) =>
            game?.session is StoryGameSession && game.world?.region?.name == "SS" && DoneBefore(game, GravityRoom);

        private static List<string> NearestRotRooms(World w, RainWorldGame game, AbstractRoom start)
        {
            var rot = new HashSet<string>(SprayRoomsOf(w, game).Select(r => r.name));
            var seen = new HashSet<int> { start.index };
            var layer = new List<AbstractRoom> { start };
            while (layer.Count > 0)
            {
                List<string> hit = layer.Where(r => rot.Contains(r.name)).Select(r => r.name).ToList();
                if (hit.Count > 0) return hit;
                var next = new List<AbstractRoom>();
                foreach (AbstractRoom r in layer)
                    foreach (int c in r.connections)
                        if (c > -1 && seen.Add(c) && w.GetAbstractRoom(c) is AbstractRoom n) next.Add(n);
                layer = next;
            }
            return new List<string>();
        }

        private static List<int> Cells(string s)
        {
            var r = new List<int>();
            foreach (string c in s.Split('.')) if (c.Length > 0) r.Add(Int(c));
            return r;
        }

        private static int Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;


        private static readonly GameTable<World, List<AbstractRoom>> RotRooms = new GameTable<World, List<AbstractRoom>>();

        private static List<AbstractRoom> RotRoomsOf(World w, RainWorldGame game) => RotRooms.GetValue(w, x =>
        {
            var l = new List<AbstractRoom>();
            foreach (AbstractRoom ar in x.abstractRooms)
            {
                var rs = new RoomSettings(WorldLoader.RoomNameManipulator(ar.FileName, game), x.region, false, false, game.TimelinePoint, game);
                if (rs.placedObjects.Exists(o => o.active && (o.type == PlacedObject.Type.Corruption || o.type == PlacedObject.Type.PassiveCorruption))) l.Add(ar);
            }
            return l;
        });

        private static List<AbstractRoom> SprayRoomsOf(World w, RainWorldGame game)
        {
            List<AbstractRoom> bulbs = RotRoomsOf(w, game);
            return w.abstractRooms.Where(r => r != null && (bulbs.Contains(r) || SpeckTiles(r.name) != null)).ToList();
        }

        private static bool BulbsCleared(RainWorldGame game, string room) =>
            Read(game, room, out int tiles, out int tubes, out List<int> gone)
            && (tiles > 0 ? gone.Count(i => i >= 0) : gone.Count) >= (tiles > 0 ? tiles : tubes) * Tuning("bulbShare");

        private static bool Cleared(World w, RainWorldGame game, string room) =>
            (!RotRoomsOf(w, game).Exists(r => r.name == room) || BulbsCleared(game, room))
            && (!(SpeckTiles(room) is HashSet<int> tiles) || Cells(SaveFlags.Value(game, SpeckKey + room) ?? "").Count(tiles.Contains) >= tiles.Count * Tuning("speckShare"));

        internal static List<string> Remaining(RainWorldGame game) => Remaining(game?.world, game);

        private static List<string> Remaining(World w, RainWorldGame game) =>
            w?.region?.name != "SS" ? new List<string>() : SprayRoomsOf(w, game).Where(r => !Cleared(w, game, r.name)).Select(r => r.name).ToList();

        private static bool DenStopped(WorldLoader loader, int spawnerId)
        {
            World w = loader.world;
            RainWorldGame game = loader.game;
            if (w == null || !(game?.session is StoryGameSession)) return false;
            World.CreatureSpawner s = loader.spawners.Find(x => x.SpawnerID == spawnerId);
            CreatureTemplate.Type type = s is World.SimpleSpawner ss ? ss.creatureType : s is World.Lineage l ? l.CurrentType(game.GetStorySession.saveState) : null;
            if (type == null || StaticWorld.GetCreatureTemplate(type).TopAncestor().type != CreatureTemplate.Type.DaddyLongLegs) return false;
            string room = w.GetAbstractRoom(s.den)?.name;
            bool stopped = RotRoomsOf(w, game).Exists(r => r.name == room) ? BulbsCleared(game, room) : w.region?.name == "SS" && Remaining(w, game).Count == 0;
            return stopped;
        }

        private static bool InRange(int n, object v) =>
            v is List<object> l && l.Count == 2 ? n >= System.Convert.ToInt32(l[0], CultureInfo.InvariantCulture) && n <= System.Convert.ToInt32(l[1], CultureInfo.InvariantCulture)
            : n == System.Convert.ToInt32(v, CultureInfo.InvariantCulture);


        private static void Paint(DaddyCorruption dc, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            if (dc.room == null || !Table.TryGetValue(dc.room, out Growth g) || sLeaser.sprites.Length == 0) return;
            foreach (int i in g.Dirty)
            {
                if (i < 0) dc.climbTubes[-1 - i].graphic.ApplyPalette(sLeaser, rCam, rCam.currentPalette);
                else if (g.Bulbs.TryGetValue(i, out List<DaddyCorruption.Bulb> bs)) foreach (DaddyCorruption.Bulb b in bs) b.ApplyPalette(sLeaser, rCam, rCam.currentPalette);
            }
            g.Dirty.Clear();
            if (g.Dead.Count + g.Gone.Count == 0) return;
            int clock = dc.room.game.clock;
            float Fade(int i) => g.Gone.Contains(i) ? 1f : g.Dead.TryGetValue(i, out int start) ? Mathf.InverseLerp(start, start + CrumbleTicks, clock) : 0f;
            foreach (DaddyCorruption.Bulb b in dc.allBulbs)
            {
                float f = Fade(Index(dc.room, b.tile));
                if (f <= 0f) continue;
                for (int s = b.firstSprite; s < b.firstSprite + b.totalSprites; s++)
                    Paint(sLeaser.sprites[s], f, s == b.firstSprite ? 0.6f : b.hasDot && s == b.dotSprite ? 0.2f : 1f);
                if (f < 1f) sLeaser.sprites[b.firstSprite].scale = b.rad / 8f * (1f - 0.6f * f);
            }
            for (int k = 0; k < dc.climbTubes.Count; k++)
            {
                float f = Fade(TubeIndex(k));
                if (f <= 0f) continue;
                DaddyCorruption.CorruptionTube.TubeGraphic t = dc.climbTubes[k].graphic;
                for (int s = t.firstSprite; s < t.firstSprite + t.sprites; s++) Paint(sLeaser.sprites[s], f, 1f);
            }
        }

        private static void Paint(FSprite sp, float fade, float alpha)
        {
            if (fade >= 1f) sp.isVisible = false;
            else sp.alpha = alpha * (1f - fade);
        }
    }
}
