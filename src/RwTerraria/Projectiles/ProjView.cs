using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>一个要画的精灵：位置为泰拉 px，Anchor 为 Futile 锚点（左下原点），Rot 为弧度（屏幕顺时针为正）。</summary>
    internal struct DrawCmd
    {
        internal long Id;
        internal string Element;
        internal Vector2 Pos, Scale, Anchor;
        internal float Rot;
        internal Color Color;
        internal bool Bright, Additive;
    }

    internal sealed class ProjDraw
    {
        internal readonly List<DrawCmd> Cmds = new List<DrawCmd>();
        private long _id;
        private int _sub;

        internal void Begin(Proj p) => Begin((long)p.Serial << 16);

        internal void Begin(long id)
        {
            _id = id;
            _sub = 0;
        }

        internal static string FrameElement(string asset, int frame, int frames, out Vector2 size)
        {
            Vector2 full = Textures.Size(asset);
            frames = Mathf.Max(1, frames);
            int fh = (int)full.y / frames;
            size = new Vector2(full.x, fh);
            return frames == 1 ? Textures.Element(asset) : Textures.Element(asset, new RectInt(0, fh * Mathf.Clamp(frame, 0, frames - 1), (int)full.x, fh));
        }

        private static string Element(Proj p, out Vector2 size)
        {
            return FrameElement(p.Def.Texture, p.Frame, p.Def.Frames, out size);
        }

        internal void Sprite(string element, Vector2 pos, Vector2 size, Vector2 origin, float rotation, Vector2 scale, bool flipX, Color color, bool bright = false, bool additive = false)
        {
            if (element == null) return;
            float ox = flipX ? size.x - origin.x : origin.x;
            Cmds.Add(new DrawCmd
            {
                Id = _id + _sub++,
                Element = element,
                Pos = pos,
                Anchor = new Vector2(ox / Mathf.Max(1f, size.x), 1f - origin.y / Mathf.Max(1f, size.y)),
                Rot = rotation,
                Scale = new Vector2(flipX ? -scale.x : scale.x, scale.y),
                Color = color,
                Bright = bright,
                Additive = additive,
            });
        }

        internal void Sprite(string element, Vector2 pos, Vector2 size, Vector2 origin, float rotation, float scale, bool flipX, Color color, bool bright = false, bool additive = false) =>
            Sprite(element, pos, size, origin, rotation, new Vector2(scale, scale), flipX, color, bright, additive);

        internal static Color Opacity(Proj p) => new Color(1f, 1f, 1f, (255 - Mathf.Clamp(p.Alpha, 0, 255)) / 255f);

        internal void Generic(Proj p, float offX = 0f, float offY = 0f, bool bright = false)
        {
            string el = Element(p, out Vector2 size);
            Vector2 pos = new Vector2(p.Position.x + size.x * 0.5f + offX, p.Position.y + p.Height * 0.5f);
            Sprite(el, pos, size, new Vector2(size.x * 0.5f, p.Height * 0.5f + offY), p.Rotation, p.Scale, p.SpriteDirection == -1, Opacity(p), bright);
        }

        internal void Centered(Proj p, Color color, bool bright = false)
        {
            string el = Element(p, out Vector2 size);
            Sprite(el, p.Center, size, size * 0.5f, p.Rotation, p.Scale, p.SpriteDirection == -1, color, bright);
        }

        internal void Chain(string asset, Vector2 from, Vector2 to, float step, float minLeft = 0f, Color? color = null, bool bright = false)
        {
            string el = Textures.Element(asset);
            if (el == null || step <= 0f) return;
            Vector2 size = Textures.Size(asset);
            Vector2 d = to - from;
            float len = d.magnitude;
            if (len < 1e-3f) return;
            Vector2 n = d / len;
            float rot = Mathf.Atan2(n.y, n.x) - Mathf.PI / 2f;
            for (float s = 0f; len - s > minLeft && _sub < 4000; s += step)
                Sprite(el, from + n * s, size, size * 0.5f, rot, 1f, false, color ?? Color.white, bright);
        }

        internal void Line(string asset, Vector2 a, Vector2 b, Color color)
        {
            string el = Textures.Element(asset);
            if (el == null) return;
            Vector2 size = Textures.Size(asset);
            Vector2 d = b - a;
            float rot = Mathf.Atan2(d.y, d.x) - Mathf.PI / 2f;
            Sprite(el, a, size, new Vector2(size.x * 0.5f, 0f), rot, new Vector2(1f, (d.magnitude + 0.5f) / Mathf.Max(1f, size.y)), false, color);
        }
    }

    internal sealed class ProjView : CosmeticSprite
    {
        private const int Pool = 1000;

        private readonly float _roomH;
        private List<DrawCmd> _cur = new List<DrawCmd>(), _prev = new List<DrawCmd>();
        private readonly Dictionary<long, DrawCmd> _prevById = new Dictionary<long, DrawCmd>();

        internal ProjView(float roomH) => _roomH = roomH;

        internal void Capture(List<DrawCmd> cmds)
        {
            List<DrawCmd> t = _prev;
            _prev = _cur;
            _cur = t;
            _cur.Clear();
            _cur.AddRange(cmds);
            _prevById.Clear();
            foreach (DrawCmd c in _prev) _prevById[c.Id] = c;
        }

        private Vector2 ToRoom(Vector2 t) => TerraScale.ToRoom(t, _roomH);

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Pool];
            for (int i = 0; i < Pool; i++) sLeaser.sprites[i] = new FSprite("pixel") { isVisible = false };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Water"));
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            int n = 0;
            foreach (DrawCmd c in _cur)
            {
                if (n >= Pool) break;
                FSprite sp = sLeaser.sprites[n++];
                sp.element = Futile.atlasManager.GetElementWithName(c.Element);
                Vector2 pos = c.Pos;
                float rot = c.Rot;
                if (_prevById.TryGetValue(c.Id, out DrawCmd o) && o.Element == c.Element && (o.Pos - c.Pos).sqrMagnitude < 160f * 160f)
                {
                    pos = Vector2.Lerp(o.Pos, c.Pos, timeStacker);
                    rot = Mathf.LerpAngle(o.Rot * Mathf.Rad2Deg, c.Rot * Mathf.Rad2Deg, timeStacker) * Mathf.Deg2Rad;
                }
                Vector2 r = ToRoom(pos);
                sp.SetPosition(r - camPos);
                sp.anchorX = c.Anchor.x;
                sp.anchorY = c.Anchor.y;
                sp.scaleX = c.Scale.x * TerraScale.Px;
                sp.scaleY = c.Scale.y * TerraScale.Px;
                sp.rotation = rot * Mathf.Rad2Deg;
                Color col = c.Color;
                if (!c.Bright)
                {
                    Color lit = TerraLight.Tint(room, rCam, r);
                    col = new Color(col.r * lit.r, col.g * lit.g, col.b * lit.b, col.a);
                }
                sp.color = col;
                sp.shader = c.Additive ? rCam.game.rainWorld.Shaders["BasicAdditive"] : FShader.defaultShader;
                sp.isVisible = true;
            }
            for (; n < Pool; n++) sLeaser.sprites[n].isVisible = false;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
