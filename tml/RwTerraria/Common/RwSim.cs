using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 雨世界生物画法的底座：雨世界坐标（像素、y 朝上、按刻更新）与泰拉坐标互换，泰拉一格当雨世界一格用。
    public static class RwSim
    {
        public const float Px = 0.625f, TicksPerFrame = 1f / 1.5f, HalfTile = 8f * Px;

        public static Vector2 ToRw(Vector2 t) => new(t.X * Px, -t.Y * Px);
        public static Vector2 ToTerra(Vector2 r) => new(r.X / Px, -r.Y / Px);

        // 角度从上方起顺时针，单位度
        public static Vector2 DegToVec(float deg) => new(MathF.Sin(MathHelper.ToRadians(deg)), MathF.Cos(MathHelper.ToRadians(deg)));
        public static float VecToDeg(Vector2 v) => MathHelper.ToDegrees(MathF.Atan2(v.X, v.Y));
        public static float Aim(Vector2 a, Vector2 b) => VecToDeg(b - a);
        public static Vector2 Dir(Vector2 a, Vector2 b) => a == b ? new Vector2(0f, 1f) : Vector2.Normalize(b - a);
        public static Vector2 Perp(Vector2 v) => v == Vector2.Zero ? Vector2.Zero : new Vector2(-v.Y, v.X) / v.Length();
        public static Vector2 Rotate(Vector2 v, float deg)
        {
            float a = -MathHelper.ToRadians(deg), c = MathF.Cos(a), s = MathF.Sin(a);
            return new Vector2(c * v.X - s * v.Y, s * v.X + c * v.Y);
        }
        public static Vector2 RNV() => DegToVec(Main.rand.NextFloat(360f));
        public static float InvLerp(float a, float b, float v) => a == b ? 0f : MathHelper.Clamp((v - a) / (b - a), 0f, 1f);
        public static float LerpMap(float v, float fa, float ta, float fb, float tb, float exp = 1f) => MathHelper.Lerp(fb, tb, MathF.Pow(InvLerp(fa, ta, v), exp));
        public static Vector2 Norm(Vector2 v) => v == Vector2.Zero ? Vector2.Zero : Vector2.Normalize(v);

        public static Vector2 Slerp(Vector2 a, Vector2 b, float t)
        {
            t = MathHelper.Clamp(t, 0f, 1f);
            float la = a.Length(), lb = b.Length();
            if (la < 1e-5f || lb < 1e-5f) return Vector2.Lerp(a, b, t);
            float ang = MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b));
            return (a / la).RotatedBy(ang * t) * MathHelper.Lerp(la, lb, t);
        }

        public static Vector2 Bezier(Vector2 a, Vector2 ca, Vector2 b, Vector2 cb, float f)
        {
            Vector2 m = Vector2.Lerp(ca, cb, f);
            ca = Vector2.Lerp(a, ca, f);
            cb = Vector2.Lerp(cb, b, f);
            return Vector2.Lerp(Vector2.Lerp(ca, m, f), Vector2.Lerp(m, cb, f), f);
        }

        public static Vector2 InverseKinematic(Vector2 va, Vector2 vc, float a, float b, float flip)
        {
            float d = Vector2.Distance(va, vc);
            float ang = MathF.Acos(MathHelper.Clamp((d * d + a * a - b * b) / (2f * d * a), 0.2f, 0.98f)) * flip * 180f / MathF.PI;
            return va + DegToVec(Aim(va, vc) + ang) * a;
        }

        public static Point Tile(Vector2 rw) => new((int)MathF.Floor(rw.X / Px / 16f), (int)MathF.Floor(-rw.Y / Px / 16f));
        public static Vector2 Middle(Point t) => ToRw(new Vector2(t.X * 16 + 8, t.Y * 16 + 8));
        public static bool Solid(Point t) => WorldGen.InWorld(t.X, t.Y, 1) && WorldGen.SolidTile(t.X, t.Y);
        public static bool Solid(Vector2 rw) => Solid(Tile(rw));
        public static bool Floor(Point t) => WorldGen.InWorld(t.X, t.Y, 1) && Main.tile[t.X, t.Y].HasUnactuatedTile && Main.tileSolidTop[Main.tile[t.X, t.Y].TileType];
        public static bool WallBehind(Point t) => WorldGen.InWorld(t.X, t.Y, 1) && !Solid(t) && Main.tile[t.X, t.Y].WallType != Terraria.ID.WallID.None;

        public static readonly Point[] EightAndZero = { new(-1, -1), new(0, -1), new(1, -1), new(-1, 0), new(0, 0), new(1, 0), new(-1, 1), new(0, 1), new(1, 1) };

        /// <summary>泰拉格子 y 朝下，上下邻格取反。</summary>
        public static void PushOut(ref Vector2 pos, ref Vector2 vel, Vector2 lastPos, float rad, float surfaceFric)
        {
            Point at = Tile(pos);
            foreach (Point d in EightAndZero)
            {
                Point t = new(at.X + d.X, at.Y + d.Y);
                if (!Solid(t)) continue;
                Vector2 m = Middle(t);
                float nx = 0f, ny = 0f;
                if (pos.Y >= m.Y - HalfTile && pos.Y <= m.Y + HalfTile)
                {
                    if (lastPos.X < m.X) { if (pos.X > m.X - HalfTile - rad && !Solid(new Point(t.X - 1, t.Y))) nx = m.X - HalfTile - rad; }
                    else if (pos.X < m.X + HalfTile + rad && !Solid(new Point(t.X + 1, t.Y))) nx = m.X + HalfTile + rad;
                }
                if (pos.X >= m.X - HalfTile && pos.X <= m.X + HalfTile)
                {
                    if (lastPos.Y < m.Y) { if (pos.Y > m.Y - HalfTile - rad && !Solid(new Point(t.X, t.Y + 1))) ny = m.Y - HalfTile - rad; }
                    else if (pos.Y < m.Y + HalfTile + rad && !Solid(new Point(t.X, t.Y - 1))) ny = m.Y + HalfTile + rad;
                }
                if (nx != 0f && MathF.Abs(pos.X - nx) < MathF.Abs(pos.Y - ny))
                {
                    vel.X = 0f;
                    pos.X = nx;
                    vel.Y *= surfaceFric;
                    continue;
                }
                if (ny != 0f)
                {
                    vel.Y = 0f;
                    pos.Y = ny;
                    vel.X *= surfaceFric;
                    continue;
                }
                Vector2 c = new(MathHelper.Clamp(pos.X, m.X - HalfTile, m.X + HalfTile), MathHelper.Clamp(pos.Y, m.Y - HalfTile, m.Y + HalfTile));
                float dist = Vector2.Distance(pos, c);
                if (dist < rad)
                {
                    Vector2 dir = Dir(pos, c);
                    vel *= surfaceFric;
                    pos -= (rad - dist) * dir;
                    vel -= (rad - dist) * dir;
                }
            }
        }

        /// <summary>碰到地形返回撞击速度。</summary>
        public static float Move(ref Vector2 pos, ref Vector2 vel, float rad, float gravity, float airFriction, float surfaceFric, bool throughFloors = true)
        {
            vel.Y -= gravity;
            vel *= airFriction;
            return Step(ref pos, ref vel, rad, surfaceFric, throughFloors);
        }

        public static float Step(ref Vector2 pos, ref Vector2 vel, float rad, float surfaceFric, bool throughFloors = true)
        {
            Vector2 size = new Vector2(System.Math.Max(2f, rad * 2f / Px));
            Vector2 tpos = ToTerra(pos) - size / 2f, tvel = new(vel.X / Px, -vel.Y / Px);
            Vector2 after = Collision.TileCollision(tpos, tvel, (int)size.X, (int)size.Y, throughFloors, throughFloors);
            float impact = 0f;
            if (after.X != tvel.X) { impact = MathF.Max(impact, MathF.Abs(vel.X)); vel.X = 0f; vel.Y *= surfaceFric; }
            if (after.Y != tvel.Y) { impact = MathF.Max(impact, MathF.Abs(vel.Y)); vel.Y = 0f; vel.X *= surfaceFric; }
            Vector2 before = pos;
            pos = ToRw(tpos + after + size / 2f);
            // 起步就陷在方块里时 TileCollision 挡不住
            PushOut(ref pos, ref vel, before, rad, surfaceFric);
            for (int i = 0; i < 4 && Solid(pos); i++)
            {
                pos.Y = Middle(Tile(pos)).Y + HalfTile * 2f;
                vel.Y = Math.Max(vel.Y, 0f);
            }
            return impact;
        }

        private static readonly Dictionary<string, Rectangle> Elements = new()
        {
            ["RainWorld_White"] = new(315, 376, 16, 16),
            ["pixel"] = new(323, 384, 1, 1),
            ["CentipedeSegment"] = new(348, 109, 18, 15),
            ["CentipedeLegA"] = new(328, 222, 4, 28),
            ["CentipedeLegB"] = new(178, 430, 4, 26),
            ["CentipedeBackShell"] = new(171, 458, 14, 11),
            ["CentipedeBellyShell"] = new(301, 436, 14, 11),
            ["CentipedeWing"] = new(13, 305, 8, 52),
            ["SpiderBody"] = new(325, 193, 11, 27),
            ["SpiderLeg0A"] = new(350, 436, 5, 19),
            ["SpiderLeg0B"] = new(196, 489, 7, 20),
            ["SpiderLeg1A"] = new(457, 138, 5, 26),
            ["SpiderLeg1B"] = new(328, 341, 5, 20),
            ["SpiderLeg2A"] = new(182, 489, 4, 21),
            ["SpiderLeg2B"] = new(322, 287, 4, 23),
            ["SpiderLeg3A"] = new(291, 363, 4, 26),
            ["SpiderLeg3B"] = new(383, 463, 4, 17),
        };

        public static readonly Color Black = new(0.02f, 0.02f, 0.02f);

        private static readonly List<VertexPositionColorTexture> Verts = new();
        private static BasicEffect _effect;
        private static Texture2D _atlas;

        private static Texture2D Atlas
        {
            get
            {
                if (_atlas != null) return _atlas;
                _atlas = new Texture2D(Main.graphics.GraphicsDevice, 464, 512);
                foreach ((string name, Rectangle r) in Elements)
                {
                    Texture2D e = RwMesh.Sprite(name);
                    var px = new Color[e.Width * e.Height];
                    e.GetData(px);
                    _atlas.SetData(0, new Rectangle(r.X, r.Y, e.Width, e.Height), px, 0, px.Length);
                }
                return _atlas;
            }
        }

        private static void Add(Vector2 rw, Color c, Vector2 uv) =>
            Verts.Add(new VertexPositionColorTexture(new Vector3(ToTerra(rw) - Main.screenPosition, 0f), c, uv));

        private static Vector2 Uv(Rectangle r, float x, float y) => new((r.X + x * r.Width) / 464f, (r.Y + y * r.Height) / 512f);

        public static void Quad(string element, Vector2 tl, Vector2 tr, Vector2 br, Vector2 bl, Color ctl, Color ctr, Color cbr, Color cbl)
        {
            Rectangle r = Elements[element];
            Add(tl, ctl, Uv(r, 0, 0)); Add(tr, ctr, Uv(r, 1, 0)); Add(br, cbr, Uv(r, 1, 1));
            Add(tl, ctl, Uv(r, 0, 0)); Add(br, cbr, Uv(r, 1, 1)); Add(bl, cbl, Uv(r, 0, 1));
        }

        /// <summary>旋转为顺时针度数；colors 依次为左上、右上、右下、左下。</summary>
        public static void Sprite(string element, Vector2 pos, float rotation, float scaleX, float scaleY, Color color, float anchorX = 0.5f, float anchorY = 0.5f, Color? bottom = null)
        {
            Rectangle r = Elements[element];
            float x0 = -anchorX * r.Width * scaleX, x1 = (1f - anchorX) * r.Width * scaleX, y0 = -anchorY * r.Height * scaleY, y1 = (1f - anchorY) * r.Height * scaleY;
            Vector2 C(float x, float y) => pos + Rotate(new Vector2(x, y), rotation);
            Color b = bottom ?? color;
            Quad(element, C(x0, y1), C(x1, y1), C(x1, y0), C(x0, y0), color, color, b, b);
        }

        public static void Mesh(IReadOnlyList<Vector2> v, IReadOnlyList<Color> c)
        {
            Vector2 uv = Uv(Elements["RainWorld_White"], 0.5f, 0.5f);
            for (int k = 0; k + 2 < v.Count; k++)
                for (int j = 0; j < 3; j++) Add(v[k + j], c[k + j], uv);
        }

        /// <summary>在弹幕 PreDraw 里调用。</summary>
        public static void Flush()
        {
            if (Verts.Count == 0) return;
            GraphicsDevice g = Main.graphics.GraphicsDevice;
            _effect ??= new BasicEffect(g) { VertexColorEnabled = true, TextureEnabled = true };
            _effect.Texture = Atlas;
            _effect.World = Matrix.Identity;
            _effect.View = Main.GameViewMatrix.TransformationMatrix;
            _effect.Projection = Matrix.CreateOrthographicOffCenter(0, Main.screenWidth, Main.screenHeight, 0, -1, 1);
            Main.spriteBatch.End();
            g.RasterizerState = RasterizerState.CullNone;
            g.BlendState = BlendState.AlphaBlend;
            g.SamplerStates[0] = SamplerState.PointClamp;
            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                g.DrawUserPrimitives(PrimitiveType.TriangleList, Verts.ToArray(), 0, Verts.Count / 3);
            }
            Verts.Clear();
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
        }

        /// <summary>0 亮、1 黑。</summary>
        public static float Darkness(Vector2 rw)
        {
            Vector3 l = Lighting.GetColor(ToTerra(rw).ToTileCoordinates()).ToVector3();
            return 1f - MathHelper.Clamp(MathF.Max(l.X, MathF.Max(l.Y, l.Z)), 0f, 1f);
        }

        /// <summary>每帧走 2/3 刻；Stacker 是画时两刻之间的插值。</summary>
        public struct Clock
        {
            public float Stacker;

            public int Advance()
            {
                Stacker += TicksPerFrame;
                int n = (int)Stacker;
                Stacker -= n;
                return n;
            }
        }
    }

    public class RwLimb
    {
        public Vector2 Pos, LastPos, Vel, HuntPos;
        public bool Dangle, Reached, PushOut = true, Generic;
        public float Rad, SurfaceFric, AirFriction, DefaultHuntSpeed, HuntSpeed, DefaultQuickness, Quickness;

        public RwLimb(Vector2 at, float rad, float surfaceFric, float airFriction, float huntSpeed = 0f, float quickness = 0f)
        {
            Rad = rad;
            SurfaceFric = surfaceFric;
            AirFriction = airFriction;
            DefaultHuntSpeed = HuntSpeed = huntSpeed;
            DefaultQuickness = Quickness = quickness;
            Reset(at);
            HuntPos = Pos;
        }

        public void Reset(Vector2 at)
        {
            Pos = LastPos = at + RwSim.RNV();
            Vel = Vector2.Zero;
        }

        public void Update(Vector2 connection)
        {
            LastPos = Pos;
            if (!Generic)
            {
                if (!Dangle)
                {
                    if (Vector2.Distance(HuntPos, Pos) < HuntSpeed) { Vel = HuntPos - Pos; Reached = true; }
                    else { Vel = Vector2.Lerp(Vel, RwSim.Dir(Pos, HuntPos) * HuntSpeed, Quickness); Reached = false; }
                }
                else Reached = false;
                Quickness = DefaultQuickness;
                HuntSpeed = DefaultHuntSpeed;
            }
            Pos += Vel;
            Vel *= AirFriction;
            if (PushOut) RwSim.PushOut(ref Pos, ref Vel, LastPos, Rad, SurfaceFric);
        }

        public void ConnectToPoint(Vector2 pnt, float connectionRad, bool push, float elastic, Vector2 hostVel, float adaptVel, float exaggerateVel)
        {
            if (elastic > 0f) Vel += RwSim.Dir(Pos, pnt) * (Vector2.Distance(Pos, pnt) * elastic);
            Vel += hostVel * exaggerateVel;
            if (push || Vector2.Distance(Pos, pnt) >= connectionRad)
            {
                Vector2 d = RwSim.Dir(Pos, pnt) * (connectionRad - Vector2.Distance(Pos, pnt));
                Pos -= d;
                Vel -= d;
            }
            Vel -= hostVel;
            Vel *= 1f - adaptVel;
            Vel += hostVel;
        }

        public void FindGrip(Vector2 attached, Vector2 searchFrom, float maxRad, Vector2 goal, bool behindWalls)
        {
            if (Vector2.Distance(attached, searchFrom) >= maxRad) searchFrom = attached + RwSim.Dir(attached, searchFrom) * (maxRad - 1f);
            if (Vector2.Distance(attached, goal) >= maxRad) goal = attached + RwSim.Dir(attached, goal) * maxRad;
            Point at = RwSim.Tile(searchFrom);
            Vector2 best = new(-100000f, -100000f);
            const float H = RwSim.HalfTile;
            void Try(Vector2 c)
            {
                if (Vector2.DistanceSquared(goal, c) < Vector2.DistanceSquared(goal, best) && Vector2.Distance(attached, c) < maxRad) best = c;
            }
            // 泰拉格子只有雨世界一半大，所以找 7×7 格
            // 泰拉方块画在肢体前面，所以只抓实心格外露的面
            for (int dx = -3; dx <= 3; dx++)
                for (int dy = -3; dy <= 3; dy++)
                {
                    Point t = new(at.X + dx, at.Y + dy);
                    Vector2 m = RwSim.Middle(t);
                    Vector2 c = new(MathHelper.Clamp(goal.X, m.X - H, m.X + H), MathHelper.Clamp(goal.Y, m.Y - H, m.Y + H));
                    if (RwSim.Solid(t))
                    {
                        if (!RwSim.Solid(new Point(t.X - 1, t.Y))) Try(new Vector2(m.X - H, c.Y));
                        if (!RwSim.Solid(new Point(t.X + 1, t.Y))) Try(new Vector2(m.X + H, c.Y));
                        if (!RwSim.Solid(new Point(t.X, t.Y - 1))) Try(new Vector2(c.X, m.Y + H));
                        if (!RwSim.Solid(new Point(t.X, t.Y + 1))) Try(new Vector2(c.X, m.Y - H));
                    }
                    else if (RwSim.Floor(t)) Try(new Vector2(c.X, m.Y + H));
                    else if (behindWalls && RwSim.WallBehind(t) && best.X == -100000f) Try(c);
                }
            if (best.X == -100000f) return;
            Dangle = false;
            HuntPos = best;
        }
    }
}
