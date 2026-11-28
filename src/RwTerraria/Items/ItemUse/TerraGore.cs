using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 每房间一个的泰拉烟团池，池满时丢弃新的。
    internal sealed class TerraGore : CosmeticSprite
    {
        private const int GorePool = 128;

        internal sealed class Smoke
        {
            internal Vector2 Position, LastPos, Velocity;
            internal float Scale, LastScale, Rotation, LastRot;
            internal int Type, Alpha;
        }

        private static readonly GameTable<Room, TerraGore> Table = new GameTable<Room, TerraGore>();

        private readonly FineGrid _grid;
        private readonly List<Smoke> _smoke = new List<Smoke>();
        private readonly Stack<Smoke> _freeSmoke = new Stack<Smoke>();
        private float _frameAcc;

        private TerraGore(FineGrid grid) { _grid = grid; }

        internal void Shift(float dx)
        {
            foreach (Smoke s in _smoke)
            {
                s.Position.x += dx / TerraScale.Px;
                s.LastPos.x += dx / TerraScale.Px;
            }
        }

        internal static TerraGore For(Room room)
        {
            if (Table.TryGetValue(room, out TerraGore g) && !g.slatedForDeletetion) return g;
            if (g != null) Table.Remove(room);
            g = new TerraGore(FineGrid.For(room));
            Table.Add(room, g);
            room.AddObject(g);
            return g;
        }

        internal int Count => _smoke.Count;

        private static readonly Smoke Dummy = new Smoke();
        private static readonly Dictionary<int, string> GoreAssets = new Dictionary<int, string>();

        private static string Asset(Dictionary<int, string> cache, string prefix, int type)
        {
            if (!cache.TryGetValue(type, out string a)) cache[type] = a = prefix + type;
            return a;
        }

        internal Smoke NewGore(Vector2 pos, Vector2 vel, int type, float scale = 1f)
        {
            if (_smoke.Count >= GorePool) return Dummy;
            Smoke s = _freeSmoke.Count > 0 ? _freeSmoke.Pop() : new Smoke();
            s.Position = s.LastPos = pos;
            s.Velocity = vel + new Vector2(Random.Range(-20, 21) * 0.1f, -Random.Range(10, 31) * 0.1f);
            s.Type = type;
            s.Alpha = 0;
            s.Scale = s.LastScale = scale;
            s.Rotation = s.LastRot = 0f;
            _smoke.Add(s);
            return s;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            foreach (Smoke s in _smoke)
            {
                s.LastPos = s.Position;
                s.LastScale = s.Scale;
                s.LastRot = s.Rotation;
            }
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                for (int i = _smoke.Count - 1; i >= 0; i--)
                {
                    Smoke s = _smoke[i];
                    s.Velocity *= 0.98f;
                    s.Scale -= 0.007f;
                    if (s.Scale < 0.1f)
                    {
                        s.Scale = 0.1f;
                        s.Alpha = 255;
                    }
                    s.Alpha += 2;
                    s.Position += s.Velocity;
                    if (s.Alpha < 255) continue;
                    _smoke.RemoveAt(i);
                    _freeSmoke.Push(s);
                }
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[GorePool];
            for (int i = 0; i < sLeaser.sprites.Length; i++) sLeaser.sprites[i] = new FSprite("pixel") { isVisible = false };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Foreground"));
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            float roomH = _grid.Height * 10f;
            int n = 0;
            foreach (Smoke s in _smoke)
            {
                string asset = Asset(GoreAssets, "Images/Gore_", s.Type);
                string el = Core.Textures.Element(asset);
                if (el == null) continue;
                FSprite sp = sLeaser.sprites[n++];
                sp.element = Futile.atlasManager.GetElementWithName(el);
                Vector2 size = Core.Textures.Size(asset);
                Vector2 r = TerraScale.ToRoom(Vector2.Lerp(s.LastPos, s.Position, timeStacker) + size / 2f, roomH);
                sp.SetPosition(r - cam);
                sp.scale = Mathf.Lerp(s.LastScale, s.Scale, timeStacker) * TerraScale.Px;
                sp.rotation = Mathf.Lerp(s.LastRot, s.Rotation, timeStacker) * Mathf.Rad2Deg;
                Color c = TerraLight.Tint(room, rCam, r);
                c.a = (255 - Mathf.Clamp(s.Alpha, 0, 255)) / 255f;
                sp.color = c;
                sp.isVisible = true;
            }
            for (; n < sLeaser.sprites.Length; n++) sLeaser.sprites[n].isVisible = false;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
