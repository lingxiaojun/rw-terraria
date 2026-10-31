using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.Progression;
using RwTerraria.UI;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 泰拉格 (i, j) y 向下，= 小格 (i, 高-1-j)。
    internal static class NpcSteps
    {
        /// <summary>buildHouse 建好的房子里的一格（查询点）。</summary>
        private static Vector2Int? _house;
        /// <summary>buildLayout 各房子的查询点，按图里 q 的顺序。</summary>
        private static readonly List<Vector2Int> Houses = new List<Vector2Int>();

        private static Func<bool> Done => () => true;

        private static TownNpc Live(string id)
        {
            NpcWorld w = NpcWorld.For(Runner.Game);
            Resident r = w?.Get(id);
            return r != null && w.Live.TryGetValue(r, out TownNpc n) && !n.slatedForDeletetion ? n : null;
        }

        internal static void Register()
        {
            // npcState：住户状态；present 断言在当前房间有实体，room / homeless 断言存档状态
            Steps.Register("npcState", a =>
            {
                string id = a.Str("id", NpcWorld.GuideId);
                Resident r = NpcWorld.For(Runner.Game)?.Get(id);
                TownNpc n = Live(id);
                bool here = n != null && n.room == Runner.Room;
                Runner.Write($"npcState {id}: {(r == null ? "none" : $"{r.FullName} room {r.Room} home ({r.HomeX},{r.HomeY}) alive {r.Alive}")}, live {(n == null ? "no" : $"in {n.room?.abstractRoom.name} at ({n.CenterX:0},{n.Pos.y + TownNpc.H:0}) life {n.Life}/{n.LifeMax}")}");
                if (a.Has("present") && a.Bool("present") != here) Runner.Fail($"npc {id} present here {here}, expected {a.Bool("present")}");
                if (a.Has("room") && r?.Room != a.Str("room", "")) Runner.Fail($"npc {id} room {r?.Room}, expected {a.Str("room", "")}");
                if (a.Has("homeless") && (r == null || r.Homeless != a.Bool("homeless"))) Runner.Fail($"npc {id} homeless {r?.Homeless}, expected {a.Bool("homeless")}");
                return Done;
            });

            // buildHouse：在玩家旁平地用木块围出 10×6 房间，左墙下方留门洞，贴木墙，放门、桌、椅、火把
            Steps.Register("buildHouse", a =>
            {
                Player p = Runner.Player;
                Room room = p.room;
                if (!FindSite(room, NpcUi.PlayerBox(p), out int i0, out int jf)) { Runner.Fail("buildHouse: no flat site"); return Done; }
                Build(room, i0, jf, a.Bool("noTorch"));
                _house = new Vector2Int(i0 + 2, jf - 2);
                Runner.Write($"buildHouse: walls at i {i0}..{i0 + 11}, floor row {jf}, query at {_house}");
                return Done;
            });

            // housingQuery：对 buildHouse 的房子（或 buildLayout 第 house 个查询点，或 at 格）做房屋查询；expect 断言合格与否
            Steps.Register("housingQuery", a =>
            {
                Vector2Int at = a.Has("at") ? new Vector2Int(a.Tile("at").x, a.Tile("at").y) : a.Has("house") ? Houses[a.Int("house", 0)] : _house ?? Vector2Int.zero;
                bool ok = NpcUi.QueryAt(Runner.Player, at.x, at.y);
                Runner.Write($"housingQuery at {at}: {(ok ? "valid" : "invalid")} '{(UI.TerraChat.Lines.Count > 0 ? UI.TerraChat.Lines[0].Text : "")}' home ({Housing.BestX},{Housing.BestY}) tiles {Housing.NumRoomTiles}");
                if (a.Has("expect") && a.Bool("expect") != ok) Runner.Fail($"housing at {at} {(ok ? "valid" : "invalid")}, expected {(a.Bool("expect") ? "valid" : "invalid")}");
                // houses：断言房间记录里合格房屋（不同的家）的个数
                List<Vector2Int> homes = WorldRefresh.Record(Runner.Room)?.Houses;
                if (a.Has("houses"))
                {
                    Runner.Write($"housingQuery: room homes {(homes == null ? "none" : string.Join(" ", homes.ConvertAll(h => $"({h.x},{h.y})").ToArray()))}");
                    if ((homes?.Count ?? 0) != a.Int("houses", 0)) Runner.Fail($"room homes {homes?.Count ?? 0}, expected {a.Int("houses", 0)}");
                }
                return Done;
            });

            // setCap cap [milestone]：业力上限提到 cap；milestone 时按里程碑立即作数
            Steps.Register("setCap", a =>
            {
                using (a.Bool("milestone") ? SaveFlags.Milestone() : null) Stages.RaiseCap(Runner.Game, a.Int("cap", 1));
                return Done;
            });

            // npcCycle：周期数 +1 并做一次周期切换的入住检查；expect 断言入住的 NPC（按入住顺序，逗号分隔）
            Steps.Register("npcCycle", a =>
            {
                if (Runner.Game.session is StoryGameSession s) s.saveState.cycleNumber += 1;
                List<Resident> came = NpcWorld.For(Runner.Game)?.CycleArrivals() ?? new List<Resident>();
                string ids = string.Join(",", came.ConvertAll(r => r.Id).ToArray());
                Runner.Write($"npcCycle: cycle {Stages.Cycle(Runner.Game)}, arrived {(came.Count == 0 ? "none" : string.Join(" ", came.ConvertAll(r => r.Id + " in " + r.Room).ToArray()))}");
                if (a.Has("expect") && ids != a.Str("expect", "")) Runner.Fail($"arrived {ids}, expected {a.Str("expect", "")}");
                return Done;
            });

            // npcReload：住户与房间房屋经存档往返后重新生成；断言 id 与家不变
            Steps.Register("npcReload", a =>
            {
                RainWorldGame game = Runner.Game;
                SaveState save = ((StoryGameSession)game.session).saveState;
                string id = a.Str("id", "merchant");
                Resident before = NpcWorld.For(game).Get(id);
                int hx = before?.HomeX ?? -2, hy = before?.HomeY ?? -2;
                NpcWorld.For(game).WriteTo(save);
                NpcWorld.Forget(game);
                NpcWorld w = NpcWorld.For(game);
                w.OnRoomLoaded(Runner.Room);
                Resident r = w.Get(id);
                RoomRecord rec = WorldRefresh.Record(Runner.Room);
                RoomRecord back = rec == null ? null : RoomRecord.Decode(rec.Encode());
                Runner.Write($"npcReload {id}: home ({r?.HomeX},{r?.HomeY}) was ({hx},{hy}), live {Live(id) != null}, room houses {rec?.Houses.Count} -> {back?.Houses.Count}");
                if (r == null || r.HomeX != hx || r.HomeY != hy || Live(id) == null) Runner.Fail($"npcReload: {id} not restored");
                if (rec == null || back == null || back.Houses.Count != rec.Houses.Count || rec.Houses.Count == 0) Runner.Fail("npcReload: room houses not round-tripped");
                return Done;
            });

        }

        private const int IW = 10, IH = 6;

        // 左墙 i0、右墙 i0+IW+1，地面行 jf（原为实心），墙与室内都是空的、不受保护，且不压着玩家
        private static bool FindSite(Room room, Rect player, out int i0, out int jf)
        {
            FineGrid g = FineGrid.For(room);
            int pi = Mathf.FloorToInt(player.center.x / 16f), pj = Mathf.FloorToInt(player.yMax / 16f);
            for (int d = 3; d < 80; d++)
                foreach (int side in new[] { 1, -1 })
                {
                    int x = side > 0 ? pi + d : pi - d - IW - 1;
                    for (int dj = 0; dj <= 24; dj++)
                        foreach (int sj in new[] { 1, -1 })
                        {
                            int j = pj + dj * sj;
                            if (Site(g, x, j)) { i0 = x; jf = j; return true; }
                        }
                }
            i0 = jf = 0;
            return false;
        }

        private static bool Site(FineGrid g, int i0, int jf)
        {
            if (i0 < 2 || i0 + IW + 3 >= g.Width || jf - IH - 2 < 2 || jf >= g.Height - 1) return false;
            FurnitureGrid.TryGet(g, out FurnitureGrid f);
            for (int i = i0; i <= i0 + IW + 1; i++)
            {
                int sy = g.Height - 1 - jf;
                if (!g.Solid(i, sy) || g.IsProtectedTile(i, sy)) return false;
                for (int j = jf - IH - 1; j < jf; j++)
                {
                    int y = g.Height - 1 - j;
                    if (g.Solid(i, y) || g.IsProtectedTile(i, y) || f?.At(i, j) != null || g.Platform(i, y)) return false;
                }
            }
            return true;
        }

        private static void Build(Room room, int i0, int jf, bool noTorch)
        {
            FineGrid g = FineGrid.For(room);
            void Block(int i, int j)
            {
                int sy = g.Height - 1 - j;
                if (g.Place(i, sy) == EditResult.Changed) g.Placed[g.SubIndex(i, sy)] = 30;
            }
            for (int j = jf - IH - 1; j < jf; j++)
            {
                if (j < jf - 3) Block(i0, j);
                Block(i0 + IW + 1, j);
            }
            for (int i = i0; i <= i0 + IW + 1; i++) Block(i, jf - IH - 1);
            for (int i = i0 + 1; i <= i0 + IW; i++)
                for (int j = jf - IH; j < jf; j++)
                    if (!g.WallBehind(i, g.Height - 1 - j)) g.SetWall(i, g.Height - 1 - j, 4);
            var away = new Rect(-9999f, -9999f, 1f, 1f);
            Furniture(room, 25, i0, jf - 3, away);
            Furniture(room, 34, i0 + 3, jf - 2, away);
            Furniture(room, 32, i0 + 5, jf - 2, away);
            if (!noTorch) Furniture(room, 8, i0 + IW, jf - 4, away);
        }

        private static void Furniture(Room room, int item, int x0, int y0, Rect away)
        {
            ItemDef d = ItemDef.Get(item);
            if (d?.Place == null) { Runner.Fail($"buildHouse: item {item} has no placement"); return; }
            string why = Stations.TryPlace(room, d, x0 + d.Place.OriginX, y0 + d.Place.OriginY, away);
            if (why != null) Runner.Fail($"buildHouse: item {item} at ({x0},{y0}): {why}");
        }

    }
}
