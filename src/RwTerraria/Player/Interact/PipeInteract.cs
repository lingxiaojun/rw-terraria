using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 进管：右键管口，或贴着管口往里走、往里掉就自动钻；之后全部交给雨世界。
    internal static class PipeInteract
    {
        private static int ReachX(Player p) => PlayerSys.PlayerStats.Of(p).TileRangeX;
        private static int ReachY(Player p) => PlayerSys.PlayerStats.Of(p).TileRangeY;

        internal sealed class Zone
        {
            internal IntVector2 Entrance, Dir;
        }

        private sealed class Cache
        {
            internal AbstractRoom For;
            internal List<Zone> Zones;
        }

        private static readonly GameTable<Room, Cache> Zones = new GameTable<Room, Cache>();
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
            if (self.isNPC || self.room == null) return;
            if (!had && self.enteringShortCut.HasValue && TerraBody.Of(self)?.GuardHeld != true) self.enteringShortCut = null;

            if (!TerraPlayers.IsLocal(self) || PlayerStats.Of(self).CCed || EchoPowers.Lingering(self)) return;
            Zone pushed = Pushed(self);
            if (pushed != null)
            {
                Enter(self, pushed.Entrance);
                return;
            }
            if (!TerraInput.Pressed(TerraAction.Interact) || UI.NpcUi.Hovered != null) return;
            bool throughHotbar = TerraInput.UiCapturesMouse && UI.TerraHud.OnlyHotbarHovered;
            if (TerraInput.UiCapturesMouse && !throughHotbar) return;
            RoomCamera cam = self.room.game.cameras[0];
            if (cam.room != self.room) return;
            if (!throughHotbar && (RwPickup.TakesRightClick(self, TerraInput.MouseRoom(cam)) || Riding.TakesRightClick(self, TerraInput.MouseRoom(cam)))) return;
            Zone z = FindUsable(self, TerraInput.MouseRoom(cam));
            if (z == null) return;
            Enter(self, z.Entrance);
        }

        internal static void Enter(Player self, IntVector2 entrance)
        {
            if (Riding.Of(self) != null)
            {
                Riding.EnterPipe(self, entrance);
                return;
            }
            self.enteringShortCut = entrance;
            Log.Info($"interact: enter pipe {entrance} in {self.room.abstractRoom.name}");
        }

        // 过业力门时雨世界会把门房间换成新区域的抽象房间，连接随之改变，要重建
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
            foreach (ShortcutData s in room.shortcuts)
            {
                IntVector2 e = s.StartTile;
                if (!Allowed(room, e)) continue;
                list.Add(new Zone { Entrance = e, Dir = room.ShorcutEntranceHoleDirection(e) });
            }
            return list;
        }

        internal static bool Sealed(Room room, Zone z)
        {
            if (room.lockedShortcuts.Contains(z.Entrance)) return true;
            ShelterDoor d = room.shelterDoor;
            if (d == null || (d.closedFac <= 0f && !d.IsClosing)) return false;
            return room.shortcutData(z.Entrance).shortCutType == ShortcutData.Type.RoomExit;
        }

        internal static IntVector2? ChainNext(Room room, IntVector2 entrance)
        {
            if (room.GetTile(entrance).Terrain != Room.Tile.TerrainType.ShortcutEntrance) return null;
            IntVector2 dir = room.ShorcutEntranceHoleDirection(entrance);
            if (dir.x == 0 && dir.y == 0) return null;
            IntVector2 next = entrance + dir;
            if (!room.IsPositionInsideBoundries(next) || room.GetTile(next).Terrain != Room.Tile.TerrainType.ShortcutEntrance) return null;
            IntVector2 back = room.ShorcutEntranceHoleDirection(next);
            if (back.x != -dir.x || back.y != -dir.y) return null;
            return Allowed(room, next) ? next : (IntVector2?)null;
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
            var path = new List<IntVector2>();
            if (dir.x == 0 && dir.y == 0) { path.Add(entrance); return path; }
            for (int k = 0; k <= extra; k++)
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
                if (z.Entrance == t) return z;
            return null;
        }

        private static Vector2 Center(Player p) => (p.bodyChunks[0].pos + p.bodyChunks[1].pos) * 0.5f;

        private static Zone Pushed(Player p)
        {
            if (!CanEnter(p) || !TerraPlayerState.For(p).DrivenByTerraMovement) return null;
            Vector2 lo, hi;
            Riding.Ride r = Riding.Of(p);
            if (r == null) Box(p, out lo, out hi);
            else if (!r.Kind.Pipes || r.Pipe.HasValue) return null;
            else ChunkBox(r.Steed, out lo, out hi);
            foreach (Zone z in For(p.room))
            {
                Vector2 inward = -Custom.IntVector2ToVector2(z.Dir);
                bool held = inward.x > 0f ? TerraInput.IsHeld(TerraAction.Right) : inward.x < 0f ? TerraInput.IsHeld(TerraAction.Left)
                    : inward.y < 0f ? TerraInput.IsHeld(TerraAction.Down) : TerraInput.IsHeld(TerraAction.Up);
                bool hooked = r == null && Projectiles.Grapples.LatchedOn(p, z.Entrance);
                if (!held && !hooked) continue;
                if (Sealed(p.room, z) || !(hooked ? LineClear(p, z) && (InReach(p, z.Entrance) || TerraBody.Of(p).GrappleStalled) : Touches(z, lo, hi) || r != null && Riding.AtMouth(r, z.Entrance))) continue;
                return z;
            }
            return null;
        }

        private static bool Touches(Zone z, Vector2 lo, Vector2 hi)
        {
            const float pad = 2f;
            IntVector2 t = z.Entrance;
            return hi.x > t.x * 20f - pad && lo.x < t.x * 20f + 20f + pad && hi.y > t.y * 20f - pad && lo.y < t.y * 20f + 20f + pad;
        }

        private static void Box(Player p, out Vector2 lo, out Vector2 hi)
        {
            TerraPlayerState s = TerraPlayerState.For(p);
            if (s.DrivenByTerraMovement)
            {
                lo = s.Feet - new Vector2(s.HitboxW / 2f, 0f);
                hi = s.Feet + new Vector2(s.HitboxW / 2f, s.HitboxH);
            }
            else ChunkBox(p, out lo, out hi);
        }

        private static void ChunkBox(Creature c, out Vector2 lo, out Vector2 hi)
        {
            lo = new Vector2(float.MaxValue, float.MaxValue);
            hi = new Vector2(float.MinValue, float.MinValue);
            foreach (BodyChunk ch in c.bodyChunks)
            {
                lo = Vector2.Min(lo, ch.pos - new Vector2(ch.rad, ch.rad));
                hi = Vector2.Max(hi, ch.pos + new Vector2(ch.rad, ch.rad));
            }
        }

        internal static bool InReach(Player p, IntVector2 t)
        {
            Box(p, out Vector2 lo, out Vector2 hi);
            int lx = Mathf.FloorToInt(lo.x / 10f) - ReachX(p), hx = Mathf.CeilToInt(hi.x / 10f) - 1 + ReachX(p);
            int ly = Mathf.FloorToInt(lo.y / 10f) - ReachY(p), hy = Mathf.CeilToInt(hi.y / 10f) - 1 + ReachY(p);
            return t.x * 2 + 1 >= lx && t.x * 2 <= hx && t.y * 2 + 1 >= ly && t.y * 2 <= hy;
        }

        internal static bool LineClear(Player p, Zone z)
        {
            Vector2 face = p.room.MiddleOfTile(z.Entrance) + Custom.IntVector2ToVector2(z.Dir) * 11f;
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

        private static bool CanEnter(Player p) =>
            !p.dead && p.stun <= 0 && p.shortcutDelay < 1 && !p.enteringShortCut.HasValue && !p.inShortcut && p.grabbedBy.Count == 0;

        internal static Zone FindUsable(Player p, Vector2 mouseRoom)
        {
            if (!CanEnter(p)) return null;
            Zone z = ZoneAt(p.room, p.room.GetTilePosition(mouseRoom));
            if (z == null || Sealed(p.room, z) || !InReach(p, z.Entrance) || !LineClear(p, z)) return null;
            return z;
        }

        private static void RoomCamera_DrawUpdate(On.RoomCamera.orig_DrawUpdate orig, RoomCamera self, float timeStacker, float timeSpeed)
        {
            orig(self, timeStacker, timeSpeed);
            if (self.cameraNumber != 0 || self.room == null) return;
            Player p = TerraPlayers.Local(self.room);
            Zone z = p != null ? FindUsable(p, TerraInput.MouseRoom(self)) : null;
            Outline.Draw(self, z != null ? Box(self.room, z) : (Rect?)null, timeStacker);
        }

        internal static Rect Box(Room room, Zone z)
        {
            Vector2 a = room.MiddleOfTile(z.Entrance);
            return Rect.MinMaxRect(a.x - 10f, a.y - 10f, a.x + 10f, a.y + 10f);
        }
    }
}
