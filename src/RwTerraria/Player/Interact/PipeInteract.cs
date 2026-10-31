using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 管道只能右键进入，之后的吸入、传送、换房全部走雨世界；雨世界“走进管口自动进入”在每个玩家 tick 末尾撤销。
    // 每个可进的管口有交互区（管口格 + 站不进人的矮通道）：通道口在交互距离内且可见时，右键区内任一格即可进入；两头都是管口的通道算管道链。
    internal static class PipeInteract
    {
        private static int ReachX(Player p) => PlayerSys.PlayerStats.Of(p).TileRangeX;
        private static int ReachY(Player p) => PlayerSys.PlayerStats.Of(p).TileRangeY;
        private const int MaxCorridor = 400;

        internal sealed class Zone
        {
            internal IntVector2 Entrance, Mouth, Dir;
            internal readonly List<IntVector2> Tiles = new List<IntVector2>();
        }

        private sealed class Cache
        {
            internal AbstractRoom For;
            internal List<Zone> Zones;
        }

        private static readonly ConditionalWeakTable<Room, Cache> Zones = new ConditionalWeakTable<Room, Cache>();
        private static readonly UI.RoomOutline Outline = new UI.RoomOutline();

        internal static void Enable()
        {
            On.Player.Update += Player_Update;
            On.RoomCamera.DrawUpdate += RoomCamera_DrawUpdate;
        }

        private static void Player_Update(On.Player.orig_Update orig, Player self, bool eu)
        {
            bool had = self.enteringShortCut.HasValue;
            orig(self, eu);
            if (self.AI != null || self.room == null) return;
            if (!had && self.enteringShortCut.HasValue) self.enteringShortCut = null;

            if (!TerraPlayers.IsLocal(self) || !TerraInput.Pressed(TerraAction.Interact) || TerraInput.UiCapturesMouse || UI.NpcUi.Hovered != null || PlayerStats.Of(self).CCed) return;
            RoomCamera cam = self.room.game.cameras[0];
            if (cam.room != self.room) return;
            if (RwPickup.TakesRightClick(self, TerraInput.MouseRoom(cam))) return;
            Zone z = FindUsable(self, TerraInput.MouseRoom(cam));
            if (z == null) return;
            self.enteringShortCut = z.Entrance;
            Log.Info($"interact: enter pipe {z.Entrance} via mouth {z.Mouth} in {self.room.abstractRoom.name}");
        }

        // 过业力门时雨世界把同一个门房间换到新区域的抽象房间（连接随之改变），此时重建
        internal static List<Zone> For(Room room)
        {
            Cache c = Zones.GetValue(room, r => new Cache());
            if (c.Zones == null || c.For != room.abstractRoom)
            {
                c.For = room.abstractRoom;
                c.Zones = Build(room);
            }
            return c.Zones;
        }

        private static List<Zone> Build(Room room)
        {
            var list = new List<Zone>();
            FineGrid grid = FineGrid.For(room);
            foreach (ShortcutData s in room.shortcuts)
            {
                IntVector2 e = s.StartTile;
                if (!Allowed(room, e)) continue;
                var z = new Zone { Entrance = e, Dir = room.ShorcutEntranceHoleDirection(e) };
                z.Mouth = Corridor(room, grid, e, z.Dir, z.Tiles);
                list.Add(z);
            }
            return list;
        }

        private static IntVector2 Corridor(Room room, FineGrid grid, IntVector2 e, IntVector2 dir, List<IntVector2> tiles)
        {
            IntVector2 mouth = e;
            tiles?.Add(e);
            if (dir.x == 0 && dir.y == 0) return mouth;
            IntVector2 c = e + dir;
            for (int n = 0; n < MaxCorridor && room.IsPositionInsideBoundries(c) && (TooLow(grid, c) || DoorTile(room, c)); n++)
            {
                tiles?.Add(c);
                mouth = c;
                c += dir;
            }
            return mouth;
        }

        private static bool DoorTile(Room room, IntVector2 t)
        {
            IntVector2[] tiles = room.shelterDoor?.closeTiles;
            return tiles != null && System.Array.IndexOf(tiles, t) >= 0;
        }

        internal static bool Sealed(Room room, Zone z)
        {
            if (room.lockedShortcuts.Contains(z.Entrance)) return true;
            ShelterDoor d = room.shelterDoor;
            if (d == null || (d.closedFac <= 0f && !d.IsClosing)) return false;
            if (room.shortcutData(z.Entrance).shortCutType == ShortcutData.Type.RoomExit) return true;
            foreach (IntVector2 t in z.Tiles)
                if (DoorTile(room, t)) return true;
            return false;
        }

        internal static IntVector2? ChainNext(Room room, IntVector2 entrance)
        {
            if (room.GetTile(entrance).Terrain != Room.Tile.TerrainType.ShortcutEntrance) return null;
            IntVector2 dir = room.ShorcutEntranceHoleDirection(entrance);
            if (dir.x == 0 && dir.y == 0) return null;
            IntVector2 next = Corridor(room, FineGrid.For(room), entrance, dir, null) + dir;
            if (!room.IsPositionInsideBoundries(next) || room.GetTile(next).Terrain != Room.Tile.TerrainType.ShortcutEntrance) return null;
            IntVector2 back = room.ShorcutEntranceHoleDirection(next);
            if (back.x != -dir.x || back.y != -dir.y) return null;
            return Allowed(room, next) ? next : (IntVector2?)null;
        }

        private static bool TooLow(FineGrid g, IntVector2 t)
        {
            int best = 0;
            for (int sx = t.x * 2; sx <= t.x * 2 + 1; sx++)
                for (int sy = t.y * 2; sy <= t.y * 2 + 1; sy++)
                {
                    if (g.OrigSolid(sx, sy)) continue;
                    int lo = sy, hi = sy;
                    while (!g.OrigSolid(sx, lo - 1) && sy - lo < 6) lo--;
                    while (!g.OrigSolid(sx, hi + 1) && hi - sy < 6) hi++;
                    best = Mathf.Max(best, hi - lo + 1);
                }
            return best > 0 && best * 10f < TerraScale.HitboxH;
        }

        internal static bool Allowed(Room room, IntVector2 t)
        {
            if (room.GetTile(t).Terrain != Room.Tile.TerrainType.ShortcutEntrance) return false;
            ShortcutData data = room.shortcutData(t);
            if (data.shortCutType == ShortcutData.Type.Normal) return true;
            if (data.shortCutType != ShortcutData.Type.RoomExit) return false;
            int[] conn = room.abstractRoom.connections;
            return data.destNode >= 0 && data.destNode < conn.Length && conn[data.destNode] > -1;
        }

        internal static List<IntVector2> ExitPath(Room room, IntVector2 entrance, int extra, out IntVector2 dir)
        {
            dir = room.ShorcutEntranceHoleDirection(entrance);
            IntVector2 mouth = entrance;
            foreach (Zone z in For(room))
                if (z.Entrance == entrance) mouth = z.Mouth;
            var path = new List<IntVector2>();
            if (dir.x == 0 && dir.y == 0) { path.Add(entrance); return path; }
            int n = Custom.ManhattanDistance(entrance, mouth) + extra;
            for (int k = 0; k <= n; k++)
            {
                IntVector2 c = entrance + new IntVector2(dir.x * k, dir.y * k);
                if (!room.IsPositionInsideBoundries(c)) break;
                path.Add(c);
            }
            return path;
        }

        internal static Zone ZoneAt(Room room, IntVector2 t)
        {
            foreach (Zone z in For(room))
                if (z.Tiles.Contains(t)) return z;
            return null;
        }

        private static Vector2 Center(Player p) => (p.bodyChunks[0].pos + p.bodyChunks[1].pos) * 0.5f;

        internal static bool InReach(Player p, IntVector2 t)
        {
            TerraPlayerState s = TerraPlayerState.For(p);
            Vector2 lo, hi;
            if (s.DrivenByTerraMovement)
            {
                lo = s.Feet - new Vector2(s.HitboxW / 2f, 0f);
                hi = s.Feet + new Vector2(s.HitboxW / 2f, s.HitboxH);
            }
            else
            {
                lo = Vector2.Min(p.bodyChunks[0].pos, p.bodyChunks[1].pos) - new Vector2(p.bodyChunks[1].rad, p.bodyChunks[1].rad);
                hi = Vector2.Max(p.bodyChunks[0].pos, p.bodyChunks[1].pos) + new Vector2(p.bodyChunks[0].rad, p.bodyChunks[0].rad);
            }
            int lx = Mathf.FloorToInt(lo.x / 10f) - ReachX(p), hx = Mathf.CeilToInt(hi.x / 10f) - 1 + ReachX(p);
            int ly = Mathf.FloorToInt(lo.y / 10f) - ReachY(p), hy = Mathf.CeilToInt(hi.y / 10f) - 1 + ReachY(p);
            return t.x * 2 + 1 >= lx && t.x * 2 <= hx && t.y * 2 + 1 >= ly && t.y * 2 <= hy;
        }

        internal static bool LineClear(Player p, Zone z)
        {
            Vector2 face = p.room.MiddleOfTile(z.Mouth) + Custom.IntVector2ToVector2(z.Dir) * 11f;
            Vector2 along = new Vector2(z.Dir.y, z.Dir.x) * 6f;
            TerraPlayerState s = TerraPlayerState.For(p);
            Vector2 head = s.BodyFeet + new Vector2(0f, s.BodyH - 3f);
            for (int i = -1; i <= 1; i++)
            {
                Vector2 b = face + along * i;
                if (Segment(p.room, Center(p), b)) return true;
                if (s.DrivenByTerraMovement && Segment(p.room, head, b)) return true;
            }
            return false;
        }

        private static bool Segment(Room room, Vector2 a, Vector2 b)
        {
            FineGrid grid = FineGrid.For(room);
            int n = Mathf.CeilToInt((b - a).magnitude / 2f);
            for (int i = 0; i <= n; i++)
            {
                Vector2 pt = Vector2.Lerp(a, b, n == 0 ? 1f : (float)i / n);
                if (grid.Solid(Mathf.FloorToInt(pt.x / 10f), Mathf.FloorToInt(pt.y / 10f))) return false;
            }
            return true;
        }

        internal static Zone FindUsable(Player p, Vector2 mouseRoom)
        {
            if (p.dead || p.stun > 0 || p.shortcutDelay >= 1 || p.enteringShortCut.HasValue || p.inShortcut || p.grabbedBy.Count > 0) return null;
            Zone z = ZoneAt(p.room, p.room.GetTilePosition(mouseRoom));
            if (z == null || Sealed(p.room, z) || !InReach(p, z.Mouth) || !LineClear(p, z)) return null;
            return z;
        }

        private static void RoomCamera_DrawUpdate(On.RoomCamera.orig_DrawUpdate orig, RoomCamera self, float timeStacker, float timeSpeed)
        {
            orig(self, timeStacker, timeSpeed);
            if (self.cameraNumber != 0 || self.room == null) return;
            Player p = TerraPlayers.Local(self.room);
            Zone z = p != null ? FindUsable(p, TerraInput.MouseRoom(self, timeStacker)) : null;
            Rect? box = null;
            if (z != null)
            {
                Vector2 a = self.room.MiddleOfTile(z.Entrance), b = self.room.MiddleOfTile(z.Mouth);
                Vector2 lo = Vector2.Min(a, b) - new Vector2(10f, 10f), hi = Vector2.Max(a, b) + new Vector2(10f, 10f);
                box = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            }
            Outline.Draw(self, box, timeStacker);
        }
    }
}
