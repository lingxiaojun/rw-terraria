using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 步骤注册表：工厂接收步骤参数，返回每 tick 调用一次的函数，返回 true 表示该步完成。
    internal static class Steps
    {
        private static readonly Dictionary<string, Func<StepArgs, Func<bool>>> Factories = new Dictionary<string, Func<StepArgs, Func<bool>>>();
        private static bool _registered;

        internal static void Register(string type, Func<StepArgs, Func<bool>> factory) => Factories[type] = factory;

        /// <summary>只在临时场景会话里调用，正常启动不注册这些步骤及其钩子。</summary>
        internal static void RegisterAll()
        {
            if (_registered) return;
            _registered = true;
            foreach (Type t in Core.ModTypes.All)
            {
                if (t.Namespace != "RwTerraria.AutoTest" || t == typeof(Steps)) continue;
                var m = t.GetMethod("Register", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (m == null || m.GetParameters().Length != 0) continue;
                m.Invoke(null, null);
            }
        }

        private static void MineBlock(Room room, IntVector2 c, int w, int h, int dy)
        {
            WorldSys.FineGrid g = WorldSys.FineGrid.For(room);
            int dug = 0;
            for (int tx = c.x - w / 2; tx <= c.x + w / 2; tx++)
                for (int ty = c.y + dy; ty < c.y + dy + h; ty++)
                    for (int ox = 0; ox < 2; ox++)
                        for (int oy = 0; oy < 2; oy++)
                            if (g.Dig(tx * 2 + ox, ty * 2 + oy) == WorldSys.EditResult.Changed) dug++;
            Runner.Write($"mine: dug {dug} subcells around ({c.x},{c.y})");
        }

        internal static Func<bool> Create(StepArgs step)
        {
            string type = step.Str("type", "");
            if (!Factories.TryGetValue(type, out var factory)) throw new ArgumentException($"unknown step type '{type}'");
            return factory(step);
        }

        internal static IntVector2? FindStandable(Room room, IntVector2 near)
        {
            IntVector2? best = null;
            int bestD = int.MaxValue;
            foreach (bool dry in new[] { true, false })
            {
                foreach (int width in new[] { 3, 1 })
                {
                    for (int x = 3; x < room.TileWidth - 3; x++)
                        for (int y = 1; y < room.TileHeight - 5; y++)
                        {
                            if (!Standable(room, x, y, width, dry)) continue;
                            int d = Math.Abs(x - near.x) + Math.Abs(y - near.y);
                            if (d < bestD) { bestD = d; best = new IntVector2(x, y); }
                        }
                    if (best.HasValue) return best;
                }
            }
            return null;
        }

        internal static bool Standable(Room room, int x, int y, int width, bool dry)
        {
            WorldSys.FineGrid g = WorldSys.FineGrid.For(room);
            for (int k = -(width / 2); k <= width / 2; k++)
            {
                int tx = x + k;
                if (room.GetTile(tx, y - 1).Terrain != Room.Tile.TerrainType.Solid) return false;
                for (int dy = 0; dy <= 2; dy++)
                {
                    Room.Tile t = room.GetTile(tx, y + dy);
                    if (t.Terrain != Room.Tile.TerrainType.Air || t.AnyBeam || t.shortCut > 0 || g.Solid(tx * 2, (y + dy) * 2)) return false;
                }
            }
            return !dry || !room.water || room.FloatWaterLevel(new Vector2(x * 20f, y * 20f)) <= y * 20f - 200f;
        }

        internal static void Screenshot(string label)
        {
            string file = Path.Combine(Runner.OutputDir, $"{Runner.StepIndex:00}_{label}.png");
            FrameShot.Save(file);
            Runner.Write($"screenshot -> {file}");
        }

        private static Func<bool> Done => () => true;

        private static Func<bool> ForTicks(int ticks, Action each = null) => () =>
        {
            each?.Invoke();
            return --ticks <= 0;
        };

        static Steps()
        {
            Register("wait", a => ForTicks(a.Int("ticks", 40)));

            Register("screenshot", a =>
            {
                Screenshot(a.Str("label", "shot"));
                // 截图在帧末才抓取，下一帧再走下一步，否则后面步骤的改动会进到这张图里。
                int frame = Time.frameCount;
                return () => Time.frameCount > frame;
            });


            Register("expectCount", a =>
            {
                string kind = a.Str("kind", "");
                Room room = Runner.Room;
                int n = 0;
                foreach (AbstractCreature ac in room.abstractRoom.creatures)
                    if (ac.creatureTemplate.type.value == kind) n++;
                foreach (UpdatableAndDeletable u in room.updateList)
                    if (!(u is Creature) && !u.slatedForDeletetion && u.GetType().Name == kind) n++;
                string what = $"count {kind} = {n}";
                if (n >= a.Int("min", 0) && n <= a.Int("max", int.MaxValue)) Runner.Write("PASS " + what);
                else Runner.Fail(what);
                return Done;
            });






            Register("hideHud", a =>
            {
                RoomCamera cam = Runner.Room.game.cameras[0];
                cam.ReturnFContainer("HUD").isVisible = cam.ReturnFContainer("HUD2").isVisible = false;
                return Done;
            });

            Register("spawn", a =>
            {
                Room room = Runner.Room;
                string monster = a.Str("monster", null), name = a.Str("creature", "");
                CreatureTemplate.Type type = null;
                if (monster == null)
                {
                    if (!ExtEnumBase.TryParse(typeof(CreatureTemplate.Type), name, true, out ExtEnumBase t)) throw new ArgumentException($"unknown creature '{name}'");
                    type = (CreatureTemplate.Type)t;
                }
                EntityID NewId() => a.Has("id") ? new EntityID(a.Tile("id").x, a.Tile("id").y) : room.game.GetNewID();
                AbstractCreature New(WorldCoordinate at)
                {
                    AbstractCreature c = monster != null
                        ? Creatures.Monsters.Create(monster, room.world, at, NewId()) ?? throw new ArgumentException($"cannot spawn monster '{monster}'")
                        : new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(type), null, at, NewId());
                    if (a.Bool("gear")) (c.abstractAI as ScavengerAbstractAI)?.InitGearUp();
                    return c;
                }
                AbstractRoom other = a.Has("room") ? room.world.GetAbstractRoom(a.Str("room", "")) : null;
                if (other != null && other != room.abstractRoom)
                {
                    IntVector2 at = a.Has("tile") ? a.Tile("tile") : new IntVector2(other.size.x / 2, other.size.y / 2);
                    AbstractCreature oc = New(new WorldCoordinate(other.index, at.x, at.y, -1));
                    other.AddEntity(oc);
                    if (other.realizedRoom != null) oc.RealizeInRoom();
                    Runner.Write($"spawned {monster ?? name} in {other.name} at {at}");
                    return Done;
                }
                IntVector2 tile = a.Has("tile") ? a.Tile("tile") : room.GetTilePosition(Runner.Player.mainBodyChunk.pos) + (a.Has("offset") ? a.Tile("offset") : new IntVector2(0, 0));
                if (a.Bool("stand")) tile = FindStandable(room, tile) ?? tile;
                if (room.GetTile(tile).Solid) throw new ArgumentException($"tile {tile} is solid");
                AbstractCreature ac = New(room.GetWorldCoordinate(tile));
                room.abstractRoom.AddEntity(ac);
                ac.RealizeInRoom();
                if (a.Str("squad", null) == "protect") Creatures.ScavengerSquads.Protect(ac, Runner.Player.abstractCreature);
                Runner.Write($"spawned {Creatures.Monsters.Of(ac)} ({ac.creatureTemplate.type}) at {tile}");
                return Done;
            });

            Register("hold", a =>
            {
                var keys = new HashSet<TerraAction>();
                foreach (object k in a.List("keys")) keys.Add((TerraAction)Enum.Parse(typeof(TerraAction), Convert.ToString(k), true));
                int ticks = a.Int("ticks", 40);
                bool release = !a.Has("release") || a.Bool("release");
                return () =>
                {
                    bool done = --ticks < 0;
                    TerraInput.HeldOverride = done && release ? new HashSet<TerraAction>() : keys;
                    return done;
                };
            });

            // 光标格坐标可带小数，细格中心为 .25/.75；screen 为屏幕坐标（左上原点）。
            Register("aim", a =>
            {
                if (a.Has("screen"))
                {
                    var s = a.List("screen");
                    TerraInput.MouseScreenOverride = new Vector2(Convert.ToSingle(s[0]), Futile.screen.pixelHeight - Convert.ToSingle(s[1]));
                    return Done;
                }
                float x = a.Float("x", 3f) * 20f, y = a.Float("y", 0f) * 20f;
                Vector2? at = null;
                if (a.Has("at"))
                {
                    var l = a.List("at");
                    at = new Vector2(Convert.ToSingle(l[0]), Convert.ToSingle(l[1])) * 20f;
                }
                return () =>
                {
                    Vector2 rel = Runner.Player.mainBodyChunk.pos + new Vector2(x, y);
                    if (a.Has("atY")) rel.y = a.Float("atY", 0f) * 20f;
                    if (a.Has("monster"))
                    {
                        Creature best = null;
                        int side = a.Int("side", 0);
                        foreach (AbstractCreature ac in Runner.Room.abstractRoom.creatures)
                            if (ac.realizedCreature is Creature c && !c.dead && Creatures.Monsters.Of(c) == a.Str("monster", "")
                                && (best == null || (side == 0 ? Vector2.Distance(c.mainBodyChunk.pos, Runner.Player.mainBodyChunk.pos) < Vector2.Distance(best.mainBodyChunk.pos, Runner.Player.mainBodyChunk.pos) : (c.mainBodyChunk.pos.x - best.mainBodyChunk.pos.x) * side > 0f)))
                                best = c;
                        if (best != null) rel = best.mainBodyChunk.pos + new Vector2(0f, a.Float("lead", 0f) * Mathf.Abs(best.mainBodyChunk.pos.x - Runner.Player.mainBodyChunk.pos.x));
                    }
                    TerraInput.MouseScreenOverride = TerraScale.RoomToScreen(Runner.Game.cameras[0], at ?? rel);
                    return true;
                };
            });

            Register("give", a =>
            {
                PlayerInventory inv = PlayerInventory.For(Runner.Player);
                var item = new ItemStack(a.Int("item", 0), a.Int("stack", 1)) { Data = a.Has("data") ? a.Str("data", "") : null };
                if (a.Has("armor")) inv.Armor[a.Int("armor", 0)] = item;
                else if (a.Has("accessory")) inv.Accessories[a.Int("accessory", 0)] = item;
                else if (a.Has("vanity")) inv.VanityArmor[a.Int("vanity", 0)] = item;
                else if (a.Has("vanityAccessory")) inv.VanityAccessories[a.Int("vanityAccessory", 0)] = item;
                else if (a.Has("guide")) UI.NpcUi.GuideItem = item;
                else if (a.Has("chest")) { if (Chests.Open != null) Chests.Open.Items[a.Int("chest", 0)] = item; else Runner.Fail("give: no open chest"); }
                else inv.Slots[a.Has("slot") ? a.Int("slot", 0) : inv.Selected] = item;
                return Done;
            });


            // 开局睡着的猫要真实键盘输入才醒，这里直接唤醒。
            Register("wake", a =>
            {
                Runner.Player.sleepCounter = 0;
                return Done;
            });

            Register("camera", a =>
            {
                Player p = Runner.Player;
                Room room = p.room;
                int index = a.Int("index", 0);
                if (index < 0 || index >= room.cameraPositions.Length) { Runner.Fail($"camera: {room.abstractRoom.name} has {room.cameraPositions.Length} cameras"); return Done; }
                RoomCamera cam = room.game.cameras[0];
                Vector2 center = room.cameraPositions[index] + new Vector2(700f, 400f);
                IntVector2? spot = FindStandable(room, room.GetTilePosition(center));
                Vector2 hold = spot.HasValue ? room.MiddleOfTile(spot.Value) + new Vector2(0f, -5f) : center;
                if (Mathf.Abs(hold.x - center.x) > 500f || Mathf.Abs(hold.y - center.y) > 280f) hold = center;
                int t = 0;
                return () =>
                {
                    p.SuperHardSetPosition(hold);
                    foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
                    if (cam.currentCameraPosition != index) cam.MoveCamera(room, index);
                    return ++t >= 20 && cam.currentCameraPosition == index || t >= 200;
                };
            });

            Register("teleport", a =>
            {
                Player p = Runner.Player;
                Vector2 at = p.room.MiddleOfTile(a.Tile("tile"));
                return ForTicks(a.Int("ticks", 1), () =>
                {
                    p.SuperHardSetPosition(at);
                    foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
                });
            });


            // 开战满 4 秒部件才出齐。
            Register("boss", a =>
            {
                string id = a.Str("id", "");
                Bosses.Boss b = Bosses.BossDirector.Get(id);
                if (a.Bool("hold")) Bosses.BossDirector.Restart(Runner.Game, id, false);
                if (a.Bool("start") && !Bosses.BossDirector.Restart(Runner.Game, id)) Runner.Fail("boss: cannot restart " + id);
                if (a.Has("move") && !(b?.ForceMove(a.Str("move", ""), Runner.Player) ?? false)) Runner.Fail("boss: move refused " + a.Str("move", ""));
                if (!a.Bool("report")) return Done;
                int waited = 0, fought = 0;
                return () =>
                {
                    if (b?.State != Bosses.BossState.Fight && b?.State != Bosses.BossState.Present) { if (++waited <= 2400) return false; Runner.Fail("boss: no fight " + id); return true; }
                    if (++fought < 160) return false;
                    string bar = b.BarLife(out int life, out int max) ? $"{life}/{max}" : "-";
                    Runner.Write($"boss life {id}: body {b.Health?.Life}/{b.Health?.LifeMax}, defense {b.Health?.Defense}, bar {bar}");
                    return true;
                };
            });





            Register("infiniteFlight", a =>
            {
                Runner.Background.Add(() =>
                {
                    PlayerSys.TerraBody.Of(Runner.Player)?.RefillWings();
                    return false;
                });
                return Done;
            });


            Register("quit", a =>
            {
                Runner.Quit("quit step");
                return () => false;
            });
        }
    }

    internal class AutoTestController : Player.PlayerController
    {
        public override Player.InputPackage GetInput() => PlayerSys.MovementModule.Neutral;
    }

    internal class StepArgs
    {
        private readonly Dictionary<string, object> _d;

        internal StepArgs(Dictionary<string, object> d) => _d = d ?? new Dictionary<string, object>();

        internal bool Has(string key) => _d.ContainsKey(key);
        internal string Str(string key, string def) => _d.TryGetValue(key, out object v) ? Convert.ToString(v) : def;
        internal int Int(string key, int def) => _d.TryGetValue(key, out object v) ? Convert.ToInt32(v) : def;
        internal float Float(string key, float def) => _d.TryGetValue(key, out object v) ? Convert.ToSingle(v, CultureInfo.InvariantCulture) : def;
        internal bool Bool(string key) => _d.TryGetValue(key, out object v) && Convert.ToBoolean(v);
        internal Dictionary<string, object> Obj(string key) => _d.TryGetValue(key, out object v) ? v as Dictionary<string, object> : null;
        internal List<object> List(string key) => _d.TryGetValue(key, out object v) ? (List<object>)v : new List<object>();
        internal List<string> Strs(string key) => List(key).ConvertAll(o => Convert.ToString(o));

        internal IntVector2 Tile(string key)
        {
            List<object> l = List(key);
            return new IntVector2(Convert.ToInt32(l[0]), Convert.ToInt32(l[1]));
        }

        public override string ToString() => Json.Serialize(_d);
    }
}
