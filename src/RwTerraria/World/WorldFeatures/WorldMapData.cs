using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    internal sealed class MapRoom
    {
        internal string Name, Region, FileName, FilePath, Error;
        internal Vector2 Center, Size;
        internal bool Shelter, Gate, FakeGate;
        internal string[] Exits;
    }

    internal sealed class MapRegion
    {
        internal string Code, Error;
        internal readonly List<MapRoom> Rooms = new List<MapRoom>();
        internal readonly Dictionary<string, MapRoom> ByName = new Dictionary<string, MapRoom>();
        internal readonly List<KeyValuePair<string, string>> Connections = new List<KeyValuePair<string, string>>();
        internal Rect Bounds;
        internal Vector2 Anchor;
        internal bool Ready;
    }

    internal static class WorldMapData
    {
        private static RainWorldGame _game;
        private static World _world;
        private static MapCatalog _catalog;
        private static List<MapRegion> _regions;
        private static List<KeyValuePair<string, string>> _links;

        internal static MapCatalog For(RainWorldGame game)
        {
            if (_game != game || _world != game.world)
            {
                _game = game; _world = game.world;
                _catalog = new MapCatalog(game); _regions = null; _links = null;
            }
            return _catalog;
        }

        internal static void Reset(RainWorldGame game)
        {
            if (_game != game) return;
            _game = null; _world = null; _catalog = null; _regions = null; _links = null;
        }

        // 雨世界的 GetAbstractRoom(string) 每比一间房都新建两个小写串，这里每帧都查，改为不分配的比较
        private static bool HasRoom(World world, string room)
        {
            foreach (AbstractRoom r in world.abstractRooms)
                if (string.Equals(r.name, room, System.StringComparison.OrdinalIgnoreCase)) return true;
            return room == "OFFSCREEN";
        }

        // 原版 OverWorld.GetRegion 每比一个区域都新建两个小写字符串，每帧要查的地方用这个
        internal static bool HasRegion(RainWorldGame game, string region)
        {
            Region[] all = game?.overWorld?.regions;
            if (all == null) return false;
            foreach (Region r in all)
                if (string.Equals(r.name, region, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static string LocationError(RainWorldGame game, string region, string room)
        {
            if (!HasRegion(game, region)) return "regionMissing";
            if (game.world?.region?.name == region)
                return !HasRoom(game.world, room) || game.world.DisabledMapRooms.Contains(room) ? "roomMissing" : null;
            MapCatalog catalog = For(game);
            catalog.Tick();
            MapRegion target = catalog.Region(region);
            if (target == null) return "regionMissing";
            if (!target.Ready) return "checking";
            if (target.Error != null) return "mapInvalid";
            return target.ByName.ContainsKey(room) ? null : "roomMissing";
        }

        internal static List<MapRegion> Regions(RainWorldGame game)
        {
            MapCatalog catalog = For(game);
            if (_regions != null) return _regions;
            catalog.Complete();
            var hide = new HashSet<string>(ContentDb.Strs(ContentDb.Read("worldmap.json"), "hide"));
            _regions = catalog.Regions.FindAll(r => r.Rooms.Count > 0 && !hide.Contains(r.Code));
            return _regions;
        }

        internal static List<KeyValuePair<string, string>> Links(RainWorldGame game)
        {
            var regions = Regions(game);
            if (_links != null) return _links;
            _links = new List<KeyValuePair<string, string>>();
            foreach (MapGate gate in _catalog.Gates)
                if (regions.Exists(r => r.Code == gate.A) && regions.Exists(r => r.Code == gate.B))
                    _links.Add(new KeyValuePair<string, string>(gate.A, gate.B));
            return _links;
        }
    }
}
