using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 腐化：被喷枪喷死后崩解，清掉的记存档，并封堵 SS_D06 的进出管道。
    internal static class RotGrowth
    {
        private const string Key = "rot:", SealKey = "rotSeal:", Arena = "SS_D06";
        /// <summary>堵口按外侧房间命名：该房间与 SS_D06 之间的管道。</summary>
        private static readonly string[] Seals = { "SS_A18", "SS_B05" };
        private const float SealRad = 100f;
        private static readonly Color DeadColor = new Color(0.36f, 0.36f, 0.38f);
        private const float BlackFade = 0.15f;
        private const int Shades = 12;
        private const int CrumbleTicks = 20;
        private const int RecoverDelay = 20;

        private enum Status { Active, Dead, Gone }

        private sealed class Growth
        {
            internal DaddyCorruption Dc;
            internal readonly HashSet<int> Gone = new HashSet<int>();
            internal readonly Dictionary<int, int> Dead = new Dictionary<int, int>();
            internal readonly HashSet<int> Shielded = new HashSet<int>();
            internal readonly Dictionary<int, string> Seal = new Dictionary<int, string>();
            internal readonly List<(DaddyCorruption.CorruptionTube tube, int tile)> Hangers = new List<(DaddyCorruption.CorruptionTube, int)>();
            internal readonly Dictionary<int, (float seconds, int tick)> Sprayed = new Dictionary<int, (float, int)>();
            internal readonly Dictionary<int, int> Shade = new Dictionary<int, int>();
            internal readonly HashSet<int> Dirty = new HashSet<int>();
            internal readonly Dictionary<int, List<DaddyCorruption.Bulb>> Bulbs = new Dictionary<int, List<DaddyCorruption.Bulb>>();
        }

        private static readonly ConditionalWeakTable<Room, Growth> Table = new ConditionalWeakTable<Room, Growth>();

        internal static void Enable()
        {
            On.Room.ShortCutsReady += (orig, self) =>
            {
                orig(self);
                if (self.game?.session is StoryGameSession) PlantSeals(self);
            };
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
                if (self.hasEye) Dim(self.owner, Fac(self), () => orig(self, sLeaser, rCam, timeStacker, camPos));
                else orig(self, sLeaser, rCam, timeStacker, camPos);
            };
            On.DaddyCorruption.CorruptionTube.TubeGraphic.ApplyPalette += (orig, self, sLeaser, rCam, palette) =>
            {
                if (!(self.owner is DaddyCorruption.ClimbableCorruptionTube t)) { orig(self, sLeaser, rCam, palette); return; }
                float f = Fac(t.owner, TubeIndex(t.owner.climbTubes.IndexOf(t)));
                Dim(t.owner, f, () => orig(self, sLeaser, rCam, Faded(palette, f)));
            };
            // 不在屏幕上的生物换房间也不穿过堵着的管道（监视者穿墙走，不算）
            On.AbstractCreature.Move += (orig, self, to) =>
            {
                if (self.realizedCreature == null && to.room != self.pos.room && self.creatureTemplate.type != CreatureTemplate.Type.Overseer
                    && self.world?.game?.session is StoryGameSession && Sealed(self.world.game, self.world.GetAbstractRoom(self.pos)?.name, self.world.GetAbstractRoom(to)?.name)) return;
                orig(self, to);
            };
            Conditions.Extra["rotLeft"] = (v, game) => InRange(Remaining(game).Count, v);
            Conditions.Extra["rotAreas"] = (v, game) => InRange(Areas(game).Count, v);
            DialogueScript.Vars["rotLeft"] = game => Remaining(game).Count.ToString(CultureInfo.InvariantCulture);
            DialogueScript.Vars["rotArea"] = game => Areas(game).Count > 0 ? Areas(game)[0] : "";
            DialogueScript.Vars["rotArea2"] = game => Areas(game).Count > 1 ? Areas(game)[1] : "";
            On.WorldLoader.HowManyOfThisCritterShouldRespawn += (orig, self, spawner, max) => DenStopped(self, spawner) ? 0 : orig(self, spawner, max);
            On.WorldLoader.ShouldThisCritterRespawn += (orig, self, spawner) => !DenStopped(self, spawner) && orig(self, spawner);
            On.Creature.Update += (orig, self, eu) =>
            {
                if (self.enteringShortCut is IntVector2 e && self.room != null && self.room.lockedShortcuts.Contains(e)) self.enteringShortCut = null;
                orig(self, eu);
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
            if (room == null || !Table.TryGetValue(room, out Growth g)) return;
            IntVector2 c = room.GetTilePosition(at);
            var hit = new HashSet<int>();
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (g.Dc.Occupied(c + new IntVector2(dx, dy))) hit.Add(Index(room, c + new IntVector2(dx, dy)));
            foreach (var h in g.Hangers) if (Near(h.tube, at)) hit.Add(h.tile);
            for (int k = 0; k < g.Dc.climbTubes.Count; k++) if (Near(g.Dc.climbTubes[k], at)) hit.Add(TubeIndex(k));
            bool changed = false;
            foreach (int i in hit)
            {
                if (g.Dead.ContainsKey(i) || g.Gone.Contains(i) || g.Shielded.Contains(i)) continue;
                g.Sprayed.TryGetValue(i, out (float seconds, int tick) e);
                if (e.tick == room.game.clock) continue;
                g.Sprayed[i] = e = (e.seconds + 1f / 40f, room.game.clock);
                if (e.seconds < Tuning("growthSeconds")) Touch(g, i);
                else changed = Kill(g, i) || changed;
            }
            if (changed) Save(room, g);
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
            if (g.Seal.TryGetValue(i, out string seal))
                foreach (int k in g.Seal.Where(kv => kv.Value == seal).Select(kv => kv.Key).ToList()) Crumble(g, k);
            else Crumble(g, i);
            AutoTest.Runner.Trace($"rot mined {i} in {room.abstractRoom.name}");
            return true;
        }

        internal static void Shield(Room room, IntVector2 tile, bool on)
        {
            if (!Table.TryGetValue(room, out Growth g)) return;
            if (on) g.Shielded.Add(Index(room, tile));
            else g.Shielded.Remove(Index(room, tile));
        }

        internal static void Grey(Room room, IEnumerable<IntVector2> tiles)
        {
            if (!Table.TryGetValue(room, out Growth g)) return;
            foreach (IntVector2 t in tiles)
                if (!g.Seal.ContainsKey(Index(room, t))) Kill(g, Index(room, t));
            Save(room, g);
        }

        internal static bool Alive(DaddyCorruption.Bulb b) => Of(b) == Status.Active;

        private static Status Of(DaddyCorruption.Bulb b)
        {
            if (b.owner.room == null || !Table.TryGetValue(b.owner.room, out Growth g)) return Status.Active;
            int i = Index(b.owner.room, b.tile);
            return g.Gone.Contains(i) ? Status.Gone : g.Dead.ContainsKey(i) ? Status.Dead : Status.Active;
        }


        // 死去：记下开始崩解的 tick（每格错开一点）；堵口一格死去整团死去，并记堵口已开（管口等整团崩解完才开）
        private static bool Kill(Growth g, int i)
        {
            if (g.Dead.ContainsKey(i) || g.Gone.Contains(i)) return false;
            Room room = g.Dc.room;
            g.Dead[i] = room.game.clock + Mathf.RoundToInt(Tuning("crumbleSeconds") * 40f * Random.Range(1f, 1.5f));
            g.Sprayed.Remove(i);
            Touch(g, i);
            AutoTest.Runner.Trace($"rot dead {i} in {room.abstractRoom.name}");
            if (g.Seal.TryGetValue(i, out string seal) && SealState(room.game, seal) != Status.Gone)
            {
                SaveFlags.SetValue(room.game, SealKey + seal, "open");
                foreach (int k in g.Seal.Where(kv => kv.Value == seal).Select(kv => kv.Key).ToList()) Kill(g, k);
            }
            return true;
        }

        private static void Crumble(Growth g, int i)
        {
            if (!g.Dead.Remove(i)) return;
            g.Gone.Add(i);
            g.Shade.Remove(i);
            if (g.Seal.TryGetValue(i, out string seal) && g.Seal.All(kv => kv.Value != seal || g.Gone.Contains(kv.Key))) Unlock(g.Dc.room.game, seal);
        }

        private static void Tick(DaddyCorruption dc)
        {
            if (dc.room == null || !Table.TryGetValue(dc.room, out Growth g) || g.Sprayed.Count + g.Dead.Count == 0) return;
            int clock = dc.room.game.clock;
            float back = 1f / 40f / Mathf.Max(Tuning("recoverSlowdown"), 0.01f);
            foreach (int i in g.Sprayed.Keys.ToList())
            {
                (float seconds, int tick) e = g.Sprayed[i];
                if (clock - e.tick <= RecoverDelay) continue;
                if (e.seconds <= back) g.Sprayed.Remove(i);
                else g.Sprayed[i] = (e.seconds - back, e.tick);
                Touch(g, i);
            }
            foreach (KeyValuePair<int, int> kv in g.Dead.ToList())
            {
                if (clock == kv.Value) Flakes(g, kv.Key);
                if (clock < kv.Value + CrumbleTicks) continue;
                Crumble(g, kv.Key);
                AutoTest.Runner.Trace($"rot crumbled {kv.Key} in {dc.room.abstractRoom.name}");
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

        private static void Touch(Growth g, int i)
        {
            float f = g.Dead.ContainsKey(i) ? 1f : g.Sprayed.TryGetValue(i, out (float seconds, int tick) e) ? e.seconds / Mathf.Max(Tuning("growthSeconds"), 0.01f) : 0f;
            int level = Mathf.Clamp(Mathf.RoundToInt(f * Shades), 0, Shades);
            g.Shade.TryGetValue(i, out int had);
            if (level == had) return;
            if (level == 0) g.Shade.Remove(i);
            else g.Shade[i] = level;
            g.Dirty.Add(i);
        }

        private static float Fac(DaddyCorruption.Bulb b) => b.owner.room == null ? 0f : Fac(b.owner, Index(b.owner.room, b.tile));

        private static float Fac(DaddyCorruption dc, int i) =>
            dc.room != null && Table.TryGetValue(dc.room, out Growth g) && g.Shade.TryGetValue(i, out int level) ? level / (float)Shades : 0f;

        // 按效果色、眼色与黑色混出各部位的颜色：画的期间把前两者换向死灰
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


        private static IEnumerable<string> SealsOf(Room room, bool outerOnly)
        {
            string name = room.abstractRoom.name;
            foreach (string s in Seals)
                if (name == s || (!outerOnly && name == Arena)) yield return s;
        }

        private static bool Sealed(RainWorldGame game, string a, string b)
        {
            foreach (string s in Seals)
                if (((a == s && b == Arena) || (a == Arena && b == s)) && SealState(game, s) != Status.Gone) return true;
            return false;
        }

        private static IntVector2? Entrance(Room room, string seal)
        {
            string other = room.abstractRoom.name == Arena ? seal : Arena;
            int[] conn = room.abstractRoom.connections;
            foreach (ShortcutData s in room.shortcuts)
                if (s.shortCutType == ShortcutData.Type.RoomExit && s.destNode >= 0 && s.destNode < conn.Length && conn[s.destNode] > -1
                    && room.world.GetAbstractRoom(conn[s.destNode])?.name == other) return s.StartTile;
            return null;
        }

        private static Vector2 SealCenter(Room room, IntVector2 entrance)
        {
            foreach (PlayerSys.PipeInteract.Zone z in PlayerSys.PipeInteract.For(room))
                if (z.Entrance == entrance) return room.MiddleOfTile(z.Mouth);
            return room.MiddleOfTile(entrance);
        }

        private static Status SealState(RainWorldGame game, string seal)
        {
            return SaveFlags.Value(game, SealKey + seal) == null ? Status.Active : Status.Gone;
        }

        private static void PlantSeals(Room room)
        {
            foreach (string seal in SealsOf(room, false))
            {
                if (SealState(room.game, seal) == Status.Gone || !(Entrance(room, seal) is IntVector2 m)) continue;
                room.lockedShortcuts.Add(m);
                if (room.abstractRoom.name == Arena) continue;
                DaddyCorruption dc = null;
                foreach (UpdatableAndDeletable u in room.updateList)
                    if (u is DaddyCorruption d) dc = d;
                if (dc == null) room.AddObject(dc = new DaddyCorruption(room));
                dc.places.Add(new PlacedObject(PlacedObject.Type.Corruption, new PlacedObject.ResizableObjectData(null) { handlePos = new Vector2(SealRad, 0f) })
                    { pos = SealCenter(room, m) });
            }
        }

        private static void Unlock(RainWorldGame game, string seal)
        {
            foreach (string name in new[] { seal, Arena })
            {
                Room room = game.world?.GetAbstractRoom(name)?.realizedRoom;
                if (room != null && Entrance(room, seal) is IntVector2 m) room.lockedShortcuts.Remove(m);
            }
            AutoTest.Runner.Trace($"rot seal {seal} open");
        }

        // rot:<房间> = 菌球格数:垂管数:清掉的.号（菌球格号 = x + y × 房间格宽，垂管见 TubeIndex）；rotSeal:<堵口> = open。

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

        private static void Load(DaddyCorruption dc)
        {
            Room room = dc.room;
            var g = new Growth { Dc = dc };
            Table.Remove(room);
            Table.Add(room, g);
            foreach (string seal in SealsOf(room, true))
            {
                if (!(Entrance(room, seal) is IntVector2 m)) continue;
                bool open = SealState(room.game, seal) == Status.Gone;
                Vector2 center = SealCenter(room, m);
                foreach (IntVector2 t in dc.tiles)
                {
                    if (!Custom.DistLess(room.MiddleOfTile(t), center, SealRad)) continue;
                    int i = Index(room, t);
                    g.Seal[i] = seal;
                    if (open) g.Gone.Add(i);
                }
            }
            foreach (DaddyCorruption.Bulb b in dc.allBulbs)
            {
                int i = Index(room, b.tile);
                if (!g.Bulbs.TryGetValue(i, out List<DaddyCorruption.Bulb> list)) g.Bulbs[i] = list = new List<DaddyCorruption.Bulb>();
                list.Add(b);
                if (b.leg != null) g.Hangers.Add((b.leg, Index(room, b.tile)));
                if (b.tendril != null) g.Hangers.Add((b.tendril, Index(room, b.tile)));
            }
            if (Read(room.game, room.abstractRoom.name, out _, out _, out List<int> gone))
                foreach (int i in gone) { if (!g.Seal.ContainsKey(i)) g.Gone.Add(i); }
            else Save(room, g);
            AutoTest.Runner.Trace($"rot loaded {room.abstractRoom.name}: {dc.tiles.Count} tiles, {dc.climbTubes.Count} tubes, {g.Hangers.Count} legs, {g.Seal.Count} sealed, {g.Gone.Count} gone");
        }

        private static void Save(Room room, Growth g)
        {
            var gone = new List<string>();
            foreach (int i in g.Gone.Concat(g.Dead.Keys)) if (!g.Seal.ContainsKey(i)) gone.Add(i.ToString(CultureInfo.InvariantCulture));
            int tiles = 0;
            foreach (IntVector2 t in g.Dc.tiles) if (!g.Seal.ContainsKey(Index(room, t))) tiles++;
            SaveFlags.SetValue(room.game, Key + room.abstractRoom.name,
                tiles + ":" + g.Dc.climbTubes.Count + ":" + string.Join(".", gone.ToArray()));
        }

        private static List<int> Cells(string s)
        {
            var r = new List<int>();
            foreach (string c in s.Split('.')) if (c.Length > 0) r.Add(Int(c));
            return r;
        }

        private static int Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;


        private const string OtherDensFlag = "ss_other_longlegs_dens_stopped";

        private static readonly ConditionalWeakTable<World, List<AbstractRoom>> RotRooms = new ConditionalWeakTable<World, List<AbstractRoom>>();

        private static List<AbstractRoom> RotRoomsOf(World w, RainWorldGame game) => RotRooms.GetValue(w, x =>
        {
            var l = new List<AbstractRoom>();
            foreach (AbstractRoom ar in x.abstractRooms)
            {
                var rs = new RoomSettings(WorldLoader.RoomNameManipulator(ar.FileName, game), x.region, false, false, game.TimelinePoint, game);
                if (rs.placedObjects.Exists(o => o.active && (o.type == PlacedObject.Type.Corruption || o.type == PlacedObject.Type.PassiveCorruption))) l.Add(ar);
            }
            AutoTest.Runner.Trace($"rot rooms in {x.name}: {string.Join(" ", l.ConvertAll(r => r.name + "/" + (r.subregionName ?? "-")).ToArray())}");
            return l;
        });

        private static bool Cleared(RainWorldGame game, string room) =>
            Read(game, room, out int tiles, out int tubes, out List<int> gone)
            && (tiles > 0 ? gone.Count(i => i >= 0) >= tiles : gone.Count >= tubes)
            && (System.Array.IndexOf(Seals, room) < 0 || SealState(game, room) != Status.Active);

        internal static List<string> Remaining(RainWorldGame game)
        {
            var left = new List<string>();
            World w = game?.world;
            if (w?.region?.name != "SS") return left;
            foreach (AbstractRoom ar in RotRoomsOf(w, game))
                if (!Cleared(game, ar.name)) left.Add(ar.subregionName);
            return left;
        }

        internal static void StopOtherDens(RainWorldGame game) => Story.Set(OtherDensFlag, true, game);

        private static bool DenStopped(WorldLoader loader, int spawnerId)
        {
            World w = loader.world;
            RainWorldGame game = loader.game;
            if (w?.region?.name != "SS" || !(game?.session is StoryGameSession)) return false;
            World.CreatureSpawner s = loader.spawners.Find(x => x.SpawnerID == spawnerId);
            CreatureTemplate.Type type = s is World.SimpleSpawner ss ? ss.creatureType : s is World.Lineage l ? l.CurrentType(game.GetStorySession.saveState) : null;
            if (type == null || StaticWorld.GetCreatureTemplate(type).TopAncestor().type != CreatureTemplate.Type.DaddyLongLegs) return false;
            string room = w.GetAbstractRoom(s.den)?.name;
            bool stopped = RotRoomsOf(w, game).Exists(r => r.name == room) ? Cleared(game, room) : Story.Get(OtherDensFlag, game);
            AutoTest.Runner.Trace($"longlegs den {spawnerId} in {room}: {(stopped ? "stopped" : "respawns")}");
            return stopped;
        }

        /// <summary>还剩的房间所在的子区域显示名，按房间顺序去重：雨世界译名形如“五块卵石（不幸的发展）”，取括号里的；没有子区域为“我的主结构”。</summary>
        private static List<string> Areas(RainWorldGame game)
        {
            var r = new List<string>();
            foreach (string sub in Remaining(game))
            {
                string name = string.IsNullOrEmpty(sub) ? Lang.Get("dialogue.fp.mainStructure") : Lang.RainWorld(sub) ?? sub;
                int open = name.IndexOfAny(new[] { '(', '（' }), close = name.LastIndexOfAny(new[] { ')', '）' });
                if (open >= 0 && close > open) name = name.Substring(open + 1, close - open - 1);
                if (!r.Contains(name)) r.Add(name);
            }
            return r;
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
