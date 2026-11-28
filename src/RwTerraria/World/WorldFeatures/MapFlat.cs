using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 不重叠的单层地图（content/map-flat.json），所有地图都按它摆房间。
    internal static class MapFlat
    {
        internal sealed class Region
        {
            internal Vector2 Size, At;
            internal readonly Dictionary<string, Vector2> Rooms = new Dictionary<string, Vector2>();
        }

        private static Dictionary<string, Region> _regions;

        internal static Region Of(string code)
        {
            if (_regions == null)
            {
                _regions = new Dictionary<string, Region>();
                foreach (KeyValuePair<string, object> kv in ContentDb.Obj(ContentDb.Read("map-flat.json"), "regions") ?? new Dictionary<string, object>())
                {
                    if (!(kv.Value is Dictionary<string, object> d)) continue;
                    var r = new Region { Size = V(ContentDb.Floats(d, "size")), At = V(ContentDb.Floats(d, "at")) };
                    foreach (KeyValuePair<string, object> room in ContentDb.Obj(d, "rooms") ?? new Dictionary<string, object>())
                        if (room.Value is List<object> l && l.Count == 2) r.Rooms[room.Key] = new Vector2(System.Convert.ToSingle(l[0]), System.Convert.ToSingle(l[1]));
                    _regions[kv.Key] = r;
                }
            }
            return code != null && _regions.TryGetValue(code, out Region g) ? g : null;
        }

        internal static Vector2 Offset(string region, string room) =>
            Of(region) is Region r && room != null && r.Rooms.TryGetValue(room, out Vector2 o) ? o : Vector2.zero;

        private static Vector2 V(float[] a) => a.Length == 2 ? new Vector2(a[0], a[1]) : Vector2.zero;
    }
}
