using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RWCustom;

namespace RwTerraria.WorldSys
{
    // Plain room geometry, shared by preview and landing selection. No realized World is needed to browse.
    internal sealed class MapGeometry
    {
        internal int Width, Height, Water = -1;
        internal byte[] Terrain;
        internal bool[] Hazard;
        internal readonly List<IntVector2> Entrances = new List<IntVector2>();
        internal bool LethalWater, InvertedWater;

        internal static MapGeometry Read(string path)
        {
            string[] lines = File.ReadAllLines(path);
            RoomPreprocessor.VersionFix(ref lines);
            string[] header = lines[1].Split('|'), size = header[0].Split('*');
            var g = new MapGeometry { Width = int.Parse(size[0]), Height = int.Parse(size[1]), Water = int.Parse(header[1]) };
            if (g.Width < 1 || g.Height < 1 || g.Width * (long)g.Height > 4000000) throw new InvalidDataException("invalid room dimensions");
            g.Terrain = new byte[g.Width * g.Height];
            g.Hazard = new bool[g.Terrain.Length];
            string[] cells = lines[11].Split('|');
            if (cells.Length < g.Terrain.Length) throw new InvalidDataException("incomplete terrain");
            for (int i = 0; i < g.Terrain.Length; i++)
            {
                int x = i / g.Height, y = g.Height - 1 - i % g.Height;
                string[] cell = cells[i].Split(',');
                g.Terrain[x + y * g.Width] = byte.Parse(cell[0], CultureInfo.InvariantCulture);
                if (Array.IndexOf(cell, "4") >= 0) g.Entrances.Add(new IntVector2(x, y));
                if (Array.IndexOf(cell, "11") >= 0) for (int dy = 0; dy < 6 && y + dy < g.Height; dy++) g.Hazard[x + (y + dy) * g.Width] = true;
            }
            return g;
        }

        internal static MapGeometry FromRoom(Room room)
        {
            var g = new MapGeometry { Width = room.TileWidth, Height = room.TileHeight, Water = room.water ? room.defaultWaterLevel : -1, LethalWater = room.waterObject?.WaterIsLethal ?? false, InvertedWater = room.waterInverted };
            g.Terrain = new byte[g.Width * g.Height];
            g.Hazard = new bool[g.Terrain.Length];
            FineGrid fine = FineGrid.For(room);
            for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++)
            {
                var tile = room.GetTile(x, y);
                bool occupied = fine != null && (fine.Solid(x * 2, y * 2) || fine.Solid(x * 2 + 1, y * 2) || fine.Solid(x * 2, y * 2 + 1) || fine.Solid(x * 2 + 1, y * 2 + 1));
                g.Terrain[x + y * g.Width] = occupied && tile.Terrain != Room.Tile.TerrainType.Floor ? (byte)1 : (byte)tile.Terrain;
                if (tile.wormGrass) for (int dy = 0; dy < 6 && y + dy < g.Height; dy++) g.Hazard[x + (y + dy) * g.Width] = true;
            }
            if (room.shortcuts != null) foreach (ShortcutData s in room.shortcuts)
                if (s.shortCutType == ShortcutData.Type.RoomExit && s.destNode >= 0 && s.destNode < room.abstractRoom.connections.Length && room.abstractRoom.connections[s.destNode] >= 0) g.Entrances.Add(s.StartTile);
            return g;
        }

        internal byte At(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? (byte)1 : Terrain[x + y * Width];
        internal bool Wet(int y) => Water >= 0 && (InvertedWater ? y >= Water : y <= Water);
        private bool Clear(int x, int y) => At(x, y) == 0 || At(x, y) == 3;
        private bool Usable(int x, int y)
        {
            if (x < 2 || x >= Width - 2 || y < 3 || y >= Height - 3 || LethalWater && (Wet(y) || Wet(y + 2)) || Hazard != null && Hazard[x + y * Width]) return false;
            return Clear(x, y) && Clear(x, y + 1) && Clear(x, y + 2) && Clear(x - 1, y + 1) && Clear(x + 1, y + 1);
        }

        internal IntVector2? Landing(IntVector2? near, bool gate = false)
        {
            IntVector2 anchor = near ?? (Entrances.Count > 0 ? Entrances[0] : new IntVector2(Width / 2, Height / 2));
            int side = gate && Entrances.Count > 0 ? (Entrances[0].x < Width / 2 ? -1 : 1) : 0;
            IntVector2? best = null;
            int score = int.MaxValue;
            int[] paths = !near.HasValue && Entrances.Count > 0 ? Paths(side) : null;
            for (int y = 3; y < Height - 3; y++) for (int x = 2; x < Width - 2; x++)
            {
                int distance = Math.Abs(x - anchor.x) + Math.Abs(y - anchor.y);
                if (near.HasValue && distance > 5 || !near.HasValue && side != 0 && (x < Width / 2 ? -1 : 1) != side || !Usable(x, y)) continue;
                byte below = At(x, y - 1);
                bool floor = below == 1 || below == 2 || below == 3;
                bool swim = Wet(y) && !LethalWater;
                if (!near.HasValue && !floor && !swim) continue;
                if (paths != null) { distance = paths[x + y * Width]; if (distance < 0) continue; }
                int d = distance + (!near.HasValue && swim ? Width + Height : 0);
                if (d < score) { score = d; best = new IntVector2(x, y); }
            }
            return best;
        }

        private int[] Paths(int side)
        {
            var distance = new int[Width * Height];
            for (int i = 0; i < distance.Length; i++) distance[i] = -1;
            var queue = new Queue<int>();
            void Seed(int x, int y, int d)
            {
                if (x < 1 || x >= Width - 1 || y < 1 || y >= Height - 1 || !Clear(x, y)) return;
                int i = x + y * Width;
                if (distance[i] >= 0) return;
                distance[i] = d; queue.Enqueue(i);
            }
            foreach (IntVector2 entrance in Entrances)
            {
                if (side != 0 && (entrance.x < Width / 2 ? -1 : 1) != side) continue;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) Seed(entrance.x + dx, entrance.y + dy, 0);
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % Width, y = i / Width, d = distance[i] + 1;
                Seed(x - 1, y, d); Seed(x + 1, y, d); Seed(x, y - 1, d); Seed(x, y + 1, d);
            }
            return distance;
        }
    }
}
