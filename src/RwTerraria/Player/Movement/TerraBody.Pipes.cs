using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 出管：沿通道找出口，放不下时连进下一个管口或原路进回。
    internal sealed partial class TerraBody
    {
        private IntVector2? _pipeExit;
        private IntVector2 _lastEntered;
        private Room _lastEnteredRoom;
        private int _hops;
        private const int MaxHops = 6;

        internal void NotePipeExit(IntVector2 entrance, Room room)
        {
            if (_p.enteringShortCut.HasValue && !_pipeExit.HasValue) return;
            _needsSync = true;
            if (_steed != null) return;
            _pipeExit = entrance;
            if (_hops >= MaxHops || room == null) return;
            IntVector2? next = PlayerSys.PipeInteract.ChainNext(room, entrance);
            if (next.HasValue && room == _lastEnteredRoom && next.Value == _lastEntered) next = null;
            if (!next.HasValue)
            {
                _room = room;
                _t = new TerraTiles(FineGrid.For(room));
                OpenShelterDoor(room);
                if (PlayerSys.PipeInteract.Allowed(room, entrance) && !PipeExitSpot(entrance, out _, out _).HasValue) next = entrance;
            }
            if (!next.HasValue) return;
            _hops++;
            _pipeExit = null;
            _lastEntered = next.Value;
            _lastEnteredRoom = room;
            Vector2 at = room.MiddleOfTile(next.Value) - Custom.IntVector2ToVector2(room.ShorcutEntranceHoleDirection(next.Value)) * 5f;
            foreach (BodyChunk ch in _p.bodyChunks)
            {
                ch.HardSetPosition(at);
                ch.vel = Vector2.zero;
            }
            _p.enteringShortCut = next.Value;
            Log.Info($"pipe exit {entrance} in {room.abstractRoom.name}: {(next.Value == entrance ? "no room, back in" : "chain into " + next.Value)}");
        }

        // 周期开始时避难所门要十来秒才开；泰拉人物挤不进门外的一格通道，进来时直接把正在开的门打开
        private static void OpenShelterDoor(Room room)
        {
            foreach (UpdatableAndDeletable u in room.updateList)
            {
                if (!(u is ShelterDoor d) || d.closeSpeed >= 0f || d.closedFac <= 0f) continue;
                d.closedFac = 0f;
                foreach (IntVector2 t in d.closeTiles) room.GetTile(t).Terrain = Room.Tile.TerrainType.Air;
                d.lastClosed = false;
            }
        }

        private Vector2? PipeExitSpot(IntVector2 entrance, out IntVector2 dir, out bool crawl)
        {
            crawl = false;
            dir = default;
            if (_room.GetTile(entrance).Terrain != Room.Tile.TerrainType.ShortcutEntrance) return null;
            List<IntVector2> path = PlayerSys.PipeInteract.ExitPath(_room, entrance, 12, out dir);
            float[] dys = { 0f, -16f, 16f, -32f };
            foreach (IntVector2 c in path)
            {
                if (c != entrance && _room.GetTile(c).Solid) break;
                for (int k = 0; k < (Crawling ? 1 : 2); k++)
                {
                    int w = k == 0 ? W : CrawlSize, h = k == 0 ? H : CrawlSize;
                    Vector2 basePos = _t.ToTerra(new Vector2(c.x * 20f + 10f, c.y * 20f), w, h);
                    foreach (float dy in dys)
                    {
                        Vector2 p = basePos + new Vector2(0f, dy);
                        if (TerraCollision.SolidCollision(_t, p, w, h)) continue;
                        crawl = k == 1;
                        Log.Info($"pipe exit {entrance} dir {dir}: body at tile {c} (dy {dy}, crawl {crawl}) after {path.IndexOf(c)} tiles");
                        return p;
                    }
                }
            }
            Log.Info($"pipe exit {entrance}: no free spot along {path.Count} tiles");
            return null;
        }
    }
}
