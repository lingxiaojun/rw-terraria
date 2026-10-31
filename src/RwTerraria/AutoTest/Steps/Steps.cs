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

        /// <summary>反射收集 AutoTest 命名空间里全部 XxxSteps.Register() 并调用一次；只在临时场景会话里调用，正常启动不注册这些步骤及其钩子。</summary>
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

        internal static void ReleaseInput()
        {
            TerraInput.HeldOverride = new HashSet<TerraAction>();
            TerraInput.MouseScreenOverride = null;
        }

        internal static void Screenshot(string label)
        {
            string file = Path.Combine(Runner.OutputDir, $"{Runner.StepIndex:00}_{label}.png");
            ScreenCapture.CaptureScreenshot(file);
            Runner.Write($"screenshot -> {file}");
        }

        internal static bool SelectItem(PlayerInventory inv, int item)
        {
            for (int i = 0; i < PlayerInventory.MainSlots; i++)
                if (inv.Slots[i]?.Type == item)
                {
                    int dst = PlayerInventory.HotbarSlots - 1;
                    if (i != dst)
                    {
                        ItemStack tmp = inv.Slots[dst];
                        inv.Slots[dst] = inv.Slots[i];
                        inv.Slots[i] = tmp;
                    }
                    inv.Selected = dst;
                    return true;
                }
            return false;
        }

        internal static int CountItem(PlayerInventory inv, int type)
        {
            int n = 0;
            for (int i = 0; i < PlayerInventory.MainSlots; i++)
                if (inv.Slots[i]?.Type == type) n += inv.Slots[i].Stack;
            return n;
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
                // 截图在帧末才抓取，多等一帧
                return ForTicks(2);
            });

            // spawn：monster 为怪 id（按其身体生成并登记），creature 为雨世界生物类型（所属的怪按刷怪规则判定）；id 为 [spawner, number] 时用这个 EntityID；
            // tile 为绝对格坐标，否则 offset 为相对玩家所在格的偏移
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
                AbstractCreature New(WorldCoordinate at) => monster != null
                    ? Creatures.Monsters.Create(monster, room.world, at, NewId()) ?? throw new ArgumentException($"cannot spawn monster '{monster}'")
                    : new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(type), null, at, NewId());
                // room 给了且不是当前房间：只放进那个抽象房间，等它实体化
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
                AbstractCreature ac = New(room.GetWorldCoordinate(tile));
                room.abstractRoom.AddEntity(ac);
                ac.RealizeInRoom();
                Runner.Write($"spawned {Creatures.Monsters.Of(ac)} ({ac.creatureTemplate.type}) at {tile}");
                return Done;
            });

            // setFood：胃里食物设为 food；startShelter 为 false 时清除"仍在起点避难所"，不靠雨即可冬眠
            Register("setFood", a =>
            {
                Player p = Runner.Player;
                p.playerState.foodInStomach = a.Int("food", 4);
                p.stillInStartShelter = a.Bool("startShelter");
                return Done;
            });

            // wake：开局睡着的猫要真实键盘输入才醒，这里直接唤醒
            Register("wake", a =>
            {
                Runner.Player.sleepCounter = 0;
                return Done;
            });

            // camera index：玩家传到当前房间第 index 个机位中心附近能站的地方（镜头跟随玩家），截房间全貌用
            Register("camera", a =>
            {
                Player p = Runner.Player;
                Room room = p.room;
                int index = a.Int("index", 0);
                if (index < 0 || index >= room.cameraPositions.Length) { Runner.Fail($"camera: {room.abstractRoom.name} has {room.cameraPositions.Length} cameras"); return Done; }
                Vector2 center = room.cameraPositions[index] + new Vector2(700f, 400f);
                IntVector2? spot = FindStandable(room, room.GetTilePosition(center));
                p.SuperHardSetPosition(spot.HasValue ? room.MiddleOfTile(spot.Value) + new Vector2(0f, -5f) : center);
                foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
                room.game.cameras[0].MoveCamera(room, index);
                return ForTicks(20, () => { if (room.game.cameras[0].currentCameraPosition != index) room.game.cameras[0].MoveCamera(room, index); });
            });

            // stand：传到 tile（缺省房间中心）附近能站的地方，优先离水远、平地宽
            Register("stand", a => () =>
            {
                Player p = Runner.Player;
                Room room = p.room;
                IntVector2 near = a.Has("tile") ? a.Tile("tile") : new IntVector2(room.TileWidth / 2, room.TileHeight / 2);
                IntVector2? best = FindStandable(room, near);
                if (!best.HasValue) { Runner.Write("stand: no standable spot, staying"); return true; }
                p.SuperHardSetPosition(room.MiddleOfTile(best.Value) + new Vector2(0f, -5f));
                foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
                RoomCamera cam = room.game.cameras[0];
                int index = 0;
                float bestD = float.MaxValue;
                for (int i = 0; i < room.cameraPositions.Length; i++)
                {
                    float d = (room.cameraPositions[i] + new Vector2(700f, 400f) - p.mainBodyChunk.pos).sqrMagnitude;
                    if (d < bestD) { bestD = d; index = i; }
                }
                if (cam.room != room || cam.currentCameraPosition != index) cam.MoveCamera(room, index);
                Runner.Write($"stand -> {best.Value}");
                return true;
            });

            // hold：按住 keys（TerraAction 名）ticks 个 tick 后全部松开；release 为 false 时保持按住进入下一步
            Register("hold", a =>
            {
                var keys = new HashSet<Core.TerraAction>();
                foreach (object k in a.List("keys")) keys.Add((Core.TerraAction)Enum.Parse(typeof(Core.TerraAction), Convert.ToString(k), true));
                int ticks = a.Int("ticks", 40);
                bool release = !a.Has("release") || a.Bool("release");
                return () =>
                {
                    bool done = --ticks < 0;
                    Core.TerraInput.HeldOverride = done && release ? new HashSet<Core.TerraAction>() : keys;
                    return done;
                };
            });

            // pipe：从通往 to 房间的出口进管，等到在 to 房间出管、泰拉本体重新接管
            Register("pipe", a =>
            {
                string to = a.Str("to", "");
                Player p = Runner.Player;
                Room room = p.room;
                IntVector2? entrance = null;
                foreach (ShortcutData s in room.shortcuts)
                    if (s.shortCutType == ShortcutData.Type.RoomExit && room.WhichRoomDoesThisExitLeadTo(s.DestTile)?.name == to) { entrance = s.StartTile; break; }
                if (!entrance.HasValue) { Runner.Fail($"pipe: no exit from {room.abstractRoom.name} to {to}"); return Done; }
                Runner.Write($"pipe: {room.abstractRoom.name} {entrance.Value} -> {to}");
                p.enteringShortCut = entrance;
                int t = 0, timeout = a.Int("timeout", 600);
                return () =>
                {
                    Player q = Runner.Player;
                    bool arrived = q.room != null && q.room.abstractRoom.name == to && !q.inShortcut && !q.enteringShortCut.HasValue && PlayerSys.TerraPlayerState.For(q).DrivenByTerraMovement;
                    if (arrived) { Runner.Write($"pipe: in {to} at {q.room.GetTilePosition(q.mainBodyChunk.pos)} after {t} ticks"); return true; }
                    if (++t < timeout) return false;
                    Runner.Fail($"pipe: not in {to} after {t} ticks (room {q.room?.abstractRoom.name}, inShortcut {q.inShortcut})");
                    return true;
                };
            });

            // pipeUse：站到通往 to 的出口通道口旁、光标指向通道口，断言能否右键进管（expect）；click 时真的右键并等到达 to
            Register("pipeUse", a =>
            {
                string to = a.Str("to", "");
                Player p = Runner.Player;
                Room room = p.room;
                PlayerSys.PipeInteract.Zone z = null;
                foreach (PlayerSys.PipeInteract.Zone c in PlayerSys.PipeInteract.For(room))
                    if (room.shortcutData(c.Entrance).shortCutType == ShortcutData.Type.RoomExit && room.WhichRoomDoesThisExitLeadTo(room.shortcutData(c.Entrance).DestTile)?.name == to) z = c;
                if (z == null) { Runner.Fail($"pipeUse: no exit zone from {room.abstractRoom.name} to {to}"); return Done; }
                IntVector2? spot = FindStandable(room, z.Mouth + z.Dir);
                if (spot.HasValue)
                {
                    p.SuperHardSetPosition(room.MiddleOfTile(spot.Value) + new Vector2(0f, -5f));
                    foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
                }
                bool click = a.Bool("click");
                int t = 0, timeout = a.Int("timeout", 600);
                return () =>
                {
                    Player q = Runner.Player;
                    t++;
                    if (t < 10) return false;
                    if (t == 10)
                    {
                        RoomCamera cam = room.game.cameras[0];
                        TerraInput.MouseScreenOverride = Core.TerraScale.RoomToScreen(cam, room.MiddleOfTile(z.Mouth), 1f);
                        TerraInput.HeldOverride = new HashSet<TerraAction>();
                        ShelterDoor d = room.shelterDoor;
                        bool usable = PlayerSys.PipeInteract.FindUsable(q, TerraInput.MouseRoom(cam)) != null;
                        Runner.Write($"pipeUse {room.abstractRoom.name} -> {to}: mouth {z.Mouth}, stand {spot}, door {(d == null ? "none" : $"closedFac {d.closedFac:0.00} closing {d.IsClosing}")}, sealed {PlayerSys.PipeInteract.Sealed(room, z)}, usable {usable}");
                        if (a.Has("expect") && a.Bool("expect") != usable) { Runner.Fail($"pipeUse: usable {usable}, expected {a.Bool("expect")}"); ReleaseInput(); return true; }
                        if (!click) { ReleaseInput(); return true; }
                        return false;
                    }
                    if (t == 11) TerraInput.HeldOverride = new HashSet<TerraAction> { TerraAction.Interact };
                    if (t == 13) ReleaseInput();
                    bool arrived = q.room != null && q.room.abstractRoom.name == to && !q.inShortcut && !q.enteringShortCut.HasValue && PlayerSys.TerraPlayerState.For(q).DrivenByTerraMovement;
                    if (arrived) { Runner.Write($"pipeUse: in {to} after {t} ticks"); return true; }
                    if (t < timeout) return false;
                    Runner.Fail($"pipeUse: not in {to} after {t} ticks (room {q.room?.abstractRoom.name})");
                    return true;
                };
            });

            // interactTile tile：鼠标放到当前房间该格，按一下交互键（右键）
            Register("interactTile", a =>
            {
                IntVector2 tile = a.Tile("tile");
                int t = 0;
                return () =>
                {
                    Room room = Runner.Room;
                    RoomCamera cam = room.game.cameras[0];
                    TerraInput.MouseScreenOverride = Core.TerraScale.RoomToScreen(cam, room.MiddleOfTile(tile), 1f);
                    if (++t == 2) TerraInput.HeldOverride = new HashSet<TerraAction> { TerraAction.Interact };
                    if (t < 5) return false;
                    ReleaseInput();
                    Runner.Write($"interactTile {tile} in {room.abstractRoom.name}");
                    return true;
                };
            });

            // shelterDoor：close 时调用门自身的 Close；open 时等门全开（正在关的门立即改为打开）；记录门状态
            Register("shelterDoor", a =>
            {
                ShelterDoor d = Runner.Room.shelterDoor;
                if (d == null) { Runner.Fail($"shelterDoor: no door in {Runner.Room.abstractRoom.name}"); return Done; }
                if (a.Bool("close")) d.Close();
                if (a.Bool("open") && d.IsClosing) d.closeSpeed = -1f;
                bool open = a.Bool("open");
                int t = 0, timeout = a.Int("timeout", 1200);
                return () =>
                {
                    if (open && d.closedFac > 0f && ++t < timeout) return false;
                    Runner.Write($"shelterDoor: closedFac {d.closedFac:0.00}, closing {d.IsClosing}, waited {t} ticks");
                    if (open && d.closedFac > 0f) Runner.Fail("shelterDoor: door did not open");
                    return true;
                };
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
