using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 16px 帧缩到 1 小格。上下方是任意绳或实心即算连；上方不连时左右实心也算连；其余只认同种绳。
    internal sealed class RopeView : CosmeticSprite
    {
        private const int Pool = 256;
        private static readonly ConditionalWeakTable<Room, RopeView> Table = new ConditionalWeakTable<Room, RopeView>();

        private struct Cell
        {
            internal int Sx, Sy;
            internal string Element;
        }

        private readonly FineGrid _grid;
        private readonly List<Cell> _cells = new List<Cell>();
        private bool _dirty = true;

        private RopeView(FineGrid g) { _grid = g; }

        internal static void Enable()
        {
            FineGrid.RopeChanged += (g, sx, sy) => Ensure(g.Room)._dirty = true;
            FineGrid.TileChanged += (g, tx, ty) => { if (Table.TryGetValue(g.Room, out RopeView v)) v._dirty = true; };
        }

        internal static RopeView Ensure(Room room)
        {
            if (Table.TryGetValue(room, out RopeView v) && !v.slatedForDeletetion) return v;
            if (v != null) Table.Remove(room);
            v = new RopeView(FineGrid.For(room));
            Table.Add(room, v);
            room.AddObject(v);
            return v;
        }

        internal static readonly int[][] Frames =
        {
            new[] { 9, 3, 1, 0 }, new[] { 6, 3, 1, 0 }, new[] { 6, 0, 1, 0 }, new[] { 5, 0, 0, 1 },
            new[] { 12, 0, 0, 1 }, new[] { 1, 4, 2, 0 }, new[] { 1, 3, 2, 0 }, new[] { 4, 0, 0, 1 },
            new[] { 9, 0, 0, 1 }, new[] { 0, 4, 2, 0 }, new[] { 0, 3, 2, 0 }, new[] { 0, 0, 0, 1 },
            new[] { 6, 4, 1, 0 }, new[] { 1, 2, 1, 0 }, new[] { 1, 0, 1, 0 }, new[] { 1, 1, 1, 0 },
        };

        private bool Same(int sx, int sy, int tile) => _grid.Rope(sx, sy) && _grid.Ropes[_grid.SubIndex(sx, sy)] == tile;

        private void Rebuild()
        {
            _dirty = false;
            _cells.Clear();
            int h = _grid.Height;
            foreach (var kv in _grid.Ropes)
            {
                int sx = kv.Key % _grid.Width, sy = kv.Key / _grid.Width, tile = kv.Value;
                bool up = _grid.Rope(sx, sy + 1) || _grid.Solid(sx, sy + 1);
                bool down = _grid.Rope(sx, sy - 1) || _grid.Solid(sx, sy - 1);
                bool left = Same(sx - 1, sy, tile) || (!up && _grid.Solid(sx - 1, sy));
                bool right = Same(sx + 1, sy, tile) || (!up && _grid.Solid(sx + 1, sy));
                int[] f = Frames[(up ? 1 : 0) | (down ? 2 : 0) | (left ? 4 : 0) | (right ? 8 : 0)];
                int v = LevelPixel.Hash(sx, h - 1 - sy, 7) % 3;
                var rect = new RectInt((f[0] + f[2] * v) * 18, (f[1] + f[3] * v) * 18, 16, 16);
                string el = Core.Textures.Element("Images/Tiles_" + tile, rect);
                if (el != null) _cells.Add(new Cell { Sx = sx, Sy = sy, Element = el });
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Pool];
            for (int i = 0; i < Pool; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0f, anchorY = 1f, isVisible = false };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer c = newContatiner ?? rCam.ReturnFContainer("Midground");
            foreach (FSprite s in sLeaser.sprites)
            {
                s.RemoveFromContainer();
                c.AddChildAtIndex(s, 0);
            }
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            if (_dirty) Rebuild();
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            int n = 0;
            foreach (Cell c in _cells)
            {
                if (n >= Pool) break;
                float x = c.Sx * 10f, y = c.Sy * 10f;
                if (x < cam.x - 20f || y < cam.y - 20f || x > cam.x + 1420f || y > cam.y + 820f) continue;
                FSprite sp = sLeaser.sprites[n++];
                sp.element = Futile.atlasManager.GetElementWithName(c.Element);
                sp.SetPosition(new Vector2(x, y + 10f) - cam);
                sp.scale = TerraScale.Px;
                sp.color = TerraLight.Object(room, rCam, new Vector2(x + 5f, y + 5f));
                sp.isVisible = true;
            }
            for (; n < Pool; n++) sLeaser.sprites[n].isVisible = false;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
