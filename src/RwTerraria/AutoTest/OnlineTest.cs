using System.Collections.Generic;
using System.Net;
using RainMeadow;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 联机自动测试：本机两个游戏实例经 Meadow 局域网房间连上，房主建房并以测试世界开局，客户端加入；进游戏后各自照常执行步骤。
    internal static class OnlineTest
    {
        /// <summary>"host" 或 "client"；null 为单人测试。</summary>
        internal static string Role;
        // Meadow 局域网默认端口；不引用 Meadow 常量，没装 Meadow 时注册步骤也不加载它
        internal static int Port = 8720;

        private static bool _launched;
        private static int _attempts;
        private static float _nextJoin;

        internal static void Configure(StepArgs online)
        {
            Role = online.Str("role", "host");
            Port = online.Int("port", Port);
        }

        internal static void Begin()
        {
            MatchmakingManager.currentDomain = MatchmakingManager.MatchMakingDomain.LAN;
            if (Role == "host")
            {
                MatchmakingManager.currentInstance.CreateLobby(MatchmakingManager.LobbyVisibility.Public, Online.TerraGameMode.Type.value, null, 4);
                // 同 Meadow 建房菜单：非 Meadow 模式的时间线为空串（null 会让房间状态发不出去）
                OnlineManager.lobby.meadowTimeline = "";
                Runner.Write("online: lobby created");
            }
            On.RainWorld.Update += Tick;
        }

        private static void Tick(On.RainWorld.orig_Update orig, RainWorld rw)
        {
            orig(rw);
            // 房主不一定先占到默认端口：每 3 秒轮流试接下来几个
            if (Role == "client" && OnlineManager.lobby == null && Time.realtimeSinceStartup >= _nextJoin)
            {
                _nextJoin = Time.realtimeSinceStartup + 3f;
                int port = Port + _attempts++ % 4;
                Runner.Write($"online: joining 127.0.0.1:{port}");
                MatchmakingManager.currentInstance.JoinLobbyUsingArgs(System.BitConverter.ToUInt32(IPAddress.Loopback.GetAddressBytes(), 0).ToString(), port.ToString());
            }
            if (_launched || !UI.TerraMenu.IsOpen || !UI.TerraMenu.Online) return;
            List<Saves.CharacterData> chars = Saves.CharacterStore.List();
            if (Role == "host")
                Launch(chars[0], Saves.WorldStore.List()[0]);
            else if (Online.OnlineModule.CanJoin)
                Launch(chars[0], Online.OnlineModule.HostWorld());
        }

        private static void Launch(Saves.CharacterData c, Saves.WorldInfo w)
        {
            _launched = true;
            On.RainWorld.Update -= Tick;
            Runner.Write($"online: {Role} starting '{w.Name}' as '{c.Name}', members [{string.Join(", ", new List<string>(Online.OnlineModule.Members()).ToArray())}]");
            UI.TerraMenu.Start(c, w);
        }

        private static Player FirstRemote()
        {
            Player me = Runner.Player;
            if (me?.room == null) return null;
            foreach (Player p in Online.OnlineModule.RemoteAvatars(me.room.game)) if (p.room == me.room) return p;
            return null;
        }

        internal static void Register()
        {
            Steps.Register("remotePlayers", a =>
            {
                int want = a.Int("count", 1), t = 0, timeout = a.Int("timeout", 1200);
                return () =>
                {
                    Player me = Runner.Player;
                    var remotes = new List<Player>();
                    if (me?.room != null)
                        foreach (Player p in Online.OnlineModule.RemoteAvatars(me.room.game))
                            if (p.room == me.room) remotes.Add(p);
                    if (remotes.Count < want)
                    {
                        if (++t < timeout) return false;
                        Runner.Fail($"remotePlayers: {remotes.Count} in {me?.room?.abstractRoom.name}, expected {want}");
                        return true;
                    }
                    foreach (Player p in remotes)
                    {
                        TerraPlayerState s = TerraPlayerState.For(p);
                        Items.PlayerInventory inv = Items.PlayerInventory.For(p);
                        TerraAppearance look = Online.OnlineModule.LookOf(p);
                        Runner.Write($"remotePlayers: after {t} ticks, feet {s.Feet}, pose {s.Pose}, dir {s.Direction}, look {(look != null ? "hair " + ColorUtility.ToHtmlStringRGB(look.Hair) : "none")}, armor [{inv.Armor[0]?.Type ?? 0},{inv.Armor[1]?.Type ?? 0},{inv.Armor[2]?.Type ?? 0}], held {inv.Held?.Type ?? 0}, visual {VisualModule.For(p) != null}, terra body {TerraBody.Of(p) != null}");
                    }
                    if (TerraBody.Of(remotes[0]) != null) Runner.Fail("remotePlayers: a remote avatar is driven by local input");
                    return true;
                };
            });

            Steps.Register("mirroredProjs", a =>
            {
                int t = 0, timeout = a.Int("timeout", 1200);
                var seen = new SortedSet<int>();
                return () =>
                {
                    Player me = Runner.Player;
                    if (me?.room != null)
                        foreach (Player p in Online.OnlineModule.RemoteAvatars(me.room.game))
                            foreach (Projectiles.Proj pr in Projectiles.ProjectileHost.For(p).All)
                                if (pr.Active && pr.RemoteSerial != 0) seen.Add(pr.Type);
                    if (seen.Count > 0 && ++t > a.Int("collect", 120) || t >= timeout)
                    {
                        Runner.Write($"mirroredProjs: [{string.Join(",", new List<int>(seen).ConvertAll(x => x.ToString()).ToArray())}]");
                        if (seen.Count == 0) Runner.Fail("mirroredProjs: no mirrored projectile");
                        return true;
                    }
                    if (seen.Count == 0) t++;
                    return false;
                };
            });

            Steps.Register("hurt", a =>
            {
                int t = 0, timeout = a.Int("timeout", 1200), start = PlayerHealth.For(Runner.Player).Life;
                return () =>
                {
                    PlayerHealth h = PlayerHealth.For(Runner.Player);
                    if (h.Life < start)
                    {
                        Runner.Write($"hurt: life {start} -> {h.Life} after {t} ticks, by {h.LastHurt?.Source}");
                        h.Life = h.MaxLife;
                        return true;
                    }
                    if (++t < timeout) return false;
                    Runner.Fail($"hurt: life stayed {start}");
                    return true;
                };
            });

            Steps.Register("spawnAtRemote", a =>
            {
                Player r = FirstRemote();
                AbstractCreature ac = r == null ? null : Creatures.Monsters.Create(a.Str("monster", ""), r.room.world, r.room.GetWorldCoordinate(r.mainBodyChunk.pos), r.room.game.GetNewID());
                if (ac == null) { Runner.Fail("spawnAtRemote: no remote avatar or monster"); return () => true; }
                r.room.abstractRoom.AddEntity(ac);
                ac.RealizeInRoom();
                Runner.Write($"spawnAtRemote: {a.Str("monster", "")} at {r.room.GetTilePosition(r.mainBodyChunk.pos)}");
                return () => true;
            });
            Steps.Register("dropAtRemote", a =>
            {
                Player r = FirstRemote();
                if (r == null) { Runner.Fail("dropAtRemote: no remote avatar"); return () => true; }
                Items.WorldItem it = Items.WorldItem.Spawn(r.room, PlayerBody.For(r).Center, a.Int("item", 0), a.Int("stack", 1));
                Runner.Write($"dropAtRemote: item {a.Int("item", 0)} id {it?.NetId}");
                return () => true;
            });

            // editTerrain：挖空脚边几个可挖的小格，再放回其中一个（直接改细网格，走同步路径）
            Steps.Register("editTerrain", a =>
            {
                Player me = Runner.Player;
                WorldSys.FineGrid g = WorldSys.FineGrid.For(me.room);
                int sx0 = Mathf.FloorToInt(me.mainBodyChunk.pos.x / 10f), sy0 = Mathf.FloorToInt(me.bodyChunks[1].pos.y / 10f) - 2;
                int dug = 0, lastX = -1, lastY = -1;
                for (int dx = 2; dx < 12 && dug < a.Int("count", 3); dx++)
                    for (int sy = sy0; sy > sy0 - 4 && dug < a.Int("count", 3); sy--)
                        if (g.Solid(sx0 + dx, sy) && g.Dig(sx0 + dx, sy) == WorldSys.EditResult.Changed) { dug++; lastX = sx0 + dx; lastY = sy; }
                bool placed = lastX >= 0 && g.Place(lastX, lastY) == WorldSys.EditResult.Changed;
                if (placed) g.Placed[g.SubIndex(lastX, lastY)] = 30;
                Runner.Write($"editTerrain: dug {dug}, placed back {placed} at ({lastX},{lastY}), edited tiles {g.EditedTiles.Count}");
                if (dug == 0) Runner.Fail("editTerrain: nothing diggable nearby");
                return () => true;
            });

            Steps.Register("terrainChanged", a =>
            {
                WorldSys.FineGrid g = WorldSys.FineGrid.For(Runner.Room);
                int start = g.EditedTiles.Count, t = 0, timeout = a.Int("timeout", 1200);
                return () =>
                {
                    if (g.EditedTiles.Count > start)
                    {
                        Runner.Write($"terrainChanged: {start} -> {g.EditedTiles.Count} edited tiles after {t} ticks, placed {g.Placed.Count}");
                        return true;
                    }
                    if (++t < timeout) return false;
                    Runner.Fail("terrainChanged: no terrain edit arrived");
                    return true;
                };
            });

            Steps.Register("itemCount", a =>
            {
                int item = a.Int("item", 0), min = a.Int("min", 1), t = 0, timeout = a.Int("timeout", 600);
                return () =>
                {
                    int n = 0;
                    foreach (Items.ItemStack s in Items.PlayerInventory.For(Runner.Player).Slots) if (s?.Type == item) n += s.Stack;
                    if (n >= min) { Runner.Write($"itemCount: {item} x{n} after {t} ticks"); return true; }
                    if (++t < timeout) return false;
                    Runner.Fail($"itemCount: {item} x{n}, expected {min}");
                    return true;
                };
            });

            Steps.Register("noItem", a =>
            {
                int item = a.Int("item", 0), t = 0, timeout = a.Int("timeout", 600);
                return () =>
                {
                    bool any = Items.WorldItem.Live.Exists(w => w.room == Runner.Room && w.Stack.Type == item && !w.slatedForDeletetion);
                    if (!any) { Runner.Write($"noItem: {item} gone after {t} ticks"); return true; }
                    if (++t < timeout) return false;
                    Runner.Fail($"noItem: {item} still on the ground");
                    return true;
                };
            });

            Steps.Register("selfDown", a =>
            {
                PlayerHealth h = PlayerHealth.For(Runner.Player);
                h.Immune = 0;
                h.Hit("test", 99999, 1, false, true);
                Runner.Write($"selfDown: life {h.Life}, dead {h.Dead}, room {Runner.Room?.abstractRoom.name}");
                return () => true;
            });

            Steps.Register("onlineRespawn", a =>
            {
                int t = 0, timeout = a.Int("timeout", 800);
                return () =>
                {
                    Player p = Runner.Player;
                    PlayerHealth h = p == null ? null : PlayerHealth.For(p);
                    if (h != null && !h.Dead && !p.dead && p.room != null && p.room.abstractRoom.shelter && !WorldSys.RoomWarp.Busy)
                    {
                        Runner.Write($"onlineRespawn: life {h.Life}/{h.MaxLife} in {p.room.abstractRoom.name} after {t} ticks");
                        return true;
                    }
                    if (++t < timeout) return false;
                    Runner.Fail($"onlineRespawn: life {h?.Life}, dead {p?.dead}, room {p?.room?.abstractRoom.name}");
                    return true;
                };
            });

            // remoteDown [onlyDown]：等别人的化身显示为倒下，再等它复活（血量回来或已传走）；onlyDown 只等倒下
            Steps.Register("remoteDown", a =>
            {
                int t = 0, timeout = a.Int("timeout", 1200);
                bool sawDown = false;
                return () =>
                {
                    Player r = null;
                    foreach (Player p in Online.OnlineModule.RemoteAvatars(Runner.Game)) { r = p; break; }
                    bool down = r != null && PlayerHealth.For(r).Dead;
                    if (down && !sawDown) { sawDown = true; Runner.Write($"remoteDown: down after {t} ticks"); if (a.Bool("onlyDown")) return true; }
                    // 复活后传去避难所：离开本房间（本机不再实体化它）也算
                    if (sawDown && (r == null || !PlayerHealth.For(r).Dead)) { Runner.Write($"remoteDown: back after {t} ticks, {(r == null ? "left the room" : "life " + PlayerHealth.For(r).Life + " in " + r.room?.abstractRoom.name)}"); return true; }
                    if (++t < timeout) return false;
                    Runner.Fail($"remoteDown: saw down {sawDown}");
                    return true;
                };
            });

            Steps.Register("remoteMoved", a =>
            {
                float distance = a.Float("distance", 30f);
                int t = 0, timeout = a.Int("timeout", 800);
                var start = new Dictionary<Player, Vector2>();
                return () =>
                {
                    Player me = Runner.Player;
                    if (me?.room == null) return false;
                    foreach (Player p in Online.OnlineModule.RemoteAvatars(me.room.game))
                    {
                        Vector2 feet = TerraPlayerState.For(p).Feet;
                        if (!start.ContainsKey(p)) start[p] = feet;
                        else if ((feet - start[p]).magnitude > distance)
                        {
                            Runner.Write($"remoteMoved: {start[p]} -> {feet} after {t} ticks, pose {TerraPlayerState.For(p).Pose}");
                            return true;
                        }
                    }
                    if (++t < timeout) return false;
                    Runner.Fail($"remoteMoved: no remote avatar moved {distance}px");
                    return true;
                };
            });
        }
    }
}
