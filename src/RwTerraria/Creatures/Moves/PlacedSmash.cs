using System;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    internal static class PlacedSmash
    {
        /// <summary>打碎 r（房间 px）内玩家放置的方块（当前实心而原始不实心的小格，无视锁房）与家具并掉落；原始地形不动。返回打碎数。</summary>
        internal static int Smash(Room room, Rect r, Action<string> note)
        {
            if (room == null) return 0;
            WorldSys.FineGrid g = WorldSys.FineGrid.For(room);
            int n = 0;
            for (int sx = Mathf.FloorToInt(r.xMin / 10f); sx <= Mathf.FloorToInt(r.xMax / 10f); sx++)
                for (int sy = Mathf.FloorToInt(r.yMin / 10f); sy <= Mathf.FloorToInt(r.yMax / 10f); sy++)
                {
                    if (sx < 0 || sy < 0 || sx >= g.Width || sy >= g.Height) continue;
                    int j = g.Height - 1 - sy;
                    Items.PlacedObject o = Items.Stations.At(room, sx, j);
                    if (o != null) { Items.Stations.Break(room, o); n++; continue; }
                    if (!g.Solid(sx, sy) || g.OrigSolid(sx, sy)) continue;
                    int tile = g.Placed.TryGetValue(g.SubIndex(sx, sy), out int t) ? t : 0;
                    if (g.Force(sx, sy, false) != WorldSys.EditResult.Changed) continue;
                    int item = VanillaDataSys.ItemDef.ItemForTile(tile);
                    if (item > 0) Items.WorldItem.Spawn(room, new Vector2(sx * 16f + 8f, j * 16f + 8f), item, 1);
                    n++;
                }
            if (n > 0)
            {
                room.PlaySound(SoundID.Rock_Hit_Wall, r.center, 1f, 0.7f);
                note?.Invoke($"smashed {n} placed cells near {room.GetTilePosition(r.center)}");
            }
            return n;
        }
    }
}
