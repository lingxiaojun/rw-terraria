using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 骑秃鹫从露天房间顶部飞出，在地图上选本区域的露天房间换过去。
    internal static class SkyFlight
    {
        private enum Phase { Rise, Choose, Warp, Enter }

        private sealed class Trip
        {
            internal Vulture V;
            internal Player P;
            internal Phase Phase;
            internal Vector2 Hover;
            internal int Ticks;
        }

        // 露天口：雨能淋到的列，连着 Width 列、每列都淋到 Depth 格深。
        private const int Width = 8, Depth = 6, RiseTimeout = 200, SettingsPerTick = 3;
        private const float Above = 80f, RiseSpeed = 9f, EnterSpeed = 6f;

        private static Trip _trip;
        // 下不下雨要在主线程读房间设置，所以每拍只查几间
        private static string _region;
        private static Task<List<string>> _shape;
        private static Queue<string> _pending;
        private static HashSet<string> _found, _open;

        internal static bool Active(Vulture v) => _trip != null && _trip.V == v;

        internal static void Check(Vulture v, Player p)
        {
            Room room = v.room;
            Prepare(room.world);
            if (_trip != null && (_trip.V.slatedForDeletetion || _trip.V.room?.game != room.game)) _trip = null;
            if (_trip != null || !v.AirBorne || !TerraInput.IsHeld(TerraAction.Up) || RoomWarp.Busy || RegionWarp.Busy || UI.FullMap.IsOpen || !Rains(room.roomSettings)) return;
            Vector2 pos = v.mainBodyChunk.pos;
            if (pos.y < room.PixelHeight - Depth * 20f || !InGap(Depths(room), room.GetTilePosition(pos).x)) return;
            _trip = new Trip { V = v, P = p, Phase = Phase.Rise };
        }

        internal static void Update(Vulture v)
        {
            if (!Active(v)) return;
            Trip t = _trip;
            if (v.room != null) Prepare(v.room.world);
            if (Riding.Of(t.P)?.Steed != v || v.room == null || v.dead || !v.Consious)
            {
                Abort("rider lost");
                return;
            }
            v.dontSwitchModesCounter = Mathf.Max(v.dontSwitchModesCounter, 2);
            foreach (VultureTentacle tc in v.tentacles) tc.SwitchMode(VultureTentacle.Mode.Fly);
            if (t.Phase == Phase.Enter)
            {
                foreach (BodyChunk c in v.bodyChunks) c.vel = new Vector2(c.vel.x * 0.9f, Mathf.Min(c.vel.y, -EnterSpeed));
                if (v.mainBodyChunk.pos.y > t.Hover.y && ++t.Ticks < RiseTimeout) return;
                _trip = null;
                v.abstractCreature.abstractAI.SetDestination(v.room.GetWorldCoordinate(t.Hover + new Vector2(0f, -200f)));
                return;
            }
            if (t.Phase == Phase.Rise)
            {
                foreach (BodyChunk c in v.bodyChunks) c.vel = new Vector2(c.vel.x * 0.9f, Mathf.Max(c.vel.y, RiseSpeed));
                if (++t.Ticks > RiseTimeout) { Abort("rise timeout"); return; }
                if (v.mainBodyChunk.pos.y < v.room.PixelHeight + Above) return;
                t.Phase = Phase.Choose;
                t.Hover = v.mainBodyChunk.pos;
                UI.FullMap.Current?.PickSky(Rooms, Pick, () => Abort("cancelled"));
                if (UI.FullMap.Current == null) Abort("no map");
                return;
            }
            foreach (BodyChunk c in v.bodyChunks) c.vel = Vector2.ClampMagnitude((t.Hover - v.mainBodyChunk.pos) / 10f, 4f);
        }

        private static HashSet<string> Rooms() => _open;

        private static void Pick(string room)
        {
            Trip t = _trip;
            if (t == null) return;
            t.Phase = Phase.Warp;
            string err = RoomWarp.Start(t.P, room, Arrive, (ok, why) =>
            {
                if (!ok && _trip != null) Abort(why);
            });
            if (err != null) Abort(err);
        }

        // 与玩家同一拍搬，免得骑乘判定两边分开。
        private static Vector2? Arrive(Room dest)
        {
            Trip t = _trip;
            if (t == null) return null;
            int best = -1;
            foreach (int x in Gaps(Depths(dest)))
                if (best < 0 || Mathf.Abs(x - dest.TileWidth / 2) < Mathf.Abs(best - dest.TileWidth / 2)) best = x;
            if (best < 0) return null;
            float gx = dest.MiddleOfTile(best, 0).x;
            Vector2 spot = new Vector2(gx, dest.PixelHeight + Above);
            Vulture v = t.V;
            // 旧房间不再被看时雨世界会置空画面模块、新房间再建一份，留在旧绘制列表里的那份就一直定在原处
            if (v.graphicsModule != null)
            {
                v.room.drawableObjects.Remove(v.graphicsModule);
                v.graphicsModule = null;
            }
            v.room.RemoveObject(v);
            v.abstractCreature.Move(dest.GetWorldCoordinate(new Vector2(gx, dest.PixelHeight - 10f)));
            v.PlaceInRoom(dest);
            foreach (BodyChunk c in v.bodyChunks)
            {
                c.HardSetPosition(spot + RWCustom.Custom.RNV());
                c.vel = new Vector2(0f, -EnterSpeed);
            }
            foreach (VultureTentacle tc in v.tentacles) tc.Reset(tc.connectedChunk.pos);
            v.neck.Reset(v.mainBodyChunk.pos);
            t.Phase = Phase.Enter;
            t.Ticks = 0;
            t.Hover = new Vector2(gx, dest.PixelHeight - Depth * 20f);
            return spot;
        }

        private static void Abort(string why)
        {
            Trip t = _trip;
            _trip = null;
            if (t == null) return;
            if (UI.FullMap.IsOpen) UI.FullMap.Current?.SetOpen(false, false);
            foreach (BodyChunk c in t.V.bodyChunks) c.vel = new Vector2(0f, -EnterSpeed);
        }

        private static bool Rains(RoomSettings rs) => rs != null && rs.DangerType != RoomRain.DangerType.None && rs.DangerType != RoomRain.DangerType.Flood;

        private static int[] Depths(int w, int h, Func<int, int, bool> solid)
        {
            var d = new int[w];
            for (int x = 0; x < w; x++)
            {
                int y = h - 1;
                while (y >= 0 && !solid(x, y)) y--;
                d[x] = h - 1 - y;
            }
            return d;
        }

        private static int[] Depths(Room room) => Depths(room.TileWidth, room.TileHeight, room.HasAnySolid);

        private static List<int> Gaps(int[] d)
        {
            var gaps = new List<int>();
            for (int x = 0; x < d.Length; x++)
            {
                if (d[x] < Depth) continue;
                int start = x;
                while (x < d.Length && d[x] >= Depth) x++;
                if (x - start >= Width) gaps.Add((start + x) / 2);
            }
            return gaps;
        }

        private static bool InGap(int[] d, int x)
        {
            if (x < 0 || x >= d.Length || d[x] < Depth) return false;
            int a = x, b = x;
            while (a > 0 && d[a - 1] >= Depth) a--;
            while (b < d.Length - 1 && d[b + 1] >= Depth) b++;
            return b - a + 1 >= Width;
        }

        private static void Prepare(World world)
        {
            string region = world.region?.name ?? world.name;
            if (_region != region || _shape != null && _shape.IsFaulted)
            {
                _region = region;
                _open = null;
                _pending = null;
                _found = new HashSet<string>();
                var live = new List<string>();
                var files = new List<KeyValuePair<string, string>>();
                for (int i = world.firstRoomIndex; i < world.firstRoomIndex + world.NumberOfRooms; i++)
                {
                    AbstractRoom a = world.GetAbstractRoom(i);
                    if (a == null || a.offScreenDen || a.shelter || world.DisabledMapRooms.Contains(a.name)) continue;
                    if (a.realizedRoom is Room r && r.ReadyForPlayer)
                    {
                        if (Gaps(Depths(r)).Count > 0) live.Add(a.name);
                        continue;
                    }
                    string path = WorldLoader.FindRoomFile(WorldLoader.RoomNameManipulator(a.FileName, world.game), false, ".txt", false);
                    if (path != null) files.Add(new KeyValuePair<string, string>(a.name, path));
                }
                _shape = Task.Run(() =>
                {
                    foreach (KeyValuePair<string, string> f in files)
                    {
                        MapGeometry g;
                        try { g = MapGeometry.Read(f.Value); }
                        catch (Exception) { continue; }
                        if (Gaps(Depths(g.Width, g.Height, (x, y) => g.At(x, y) == 1)).Count > 0) live.Add(f.Key);
                    }
                    return live;
                });
            }
            if (_open != null || !_shape.IsCompleted || _shape.IsFaulted) return;
            if (_pending == null) _pending = new Queue<string>(_shape.Result);
            RainWorldGame game = world.game;
            for (int i = 0; i < SettingsPerTick && _pending.Count > 0; i++)
            {
                AbstractRoom a = world.GetAbstractRoom(_pending.Dequeue());
                if (a == null) continue;
                RoomSettings rs = a.realizedRoom?.roomSettings ?? new RoomSettings(WorldLoader.RoomNameManipulator(a.FileName, game), world.region, false, false, game.TimelinePoint, game);
                if (Rains(rs)) _found.Add(a.name);
            }
            if (_pending.Count > 0) return;
            _open = _found;
        }
    }
}
