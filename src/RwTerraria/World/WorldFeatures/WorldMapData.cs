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

        internal static string LocationError(RainWorldGame game, string region, string room)
        {
            if (game?.overWorld?.GetRegion(region) == null) return "regionMissing";
            if (game.world?.region?.name == region)
                return game.world.GetAbstractRoom(room) == null || game.world.DisabledMapRooms.Contains(room) ? "roomMissing" : null;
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
            var hide = new HashSet<string>(ContentDb.Strs(ContentDb.Read("world/worldmap.json"), "hide"));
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
