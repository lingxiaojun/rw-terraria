using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.City
{
    // 把一个房间显示阶段内的装饰画成随房间调色板着色的精灵。
    internal sealed class DecorView : CosmeticSprite
    {
        private const int Line = 0, Circle = 1, Mesh = 2, Flame = 3, Spark = 4;
        private const int Black = 0, Edge = 1, Bone = 2, Pale = 3, Cloth = 4, Dirt = 5, Warm = 6, Plate = 7;
        private static readonly Color WarmColor = new Color(1f, 0.78f, 0.45f), Ember = new Color(0.95f, 0.28f, 0.1f), Refused = new Color(0.9f, 0.15f, 0.1f);
        private static readonly Color PlateColor = new Color(0.8f, 0.75f, 0.63f);
        private static readonly Color Slate = new Color32(40, 33, 35, 255), Frame = new Color32(118, 90, 72, 255);
        // 5×6 格里的 x0, y0, x1, y1
        private static readonly float[][] Strokes =
        {
            new[] { 0f, 6f, 5f, 6f }, new[] { 2.5f, 6f, 2.5f, 0f }, new[] { 2.5f, 3f, 5f, 3f }, new[] { 0.5f, 3f, 0.5f, 0f }, new[] { 0f, 0f, 5f, 0f },
        };

        private sealed class Part
        {
            internal FSprite Node;
            internal int Kind, Tone;
            internal Color? Fixed;
            internal bool Behind;
            internal Vector2[] P;
            internal float[] Sway, Shade;
            internal float Size, Phase;
        }

        private sealed class Shape
        {
            internal DecorItem Item;
            internal readonly List<Part> Parts = new List<Part>();
            internal LightSource Light;
            internal string Container;
        }

        private readonly CityDecor.RoomDecor _d;
        private readonly List<Shape> _shapes = new List<Shape>();
        private int _t;

        internal DecorView(CityDecor.RoomDecor d) { _d = d; }

        public override void Update(bool eu)
        {
            base.Update(eu);
            _t++;
            if (room == null || !room.shortCutsReady) return;
            Shop.Tick(room, _d);
            CityDecor.SyncHung(room, _d);
            if (_d.Unchecked && (AutoTest.Runner.Game != null || TerraSettings.DeveloperEnabled) && room.readyForAI && AimapSync.Settled(room))
            {
                _d.Unchecked = false;
                CityCheck.Validate(room, _d);
            }
            foreach (Shape s in _shapes)
            {
                if (s.Light == null) continue;
                float f = 0.8f + 0.2f * Mathf.PerlinNoise(_t * 0.12f, s.Item.X * 0.01f);
                s.Light.stayAlive = true;
                s.Light.setAlpha = f;
                s.Light.setRad = 170f * (0.9f + 0.1f * f);
            }
        }

        // 须等整拍更新和碰撞跑完再钉、并同时设上一帧位置和朝向，不然画面会抽
        internal static void Pin(DecorItem i, PhysicalObject o)
        {
            Vector2 at = CityDecor.HangPoint(i);
            o.CollideWithObjects = false;
            foreach (BodyChunk ch in o.bodyChunks)
            {
                ch.HardSetPosition(at);
                ch.vel = Vector2.zero;
            }
            if (!(o is Weapon w)) return;
            Vector2 dir = i.Kind == "stored" ? RWCustom.Custom.DegToVec(i.Tilt) : i.Variant == 1 ? new Vector2(i.Flip ? -1f : 1f, 0f) : new Vector2(0f, -1f);
            w.rotation = w.lastRotation = dir;
            w.setRotation = null;
            w.rotationSpeed = 0f;
            w.vibrate = 0;
            if (w is Spear sp) sp.spinning = false;
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[0];
            _d.Dirty = true;
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            foreach (Shape s in _shapes)
            {
                FContainer c = newContatiner ?? rCam.ReturnFContainer(s.Container);
                foreach (Part p in s.Parts)
                {
                    p.Node.RemoveFromContainer();
                    (p.Behind && newContatiner == null ? rCam.ReturnFContainer("Background") : c).AddChild(p.Node);
                }
            }
        }

        public override void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette)
        {
            foreach (Shape s in _shapes)
            {
                Color[] tones = TonesAt(palette, s.Item.Depth, Mathf.RoundToInt(s.Item.X * 7f + s.Item.Y * 13f));
                foreach (Part p in s.Parts)
                {
                    Color c = p.Fixed ?? tones[p.Tone];
                    if (p.Node is TriangleMesh m && p.Shade != null)
                        for (int v = 0; v < p.Shade.Length; v++) m.verticeColors[v] = Color.Lerp(c, tones[Dirt], p.Shade[v]);
                    else p.Node.color = c;
                }
                if (s.Light != null) s.Light.color = s.Item.Kind == "furnace" ? Color.Lerp(Ember, tones[Warm], 0.5f) : tones[Warm];
            }
        }

        private static readonly Color[] ClothHues = { new Color(0.55f, 0.18f, 0.14f), new Color(0.6f, 0.45f, 0.2f), new Color(0.25f, 0.32f, 0.42f), new Color(0.5f, 0.3f, 0.2f) };

        private static Color[] TonesAt(RoomPalette pal, int depth, int seed)
        {
            Texture2D tex = pal.texture;
            float fog = depth * pal.fogAmount / 30f;
            Color Fogged(Color c) => Color.Lerp(new Color(c.r, c.g, c.b), pal.fogColor, fog);
            Color Shade(int group, bool lit) => Fogged(tex.GetPixel(depth, lit ? group + 3 : group));
            Color cloth = Color.Lerp(ClothHues[WorldSys.LevelPixel.Hash(seed, 0, 61) % ClothHues.Length], pal.blackColor, 0.35f);
            return new[]
            {
                Shade(0, false), Shade(0, true), Shade(1, false), Shade(2, true), Fogged(cloth), Fogged(Color.Lerp(cloth, tex.GetPixel(depth, 0), 0.5f)), Fogged(WarmColor),
                Fogged(Color.Lerp(PlateColor, pal.blackColor, 0.2f)),
            };
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null || rCam.room != room) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            if (_d.Dirty) Rebuild(sLeaser, rCam);
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            float t = _t + timeStacker;
            foreach (Shape s in _shapes)
                foreach (Part p in s.Parts) Place(p, cam, t);
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }

        private void Rebuild(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            _d.Dirty = false;
            sLeaser.RemoveAllSpritesFromContainer();
            foreach (Shape s in _shapes) s.Light?.Destroy();
            _shapes.Clear();
            var sprites = new List<FSprite>();
            foreach (DecorItem i in _d.Items)
            {
                if (!CityDecor.Shown(_d, i)) continue;
                var s = new Shape { Item = i, Container = ContainerOf(i) };
                var b = new Builder(s.Parts, i);
                Build(b, i, room);
                i.Bounds=Bounds(s.Parts);
                foreach (Part p in s.Parts) sprites.Add(p.Node);
                if ((i.Kind == "brazier" || i.Kind == "furnace") && CityDecor.Burning(room, i))
                {
                    s.Light = new LightSource(b.R(0f, i.Kind == "furnace" ? 2f : i.W > 60 ? Structures.BowlHeight + 10f : 22f), false, WarmColor, this) { requireUpKeep = true, affectedByPaletteDarkness = 0.5f };
                    room.AddObject(s.Light);
                }
                _shapes.Add(s);
            }
            sLeaser.sprites = sprites.ToArray();
            AddToContainer(sLeaser, rCam, null);
            ApplyPalette(sLeaser, rCam, rCam.currentPalette);
        }

        private static Rect Bounds(List<Part> parts)
        {
            float x0=float.MaxValue,y0=float.MaxValue,x1=float.MinValue,y1=float.MinValue;
            foreach(Part p in parts)
            {
                if(p.Kind==Flame||p.Kind==Spark)continue;
                float pad=p.Kind==Circle?p.Size:p.Kind==Line?p.Size*.5f:0;
                foreach(Vector2 v in p.P){x0=Mathf.Min(x0,v.x-pad);y0=Mathf.Min(y0,v.y-pad);x1=Mathf.Max(x1,v.x+pad);y1=Mathf.Max(y1,v.y+pad);}
            }
            return x0==float.MaxValue?default:Rect.MinMaxRect(x0,y0,x1,y1);
        }
        // 关卡图会盖住前景层及以下的精灵，所以价签放到关卡图和灯光之上
        private static string ContainerOf(DecorItem i) =>
            i.Depth >= 20 ? "Background" : i.Depth >= 10 ? "Midground" : i.Kind == "ware" && i.Variant == 1 ? "Shortcuts" : "Items";

        private static void Place(Part p, Vector2 cam, float t)
        {
            switch (p.Kind)
            {
                case Line:
                {
                    Vector2 a = At(p, 0, t) - cam, b = At(p, 1, t) - cam;
                    p.Node.SetPosition(a);
                    p.Node.rotation = Custom.VecToDeg(b - a);
                    p.Node.scaleY = (b - a).magnitude;
                    p.Node.scaleX = p.Size;
                    break;
                }
                case Circle:
                    p.Node.SetPosition(At(p, 0, t) - cam);
                    p.Node.scale = p.Size / 10f;
                    break;
                case Mesh:
                {
                    var m = (TriangleMesh)p.Node;
                    for (int v = 0; v < p.P.Length; v++) m.MoveVertice(v, At(p, v, t) - cam);
                    break;
                }
                case Flame:
                {
                    float k = Mathf.PerlinNoise(t * 0.15f + p.Phase, p.Phase * 3f);
                    p.Node.SetPosition(p.P[0] + new Vector2(Mathf.Sin(t * 0.23f + p.Phase * 7f) * 1.5f, k * 4f) - cam);
                    p.Node.scale = p.Size * (0.7f + 0.5f * k) / 10f;
                    p.Node.alpha = 0.6f + 0.4f * k;
                    break;
                }
                case Spark:
                {
                    float life = (t * 0.5f + p.Phase * 40f) % 40f;
                    p.Node.SetPosition(p.P[0] + new Vector2(Mathf.Sin(life * 0.3f + p.Phase * 6f) * 3f, life) - cam);
                    p.Node.alpha = 1f - life / 40f;
                    p.Node.scale = p.Size / 10f;
                    break;
                }
            }
        }

        private static Vector2 At(Part p, int v, float t)
        {
            Vector2 at = p.P[v];
            if (p.Sway == null || p.Sway[v] == 0f) return at;
            float w = p.Sway[v];
            float x = Mathf.Sin(t * 0.055f + at.x * 0.012f + p.Phase) * 2.5f + Mathf.Sin(t * 0.19f + p.Phase * 1.7f) * 0.8f;
            return at + new Vector2(x * w, -Mathf.Abs(Mathf.Sin(t * 0.07f + p.Phase)) * 0.6f * w);
        }

        private sealed class Builder
        {
            private readonly List<Part> _parts;
            private readonly Vector2 _o;
            private readonly float _dir;
            private readonly int _seed;

            internal Builder(List<Part> parts, DecorItem i)
            {
                _parts = parts;
                _o = new Vector2(i.X, i.Y);
                _dir = i.Flip ? -1f : 1f;
                _seed = Mathf.RoundToInt(i.X * 7f + i.Y * 13f);
            }

            internal Vector2 R(float dx, float dy) => _o + new Vector2(dx * _dir, dy);
            internal float Hash(int k) => LevelPixel.Hash(_seed, k) / 255f;

            internal void Line(Vector2 a, Vector2 b, float thick, int tone, float swayA = 0f, float swayB = 0f, float phase = 0f) =>
                _parts.Add(new Part
                {
                    Node = new FSprite("pixel") { anchorX = 0.5f, anchorY = 0f }, Kind = DecorView.Line, Tone = tone, Size = thick,
                    P = new[] { a, b }, Sway = swayA == 0f && swayB == 0f ? null : new[] { swayA, swayB }, Phase = phase,
                });

            internal void Circle(Vector2 c, float r, int tone, int kind = DecorView.Circle, float phase = 0f, float sway = 0f) =>
                _parts.Add(new Part { Node = new FSprite("Circle20"), Kind = kind, Tone = tone, Size = r, P = new[] { c }, Sway = sway == 0f ? null : new[] { sway }, Phase = phase });

            internal void Sprite(string element, Vector2 c, float scale, int tone, float sway = 0f, float phase = 0f) =>
                _parts.Add(new Part { Node = new FSprite(element), Kind = DecorView.Circle, Tone = tone, Size = scale * 10f, P = new[] { c }, Sway = sway == 0f ? null : new[] { sway }, Phase = phase });

            internal void Behind() => _parts[_parts.Count - 1].Behind = true;

            internal void Tint(Color c) => _parts[_parts.Count - 1].Fixed = c;

            internal void Strip(Vector2[] a, Vector2[] b, float[] swayA, float[] swayB, int tone, bool dirt, float phase = 0f)
            {
                int n = a.Length - 1;
                var tris = new TriangleMesh.Triangle[n * 2];
                for (int k = 0; k < n; k++)
                {
                    tris[k * 2] = new TriangleMesh.Triangle(k * 2, k * 2 + 1, k * 2 + 2);
                    tris[k * 2 + 1] = new TriangleMesh.Triangle(k * 2 + 1, k * 2 + 3, k * 2 + 2);
                }
                var p = new Part { Node = new TriangleMesh("Futile_White", tris, true), Kind = Mesh, Tone = tone, Phase = phase, P = new Vector2[(n + 1) * 2], Sway = new float[(n + 1) * 2], Shade = new float[(n + 1) * 2] };
                for (int k = 0; k <= n; k++)
                {
                    p.P[k * 2] = a[k]; p.P[k * 2 + 1] = b[k];
                    p.Sway[k * 2] = swayA?[k] ?? 0f; p.Sway[k * 2 + 1] = swayB?[k] ?? 0f;
                    float d = dirt ? Hash(k) * 0.5f : 0f;
                    p.Shade[k * 2] = d; p.Shade[k * 2 + 1] = dirt ? Mathf.Min(1f, d + Hash(k + 50) * 0.3f) : 0f;
                }
                _parts.Add(p);
            }

            internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int tone) => Strip(new[] { a, b }, new[] { d, c }, null, null, tone, false);
        }

        private static void Build(Builder b, DecorItem i, Room room)
        {
            float w = Mathf.Max(10f, i.W);
            switch (i.Kind)
            {
                case "post":
                {
                    if (i.Variant == 1)
                    {
                        Vector2[] stake = { b.R(0f, 0f), b.R(1f, 24f), b.R(1f, 48f), b.R(3f, 68f) };
                        for (int k = 0; k < 3; k++) b.Line(stake[k], stake[k + 1], 2.5f, Black);
                        b.Line(stake[3], b.R(6f, 72f), 2f, Black);
                        b.Circle(b.R(-5f, 1.5f), 2f, Black); b.Circle(b.R(4f, 1.5f), 2f, Black);
                        if (i.Lit) { b.Line(b.R(6f, 72f), b.R(6f, 66f), 1f, Black); b.Behind(); }
                        break;
                    }
                    Vector2[] pole = { b.R(0f, 0f), b.R(2f, 21f), b.R(-1f, 42f), b.R(1f, 60f) };
                    for (int k = 0; k < 3; k++) b.Line(pole[k], pole[k + 1], 3f, Black);
                    for (int k = 1; k <= 2; k++)
                    {
                        b.Line(pole[k] + new Vector2(-4f, -2f), pole[k] + new Vector2(4f, 2f), 1.5f, Edge);
                        b.Line(pole[k] + new Vector2(-4f, 2f), pole[k] + new Vector2(4f, -2f), 1.5f, Edge);
                    }
                    b.Line(pole[3], b.R(5f, 64f), 2.5f, Black);
                    b.Line(b.R(5f, 64f), b.R(10f, 63f), 2.5f, Black);
                    b.Line(b.R(10f, 63f), b.R(12f, 57f), 2.5f, Black);
                    b.Circle(b.R(-7f, 2f), 2.5f, Black); b.Circle(b.R(-3f, 1.5f), 2f, Black); b.Circle(b.R(4f, 2f), 2.5f, Black); b.Circle(b.R(8f, 1.5f), 1.5f, Black);
                    b.Line(b.R(-10f, 0.5f), b.R(-2f, 4f), 1.2f, Edge);
                    if (i.Lit) { b.Line(b.R(12f, 57f), b.R(12f, 51f), 1f, Black); b.Behind(); }
                    break;
                }
                case "banner":
                    b.Line(b.R(-9f, 0f), b.R(9f, 0f), 2.5f, Black);
                    Hanging(b, b.R(0f, -1f), i.Variant == 1 ? 22f : 12f, w, 6, Cloth, 1f, true);
                    break;
                case "curtain":
                {
                    b.Line(b.R(-2f, 0f), b.R(w + 2f, 0f), 2f, Black);
                    int n = Mathf.Max(2, Mathf.RoundToInt(w / 9f));
                    for (int k = 0; k < n; k++) Hanging(b, b.R((k + 0.5f) * w / n, -1f), 6f, 40f, 5, Cloth, 1f, false, k * 1.3f);
                    break;
                }
                case "rack":
                    b.Line(b.R(-w / 2f, 0f), b.R(-w / 2f, 40f), 3f, Black);
                    b.Line(b.R(w / 2f, 0f), b.R(w / 2f, 40f), 3f, Black);
                    b.Line(b.R(-w / 2f - 3f, 36f), b.R(w / 2f + 3f, 36f), 3f, Black);
                    b.Line(b.R(-w / 2f, 28f), b.R(-w / 2f + 8f, 36f), 1.5f, Edge);
                    b.Line(b.R(w / 2f, 28f), b.R(w / 2f - 8f, 36f), 1.5f, Edge);
                    b.Circle(b.R(-w / 2f, 0f), 2.5f, Black); b.Circle(b.R(w / 2f, 0f), 2.5f, Black);
                    break;
                case "hang":
                    if (i.Variant == 1) break;
                    Hook(b, Structures.Overhead(room, Mathf.RoundToInt(i.X), Mathf.RoundToInt(i.Y), 16));
                    if (i.Variant == 2) { b.Line(b.R(0f, 0f), b.R(-12f, 0f), 1.5f, Black); b.Behind(); }
                    break;
                case "ware":
                {
                    bool flat = i.Variant == 1;
                    if (!flat) Hook(b, 0f);
                    Ware ware = Shop.Of(i);
                    if (ware == null) break;
                    Vector2 at = b.R(0f, flat ? -8f : -11f);
                    if (ware.Stack != null && !Shop.Stocked(i) && Textures.Element(ware.Stack.Texture) is string icon)
                    {
                        Vector2 size = Textures.Size(ware.Stack.Texture);
                        b.Sprite(icon, at, Mathf.Min(TerraScale.Px, w / Mathf.Max(size.x, size.y)), Black);
                        b.Tint(Color.white);
                    }
                    if (Shop.Tag(ware) > 0) Tag(b, b.R(0f, flat ? -27f : 2f), Shop.Tag(ware), Shop.Flashing(room, ware));
                    break;
                }
                case "sign":
                {
                    b.Line(b.R(14f, -2f), b.R(-14f, 0f), 2.5f, Black);
                    b.Line(b.R(-9f, 0f), b.R(-9f, -5f), 1f, Black, 0f, 0.1f);
                    b.Line(b.R(7f, -1f), b.R(7f, -5f), 1f, Black, 0f, 0.1f);
                    b.Strip(new[] { b.R(-14f, -5f), b.R(-1f, -5f), b.R(12f, -5f) }, new[] { b.R(-14f, -29f), b.R(-1f, -36f), b.R(12f, -29f) }, new[] { 0.1f, 0.1f, 0.1f }, new[] { 0.5f, 0.6f, 0.5f }, Plate, false);
                    Vector2 at = b.R(-1f, -19f);
                    if (i.Variant == 1)
                    {
                        b.Circle(at, 7f, Black, sway: 0.3f);
                        b.Circle(at, 5.5f, Black, sway: 0.3f);
                        b.Tint(Coins.Color(10000));
                    }
                    else
                    {
                        b.Circle(at + new Vector2(0f, -2f), 6f, Black, sway: 0.3f);
                        b.Line(at + new Vector2(-2.5f, 3f), at + new Vector2(2.5f, 3f), 4f, Black, 0.3f, 0.3f);
                        b.Line(at + new Vector2(-4.5f, 7f), at + new Vector2(4.5f, 7f), 2f, Black, 0.3f, 0.3f);
                    }
                    break;
                }
                case "board":
                {
                    b.Line(b.R(-12f, 0f), b.R(0f, 6f), 1f, Black);
                    b.Line(b.R(12f, 0f), b.R(0f, 6f), 1f, Black);
                    b.Circle(b.R(0f, 6f), 1.5f, Black);
                    b.Quad(b.R(-15f, -20f), b.R(15f, -20f), b.R(15f, 0f), b.R(-15f, 0f), Black);
                    b.Tint(Frame);
                    b.Quad(b.R(-14f, -19f), b.R(14f, -19f), b.R(14f, -1f), b.R(-14f, -1f), Black);
                    b.Tint(Slate);
                    for (int k = Shop.Marks(room) - 1; k >= 0; k--)
                    {
                        Vector2 o = b.R(-13f + k / 5 % 4 * 7f, -9f - k / 20 * 9f);
                        float[] s = Strokes[k % 5];
                        b.Line(o + new Vector2(s[0], s[1]), o + new Vector2(s[2], s[3]), 1f, Plate);
                    }
                    break;
                }
                case "jar":
                    b.Quad(b.R(-4f, 0f), b.R(4f, 0f), b.R(5f, 6f), b.R(-5f, 6f), Black);
                    b.Quad(b.R(-5f, 6f), b.R(5f, 6f), b.R(3f, 9f), b.R(-3f, 9f), Black);
                    b.Line(b.R(-4f, 9.5f), b.R(4f, 9.5f), 1.5f, Edge);
                    for (int k = 0; k < 2; k++)
                    {
                        b.Circle(b.R(-1.5f + k * 3f, 10.5f - k * 0.5f), 1.3f, Black);
                        b.Tint(Coins.Color(10000));
                    }
                    break;
                case "furnace":
                    if (!CityDecor.Burning(room, i)) break;
                    for (int k = 0; k < 3; k++)
                    {
                        b.Circle(b.R(-2f + k * 2.5f, -2f + k % 2 * 2f), 3.5f - k * 0.5f, Warm, Flame, k * 0.7f);
                        b.Tint(Ember);
                    }
                    break;
                // w 大于 60 时盆身烘在关卡图里，只画火
                case "brazier":
                {
                    float z = Mathf.Max(1f, w / 60f);
                    if (z > 1f)
                    {
                        if (!CityDecor.Burning(room, i)) break;
                        for (int k = 0; k < 14; k++)
                        {
                            float u = k / 13f * 2f - 1f;
                            b.Circle(b.R(u * 38f, Structures.BowlHeight + 1f + b.Hash(k + 40) * 10f + (1f - Mathf.Abs(u)) * 20f), 5f + b.Hash(k + 60) * 4f, Warm, Flame, b.Hash(k + 80) * 6f);
                            b.Tint(Ember);
                        }
                        for (int k = 0; k < 9; k++)
                        {
                            float u = k / 8f * 2f - 1f;
                            b.Circle(b.R(u * 24f, Structures.BowlHeight + 4f + b.Hash(k + 100) * 10f + (1f - Mathf.Abs(u)) * 15f), 3.5f + b.Hash(k + 120) * 3f, Warm, Flame, b.Hash(k + 140) * 6f);
                        }
                        for (int k = 0; k < 9; k++) b.Circle(b.R((k - 4) * 8f, Structures.BowlHeight + 16f), 1.6f, Warm, Spark, k * 0.25f + b.Hash(k) * 0.7f);
                        break;
                    }
                    b.Quad(b.R(-12f, 16f), b.R(12f, 16f), b.R(7f, 8f), b.R(-7f, 8f), Black);
                    b.Line(b.R(-12f, 16f), b.R(12f, 16f), 1.5f, Edge);
                    b.Line(b.R(-6f, 8f), b.R(-11f, 0f), 2f, Black);
                    b.Line(b.R(6f, 8f), b.R(11f, 0f), 2f, Black);
                    b.Line(b.R(0f, 8f), b.R(1f, 0f), 2f, Black);
                    if (!CityDecor.Burning(room, i)) break;
                    for (int k = 0; k < 3; k++) b.Circle(b.R(-4f + k * 4f, 18f + k % 2 * 2f), 4f - k, Warm, Flame, k * 0.7f);
                    for (int k = 0; k < 4; k++) b.Circle(b.R(-3f + k * 2f, 20f), 1.2f, Warm, Spark, k * 0.25f + b.Hash(k) * 0.7f);
                    break;
                }
                case "smoke":
                    for (int k = 0; k < 6; k++)
                    {
                        b.Circle(b.R((k % 3 - 1) * 2f, 0f), 2.5f + k % 3, Dirt, Spark, k * 0.17f + b.Hash(k) * 0.1f);
                        b.Tint(new Color(0.5f, 0.46f, 0.43f));
                    }
                    break;
                case "bones":
                {
                    for (int k = 0; k < 5; k++)
                    {
                        Vector2 c = b.R(-12f + b.Hash(k + 20) * 24f, 1f + b.Hash(k + 30) * 6f);
                        Vector2 d = Custom.DegToVec(b.Hash(k) * 180f) * (5f + b.Hash(k + 10) * 3f);
                        b.Line(c - d, c + d, 2.2f, Bone);
                        b.Circle(c - d, 1.4f, Bone); b.Circle(c + d, 1.4f, Bone);
                    }
                    int skulls = b.Hash(40) > 0.5f ? 2 : 1;
                    for (int k = 0; k < skulls; k++)
                    {
                        Vector2 c = b.R(k == 0 ? 6f : -7f, 4.5f);
                        b.Circle(c, 4.5f, Bone);
                        b.Circle(c + new Vector2(-1.6f, 0.5f), 1.2f, Black); b.Circle(c + new Vector2(1.6f, 0.5f), 1.2f, Black);
                        b.Line(c + new Vector2(-3f, -3f), c + new Vector2(3f, -3f), 1f, Black);
                    }
                    break;
                }
                case "pearls":
                {
                    const int n = 10;
                    Vector2 last = b.R(0f, 0f);
                    for (int k = 1; k <= n; k++)
                    {
                        float u = (float)k / n;
                        Vector2 at = b.R(w * u, -w * 0.72f * u * (1f - u));
                        float sway = 0.3f * (1f - Mathf.Abs(2f * u - 1f));
                        b.Line(last, at, 1f, Black, 0.3f * (1f - Mathf.Abs(2f * (u - 1f / n) - 1f)), sway);
                        if (k < n) b.Circle(at, 2.4f, k % 2 == 0 ? Pale : Edge, sway: sway);
                        last = at;
                    }
                    break;
                }
            }
        }

        private static void Hook(Builder b, float up)
        {
            b.Line(b.R(0f, up), b.R(0f, -6f), 1.5f, Black);
            b.Behind();
            b.Circle(b.R(0f, -7f), 2f, Black);
            b.Behind();
        }

        private static void Tag(Builder b, Vector2 foot, long price, bool refused)
        {
            int n = (int)(price / (price >= 1000000 ? 1000000 : price >= 10000 ? 10000 : 100));
            Color coin = Coins.Color(price), shade = Color.Lerp(Color.black, coin, 0.5f);
            // 像素中心在整数坐标上，边落在半像素才不会漏画
            void Px(int x, int y, int w, int h, Color tint)
            {
                float mid = x + (w - 1) * 0.5f;
                b.Line(foot + new Vector2(mid, y - 0.5f), foot + new Vector2(mid, y + h - 0.5f), w, Black);
                b.Tint(tint);
            }
            void Pile(int x, int w, int count, int pitch)
            {
                Px(x, 2, w, count * pitch, coin);
                for (int k = 0; k < count; k++) Px(x, 2 + k * pitch, w, 1, shade);
            }
            Px(-9, 0, 18, 16, refused ? Refused : Frame);
            Px(-8, 1, 16, 14, Slate);
            if (n < 10)
            {
                Pile(n > 5 ? -7 : -3, 6, Mathf.Min(n, 5), 2);
                if (n > 5) Pile(1, 6, n - 5, 2);
                return;
            }
            Pile(-5, 10, n / 10, 3);
            Px(-3, 2, 1, n / 10 * 3, shade);
            Px(2, 2, 1, n / 10 * 3, shade);
        }

        private static void Hanging(Builder b, Vector2 top, float width, float length, int segments, int tone, float sway, bool taper = false, float phase = 0f)
        {
            var l = new Vector2[segments + 1]; var r = new Vector2[segments + 1]; var s = new float[segments + 1];
            for (int k = 0; k <= segments; k++)
            {
                float u = (float)k / segments, half = width / 2f * (taper && k == segments ? 0.3f : 1f);
                l[k] = top + new Vector2(-half, -length * u);
                r[k] = top + new Vector2(half, -length * u);
                s[k] = sway * u;
            }
            b.Strip(l, r, s, s, tone, true, phase);
        }
    }
}
