using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.Bosses;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Developer
{
    internal static class DeveloperTravel
    {
        internal sealed class Place
        {
            internal string Region, Room;
            internal IntVector2? Tile;
        }
        private sealed class Result
        {
            internal bool? Ok;
            internal string Error;
            internal void Finish(bool ok, string error) { Ok = ok; Error = error; }
        }
        private static Result _result;
        internal static readonly List<Place> Recent = new List<Place>();
        internal static bool HasPrevious => _previous != null;
        internal static bool CanCancel => _destination != null && (_crossRegion ? RegionWarp.CanCancel : RoomWarp.CanCancel);
        internal static string LastError { get; private set; }
        internal static bool Busy => _destination != null || RoomWarp.Busy || RegionWarp.Busy;
        internal static string Status => _destination != null
            ? Lang.Get("developer.travel.progress", "room", _destination.Room, "phase", Lang.Get("travel." + (_crossRegion ? RegionWarp.PhaseName : RoomWarp.PhaseName)), "seconds", (Time.realtimeSinceStartup - _started).ToString("0.0"))
            : Time.realtimeSinceStartup < _statusUntil ? _status : null;
        private static float _started;
        private static string _status;
        private static float _statusUntil;
        private static Place _destination, _origin, _previous;
        private static bool _crossRegion;
        private static string _boss;
        private static Room _bossRoom;
        private static int _bossWait;

        internal static void Cancel()
        {
            if (!CanCancel) return;
            if (_crossRegion) RegionWarp.Cancel(); else RoomWarp.Cancel();
        }

        internal static void Reset()
        {
            if (_destination != null)
            {
                if (_crossRegion) RegionWarp.Cancel(); else RoomWarp.Cancel();
            }
            _destination = _origin = _previous = null;
            _result = null;
            _boss = null; _bossRoom = null; _bossWait = 0;
            Recent.Clear(); _status = null; _statusUntil = 0f;
            LastError = null;
        }

        internal static string Go(Player p, string region, string room, IntVector2? tile = null, string boss = null)
        {
            if (p?.room == null || p.dead || p.inShortcut) return Lang.Get("developer.travel.unavailable");
            if (Busy || p.room.game.overWorld.worldLoader != null) return Lang.Get("developer.travel.busy");
            string unavailable = WorldMapData.LocationError(p.room.game, region, room);
            if (unavailable != null) return Lang.Get("availability." + unavailable);
            bool crossRegion = !string.Equals(region, p.room.world.region.name, StringComparison.OrdinalIgnoreCase);
            var result = new Result();
            string error = crossRegion
                ? RegionWarp.Start(p, region, room, r => Landing(r, tile), done: result.Finish)
                : RoomWarp.Start(p, room, r => Landing(r, tile), result.Finish);
            if (error != null) return Lang.Get("developer.travel." + error);
            Log.Info($"developer travel {p.room.abstractRoom.name} -> {region}/{room}");
            _origin = new Place { Region = p.room.world.region.name, Room = p.room.abstractRoom.name, Tile = p.room.GetTilePosition(p.mainBodyChunk.pos) };
            _destination = new Place { Region = region, Room = room, Tile = tile };
            _started = Time.realtimeSinceStartup;
            LastError = null;
            _crossRegion = crossRegion; _result = result;
            _boss = boss; _bossRoom = null; _bossWait = 0;
            return null;
        }

        internal static string Back(Player p) => _previous == null ? Lang.Get("developer.travel.noPrevious") : Go(p, _previous.Region, _previous.Room, _previous.Tile);

        internal static void Tick(Player p)
        {
            if (_destination != null)
            {
                bool? result = _result.Ok;
                if (result == null) return;
                if (result.Value)
                {
                    _bossRoom = _boss != null && p.room?.abstractRoom.name == _destination.Room && p.room.world.region?.name == _destination.Region ? p.room : null;
                    _previous = _origin;
                    Recent.RemoveAll(x => x.Region == _destination.Region && x.Room == _destination.Room);
                    Recent.Insert(0, _destination);
                    if (Recent.Count > 8) Recent.RemoveAt(8);
                    _status = Lang.Get("developer.travel.arrived", "room", _destination.Room);
                    _statusUntil = Time.realtimeSinceStartup + 2f;
                }
                else { LastError = _result.Error; _status = Lang.Get("developer.travel." + LastError); _statusUntil = Time.realtimeSinceStartup + 5f; _boss = null; }
                _destination = null; _result = null;
            }
            if (_boss != null && (p.dead || p.room != _bossRoom)) { _boss = null; _bossRoom = null; }
            if (_boss != null && p.room.readyForAI && !p.inShortcut)
            {
                // Allow the normal director to bind the new room before restarting its encounter.
                if (++_bossWait < 3) return;
                string id = _boss; _boss = null; _bossRoom = null;
                if (!BossDirector.Restart(p.room.game, id)) return;
                Boss b = BossDirector.Get(id);
                if (b != null && b.State == BossState.Idle) { b.Room = p.room; b.Trigger(); }
            }
        }

        internal static Vector2? Landing(Room room, IntVector2? near)
        {
            // 避难所舱底常有竖井，找不到站立点：用玩家出生位置
            IntVector2? at = near == null && room.shelterDoor != null ? room.shelterDoor.playerSpawnPos : MapGeometry.FromRoom(room).Landing(near, room.abstractRoom.gate);
            return at.HasValue ? room.MiddleOfTile(at.Value) + new Vector2(0f, -5f) : (Vector2?)null;
        }
    }
}
