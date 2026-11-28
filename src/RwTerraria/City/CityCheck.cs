using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.City
{
    // 建筑建成后的自检：有问题记日志并让测试失败。
    internal static class CityCheck
    {
        private const int HookReach = 16, RestReach = 16, FootReach = 4, NearReach = 6, RackBar = 36, ClothDrop = 40, HookLength = 6;

        internal static void Validate(Room room, CityDecor.RoomDecor d)
        {
            var bad = new List<string>();
            LooseEnds(room, bad);
            foreach (DecorItem i in d.Items)
                if (CityDecor.Shown(d, i) && !Attached(room, d, i)) bad.Add($"{i.Kind} variant {i.Variant} at px ({i.X},{i.Y}) of {Name(i.Owner)} is attached to nothing");
            foreach (BuildingItem b in d.Built)
            {
                foreach (int tx in b.Dangling) bad.Add($"{Name(b)} dangles at x={tx}: nothing to land on beside or below");
                foreach (Anchor a in b.Anchors) Stand(room, b, a, bad);
                foreach (DecorItem i in b.Decor)
                    if (i.Kind == "ware" && d.Ready.Contains(b) && (Shop.Of(i) == null || Shop.Of(i).Blank)) bad.Add($"ware at px ({i.X},{i.Y}) of {Name(b)} has no stock from source {i.Stock}");
            }
            Pipes(room, bad);
            Overlaps(d, bad);
            string where = room.abstractRoom.name;
            foreach (string line in bad)
            {
                Log.Warn($"city check {where}: {line}");
                AutoTest.Runner.Fail($"city check {where}: {line}");
            }
        }

        private static string Name(BuildingItem b) => b == null ? "room file" : $"{b.Kind} at ({b.X},{b.Y})";

        private static void LooseEnds(Room room, List<string> bad)
        {
            foreach (Vector4 e in Structures.Ends(room))
            {
                int x = (int)e.x, y = (int)e.y, dx = (int)e.z, dy = (int)e.w;
                bool hit = Structures.Touches(room, x + dy * 6, y + dx * 6) || Structures.Touches(room, x - dy * 6, y - dx * 6);
                for (int k = 1; k <= 3 && !hit; k++) hit = Structures.Touches(room, x + dx * k, y + dy * k);
                if (!hit) bad.Add($"loose end at ({x / 20},{y / 20}) px ({x},{y}) toward ({dx},{dy})");
            }
        }

        internal static bool Attached(Room room, CityDecor.RoomDecor d, DecorItem i)
        {
            int x = Mathf.RoundToInt(i.X), y = Mathf.RoundToInt(i.Y), dir = i.Flip ? -1 : 1;
            switch (i.Kind)
            {
                case "post": case "jar": return Foot(room, x, y);
                case "bones": case "brazier": return Foot(room, x, y) && !Structures.Thin(room, x / 20, y / 20);
                case "rack": return Foot(room, x - i.W / 2 + 1, y) && Foot(room, x + i.W / 2 - 1, y);
                case "banner": return Near(room, x, y, 9 + NearReach) || OnPost(d,i,x,y);
                case "curtain": case "pearls": return Near(room, x, y, NearReach) && Near(room, x + i.W, y, NearReach);
                case "sign": return Near(room, x + 14 * dir, y - 2, NearReach);
                case "board": return Near(room, x, y + 6, NearReach) || OnCloth(d, x, y + 6);
                case "ware": return i.Variant == 1 ? Rests(room, x, y) : Hooked(room, d, x, y);
                case "hang": return i.Variant == 1 ? Rests(room, x, y) : i.Variant == 2 ? Near(room, x - 12 * dir, y, 3) : Hooked(room, d, x, y);
                default: return true;
            }
        }

        private static bool OnPost(CityDecor.RoomDecor d,DecorItem item,int x,int y)
        {
            foreach(DecorItem p in d.Items)if(p!=item&&p.Kind=="post"&&CityDecor.Shown(d,p)&&Mathf.Abs(x-p.X)<=15&&y>=p.Y+12&&y<=p.Y+74)return true;
            return false;
        }
        private static bool Foot(Room room, int x, int y)
        {
            for (int k = 1; k <= FootReach; k++)
                if (Structures.Touches(room, x, y - k)) return true;
            return false;
        }

        // 平放的东西实际在 HangPoint，比 y 低 8 像素
        private static bool Rests(Room room, int x, int y)
        {
            for (int k = 0; k <= RestReach; k++)
                if (Structures.Touches(room, x, y - 8 - k)) return true;
            return false;
        }

        private static bool Near(Room room, int x, int y, int rx)
        {
            for (int dx = -rx; dx <= rx; dx++)
                for (int dy = -NearReach; dy <= NearReach; dy++)
                    if (Structures.Touches(room, x + dx, y + dy)) return true;
            return false;
        }

        private static bool OnCloth(CityDecor.RoomDecor d, int x, int y)
        {
            foreach (DecorItem c in d.Items)
                if (c.Kind == "curtain" && CityDecor.Shown(d, c) && x >= c.X && x <= c.X + c.W && y <= c.Y && y >= c.Y - ClothDrop) return true;
            return false;
        }

        private static bool Hooked(Room room, CityDecor.RoomDecor d, int x, int y)
        {
            if (Structures.Touches(room, x, y) || Structures.Overhead(room, x, y, HookReach) > 0) return true;
            foreach (DecorItem r in d.Items)
            {
                if (!CityDecor.Shown(d, r)) continue;
                bool rack = r.Kind == "rack", curtain = r.Kind == "curtain";
                float bar = rack ? r.Y + RackBar : r.Y, x0 = rack ? r.X - r.W / 2f : r.X, x1 = rack ? r.X + r.W / 2f : r.X + r.W;
                if ((rack || curtain) && y >= bar - 2f && y <= bar + HookLength && x >= x0 - 3f && x <= x1 + 3f) return true;
            }
            return false;
        }

        private static void Stand(Room room, BuildingItem b, Anchor a, List<string> bad)
        {
            Room.Tile at = room.GetTile(a.Tile), below = room.GetTile(a.Tile.x, a.Tile.y - 1);
            string name = $"{a.Role} anchor ({a.Tile.x},{a.Tile.y}) of {Name(b)}";
            if (at.Solid) bad.Add(name + " is inside something solid");
            else if (below.Terrain == Room.Tile.TerrainType.Air && !below.horizontalBeam && at.Terrain != Room.Tile.TerrainType.Slope) bad.Add(name + " has nothing to stand on");
            else if (!room.aimap.TileAccessibleToCreature(a.Tile.x, a.Tile.y, StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Scavenger))) bad.Add(name + " is not accessible to scavengers");
        }

        // 管道口只有一面朝外，口的四邻不会有原本空着、被写成实心的格，除非堵了口前
        private static void Pipes(Room room, List<string> bad)
        {
            foreach (ShortcutData s in room.shortcuts)
            {
                if (Structures.Overwritten(room, s.StartTile)) bad.Add($"pipe mouth ({s.StartTile.x},{s.StartTile.y}) was overwritten");
                foreach (IntVector2 dir in Custom.fourDirections)
                {
                    IntVector2 t = s.StartTile + dir;
                    if (Structures.Overwritten(room, t) && room.GetTile(t).Solid) bad.Add($"pipe mouth ({s.StartTile.x},{s.StartTile.y}) is blocked at ({t.x},{t.y})");
                }
            }
        }

        private static Dictionary<int, Vector2Int> Body(BuildingItem b)
        {
            var body = new Dictionary<int, Vector2Int>();
            if (b.Kind == "rope") return body;
            if (b.Kind == "walkway")
            {
                for (int tx = b.X; tx < b.X + b.W; tx++) body[tx] = new Vector2Int(b.Y - 1, b.Y - 1);
                return body;
            }
            for (int tx = b.X; tx < b.X + b.W; tx++) body[tx] = new Vector2Int(b.Y, b.Y);
            foreach (IntVector2 c in b.Cells)
                body[c.x] = body.TryGetValue(c.x, out Vector2Int r) ? new Vector2Int(Mathf.Min(r.x, c.y), Mathf.Max(r.y, c.y)) : new Vector2Int(c.y, c.y);
            return body;
        }

        private static void Overlaps(CityDecor.RoomDecor d, List<string> bad)
        {
            var built = new List<BuildingItem>(d.Built);
            var bodies = built.ConvertAll(Body);
            for (int a = 0; a < built.Count; a++)
                for (int b = a + 1; b < built.Count; b++)
                    foreach (KeyValuePair<int, Vector2Int> col in bodies[a])
                    {
                        if (!bodies[b].TryGetValue(col.Key, out Vector2Int r) || col.Value.x > r.y || r.x > col.Value.y) continue;
                        bad.Add($"{Name(built[a])} overlaps {Name(built[b])} at x={col.Key}, rows {Mathf.Max(col.Value.x, r.x)} to {Mathf.Min(col.Value.y, r.y)}");
                        break;
                    }
        }
    }
}
