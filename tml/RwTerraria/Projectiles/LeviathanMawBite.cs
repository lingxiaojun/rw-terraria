using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Common;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 渊口：从地形面召出利维坦巨口咬合。ai0 为伸出方向（泰拉角度），ai1 为伸出长度；几何在雨世界坐标里算。
    public class LeviathanMawBite : ModProjectile
    {
        private const float Px = 0.625f, Reach = 320f / Px, MaxTilt = 60f;
        private const int Emerge = 10, Snap = 22, Hold = 32, Gone = 50, Segs = 10, Eyes = 40;
        private static readonly Color Black = new(6, 5, 8), PaletteB = new(12, 8, 14);
        private static Color[] _noise;
        private static Texture2D _jagged;

        private readonly List<int> _prey = new();
        private readonly Vector2[] _eyes = new Vector2[Eyes];
        private readonly float[,] _eyeScales = new float[Eyes, 3];
        private Vector3 _hslA, _hslB;
        private Texture2D _body;
        private float _pattern;
        private int _t, _frames;
        private float _charge, _lastCharge, _ext, _lastExt;

        public override string Texture => "Terraria/Images/MagicPixel";

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 16;
            Projectile.friendly = false;
            Projectile.DamageType = DamageClass.Magic;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = (int)(Gone * 1.5f) + 4;
        }

        public override void Unload()
        {
            _noise = null;
            _jagged = null;
        }

        public static bool Spot(Vector2 mouse, out Vector2 surface, out Vector2 normal)
        {
            surface = normal = default;
            Point m = mouse.ToTileCoordinates();
            if (Solid(m.X, m.Y) || Wet(m.X, m.Y)) return false;
            int r = (int)Math.Ceiling(Reach / 16f);
            float best = Reach * Reach;
            for (int x = m.X - r; x <= m.X + r; x++)
                for (int y = m.Y - r; y <= m.Y + r; y++)
                {
                    if (!Solid(x, y)) continue;
                    foreach (Point d in new[] { new Point(1, 0), new Point(-1, 0), new Point(0, 1), new Point(0, -1) })
                    {
                        if (Solid(x + d.X, y + d.Y) || Wet(x + d.X, y + d.Y)) continue;
                        Vector2 n = d.ToVector2(), face = new Vector2(x * 16f + 8f, y * 16f + 8f) + n * 8f;
                        float dist = Vector2.DistanceSquared(face, mouse);
                        if (dist >= best || !Collision.CanHitLine(face + n * 3f, 1, 1, mouse, 1, 1)) continue;
                        best = dist;
                        surface = face;
                        normal = n;
                    }
                }
            return best < Reach * Reach;
        }

        private static bool Solid(int x, int y) => WorldGen.InWorld(x, y, 1) && WorldGen.SolidTile(x, y);

        private static bool Wet(int x, int y) => WorldGen.InWorld(x, y, 1) && Main.tile[x, y].LiquidAmount > 0;

        public static void Summon(Player p, Vector2 mouse, int damage)
        {
            if (!Spot(mouse, out Vector2 surface, out Vector2 normal)) return;
            Vector2 m = R(mouse), s = R(surface), n = new(normal.X, -normal.Y), dir = m - s;
            if (dir.Length() < 10f) dir = n;
            else
            {
                float a = MathHelper.WrapAngle(dir.ToRotation() - n.ToRotation());
                dir = n.RotatedBy(MathHelper.Clamp(a, -MathHelper.ToRadians(MaxTilt), MathHelper.ToRadians(MaxTilt)));
            }
            float reach = Math.Max(30f, Vector2.Dot(m - s, dir) - 70f);
            Projectile.NewProjectile(p.GetSource_ItemUse(p.HeldItem), surface, Vector2.Zero, ModContent.ProjectileType<LeviathanMawBite>(), damage, 0f, p.whoAmI, (float)Math.Atan2(dir.Y, dir.X), reach);
        }

        private static Vector2 R(Vector2 terra) => new(terra.X * Px, -terra.Y * Px);
        private static Vector2 T(Vector2 rw) => new(rw.X / Px, -rw.Y / Px);

        private static Vector2 DegToVec(float deg) => new((float)Math.Sin(MathHelper.ToRadians(deg)), (float)Math.Cos(MathHelper.ToRadians(deg)));
        private static float VecToDeg(Vector2 v) => MathHelper.ToDegrees((float)Math.Atan2(v.X, v.Y));
        private static float Aim(Vector2 a, Vector2 b) => VecToDeg(b - a);
        private static Vector2 Perp(Vector2 v) => Vector2.Normalize(new Vector2(-v.Y, v.X));
        private static float InvLerp(float a, float b, float v) => Utils.GetLerpValue(a, b, v, true);
        private static float LerpMap(float v, float a, float b, float x, float y) => MathHelper.Lerp(x, y, InvLerp(a, b, v));

        private static float SCurve(float x, float k)
        {
            x = x * 2f - 1f;
            if (x < 0f)
            {
                x = Math.Abs(1f + x);
                return k * x / (k - x + 1f) * 0.5f;
            }
            k = -1f - k;
            return 0.5f + k * x / (k - x + 1f) * 0.5f;
        }

        private static Vector2 InverseKinematic(Vector2 va, Vector2 vc, float a, float b, float flip)
        {
            float d = Vector2.Distance(va, vc);
            float ang = MathHelper.ToDegrees((float)Math.Acos(MathHelper.Clamp((d * d + a * a - b * b) / (2f * d * a), 0.2f, 0.98f))) * flip;
            return va + DegToVec(Aim(va, vc) + ang) * a;
        }

        private static float WrappedRandomVariation(float baseValue, float maxDeviation, float k)
        {
            float dev = SCurve(Main.rand.NextFloat() * 0.5f, k) * 2f * (Main.rand.NextBool() ? 1f : -1f);
            float v = baseValue + dev * maxDeviation + 1f;
            return v - (float)Math.Floor(v);
        }

        private static Color Hsl(Vector3 h) => Main.hslToRgb(h.X - (float)Math.Floor(h.X), MathHelper.Clamp(h.Y, 0f, 1f), MathHelper.Clamp(h.Z, 0f, 1f));

        private Vector2 Base => R(Projectile.Center);
        private Vector2 Dir => Projectile.ai[0].ToRotationVector2();
        private Vector2 Head(float ext) => Base + Dir * (Projectile.ai[1] * ext);

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source) => Init();

        private void Init()
        {
            float hue = WrappedRandomVariation(0.65f, 0.2f, 0.8f);
            _hslA = new Vector3(hue, MathHelper.Lerp(0.5f, 0.95f, Main.rand.NextFloat()), MathHelper.Lerp(0.12f, 0.18f, Main.rand.NextFloat()));
            _hslB = new Vector3(hue + (Main.rand.NextBool() ? -0.15f : 0.15f), 1f, 0.2f);
            for (int n = 0; n < Eyes; n++)
            {
                _eyes[n] = Main.rand.NextVector2Unit() * (float)Math.Pow(Main.rand.NextFloat(), 0.6);
                if (_eyes[n].Y > 0.7f) _eyes[n].Y = MathHelper.Lerp(_eyes[n].Y, 0.7f, 0.3f);
                float y = _eyes[n].Y;
                _eyeScales[n, 0] = MathHelper.Lerp(0.5f, 1.5f, (float)Math.Pow(Main.rand.NextFloat(), LerpMap(y, -1f, 0.7f, 1.5f, 0.2f)));
                _eyeScales[n, 1] = MathHelper.Lerp(0.1f, _eyeScales[n, 0] * 0.9f, (float)Math.Pow(Main.rand.NextFloat(), LerpMap(y, -1f, 0.7f, 2f, 0.1f)));
                _eyeScales[n, 2] = (float)Math.Pow(Main.rand.NextFloat(), LerpMap(y, -1f, 0.7f, 2f, 0.1f));
            }
            _pattern = Main.rand.NextFloat();
        }

        public override void AI()
        {
            if (_t == 0 && _frames == 0 && Projectile.owner != Main.myPlayer) Init();
            _frames++;
            while (_t < (int)(_frames / 1.5f)) Tick();
        }

        private void Tick()
        {
            _t++;
            _lastCharge = _charge;
            _lastExt = _ext;
            _ext = _t <= Emerge ? SCurve(_t / (float)Emerge, 0.6f) : _t <= Hold ? 1f : 1f - SCurve(InvLerp(Hold, Gone, _t), 0.6f);
            _charge = _t < Snap ? MathHelper.Lerp(0f, 0.35f, _t / (float)Snap) : MathHelper.Lerp(0.36f, 1f, InvLerp(Snap, Gone, _t));
            if (_t == 1)
            {
                RwSound.Play("Leviathan_Deploy_Jaws", Projectile.Center);
                RwSound.Play("Leviathan_Heavy_Terrain_Impact", Projectile.Center, 0.7f);
                Burst(18);
                RwFx.ShockWave(Projectile.Center, 260f, 0.05f, 14);
            }
            if (_t == Emerge) RwSound.Play("Leviathan_Jaws_Armed", T(Head(1f)));
            if (_t == Snap) Bite();
            if (_t == Hold) Burst(10);
            Vector2 mouth = T(Head(_ext) + Dir * 30f);
            foreach (int i in _prey)
            {
                NPC n = Main.npc[i];
                if (!n.active) continue;
                n.Center = Vector2.Lerp(n.Center, mouth, 0.5f);
                n.velocity = Vector2.Zero;
                if (Authority) n.netUpdate = true;
            }
            if (_t < Gone) return;
            foreach (int i in _prey)
            {
                NPC n = Main.npc[i];
                n.GetGlobalNPC<SwallowedNPC>().Swallowed = false;
                if (n.active && Authority) Vanish(n.realLife >= 0 ? Main.npc[n.realLife] : n);
            }
            Projectile.Kill();
        }

        private void Burst(int n)
        {
            Vector2 d = T(Dir) * Px;
            for (int i = 0; i < n; i++)
                Dust.NewDustPerfect(Projectile.Center, DustID.Stone, d.RotatedBy(MathHelper.ToRadians(Main.rand.NextFloat(-70f, 70f))) * Main.rand.NextFloat(2f, 7f), 0, default, Main.rand.NextFloat(1f, 1.6f));
        }

        private void Bite()
        {
            Vector2 head = Head(1f);
            RwSound.Play("Leviathan_Bite", T(head));
            RwFx.ScreenMovement(T(head), 1.3f);
            int damage = Projectile.damage;
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n.friendly || n.dontTakeDamage || !InMouth(n, head)) continue;
                bool boss = n.boss || n.realLife >= 0 && Main.npc[n.realLife].boss;
                if (Authority) n.PlayerInteraction(Projectile.owner);
                if (!boss && n.life <= damage)
                {
                    n.GetGlobalNPC<SwallowedNPC>().Swallowed = true;
                    _prey.Add(n.whoAmI);
                    RwSound.Play("Leviathan_Crush_NPC", T(head));
                    continue;
                }
                if (!Authority) continue;
                // 直接给定结算伤害即无视防御
                var hit = new NPC.HitInfo { Damage = damage, HitDirection = n.Center.X >= T(head).X ? 1 : -1, DamageType = DamageClass.Magic };
                n.StrikeNPC(hit);
                if (Main.netMode == NetmodeID.Server) NetMessage.SendStrikeNPC(n, hit);
            }
        }

        private static bool Authority => Main.netMode != NetmodeID.MultiplayerClient;

        private static void Vanish(NPC n)
        {
            n.life = 0;
            n.DeathSound = null;
            n.checkDead();
            if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.SyncNPC, number: n.whoAmI);
        }

        private bool InMouth(NPC n, Vector2 head)
        {
            Vector2 d = R(n.Center) - head, side = Perp(Dir);
            float rad = Math.Min(n.width, n.height) * 0.5f * Px, along = Vector2.Dot(d, Dir);
            return along > -40f - rad && along < 150f + rad && Math.Abs(Vector2.Dot(d, side)) < 70f + rad;
        }

        private static float ChunkRad(int i)
        {
            float f = i / 19f;
            return MathHelper.Lerp(10f, 60f, (1f - f) * 0.5f + (float)Math.Sin(Math.Pow(f, 0.5) * Math.PI) * 0.5f);
        }

        private static float MeshRad(int j) => (ChunkRad(j - 2 < 0 ? 0 : j - 2) + ChunkRad(j) + ChunkRad(j + 2)) / 3f + LerpMap(Math.Abs(j - 16), 1f, 6f, 20f, 5f) * InvLerp(20f, 2f, j);

        private Vector2 Seg(int j, Vector2 head)
        {
            float back = 0f;
            for (int i = 0; i < j; i++) back += Math.Max(ChunkRad(i), ChunkRad(i + 1));
            return Vector2.Dot(head - Base, Dir) - back > 0f ? head - Dir * back : Base + Perp(Dir) * Vector2.Dot(head - Base, Perp(Dir));
        }

        private static float Noise(float u, float v)
        {
            if (_noise == null)
            {
                Texture2D t = RwMesh.Sprite("noise");
                _noise = new Color[t.Width * t.Height];
                t.GetData(_noise);
            }
            const int n = 64;
            u = u * n - 0.5f;
            v = v * n - 0.5f;
            int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
            float fx = u - x0, fy = v - y0;
            float S(int x, int y) => _noise[((y % n + n) % n) * n + (x % n + n) % n].R / 255f;
            // Unity 贴图 v 从下往上
            float a = MathHelper.Lerp(S(x0, n - 1 - y0), S(x0 + 1, n - 1 - y0), fx), b = MathHelper.Lerp(S(x0, n - 2 - y0), S(x0 + 1, n - 2 - y0), fx);
            return MathHelper.Lerp(a, b, fy);
        }

        private static Texture2D Jagged
        {
            get
            {
                if (_jagged != null) return _jagged;
                const int n = 64;
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n, v = 1f - (y + 0.5f) / n;
                        float f = 1f - Math.Min(Vector2.Distance(new Vector2(u, v), new Vector2(0.5f)) * 2f, 1f);
                        f -= (float)Math.Pow(Noise(u, v), f * MathHelper.Lerp(10f, 200f, 0.35f));
                        px[y * n + x] = f > 0f ? Color.White : Color.Transparent;
                    }
                _jagged = new Texture2D(Main.graphics.GraphicsDevice, n, n);
                _jagged.SetData(px);
                return _jagged;
            }
        }

        private Texture2D BakeBody(float pattern)
        {
            const int w = 64, h = 512;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h, edge = Math.Abs(u - 0.5f) * 2f;
                    float n = Noise(MathHelper.Lerp(u * MathHelper.Lerp(3f, 1f, v), 0.5f, (float)Math.Pow(v, 0.15)), (v + pattern) * 30f);
                    n = 0.5f - (float)Math.Sin(n * 3.14f * 6f) * 0.5f;
                    n = (float)Math.Pow(n, 4) - (float)Math.Pow(edge, 5);
                    n = MathHelper.Lerp(n, 1f - edge, (float)Math.Pow(v, 0.75));
                    if (v > 0.3f) n -= (v - 0.3f) * 5f;
                    Color c;
                    if (n > 0.7f) c = Color.Lerp(Hsl(_hslA), Hsl(_hslB), InvLerp(0f, 40f, v * (2 * Segs - 1) * 2f));
                    else
                    {
                        float jagg = Noise(v * 20f + pattern * (u < 0.5f ? -1f : 1f) * 0.2f, (v * MathHelper.Lerp(3f, 1f, (float)Math.Sqrt(v)) + pattern) * 30f) * Math.Min(v + 0.1f, 1f);
                        jagg -= 1f - edge;
                        c = jagg > 0f ? Color.Transparent : Color.Lerp(Black, Color.Lerp(Black, PaletteB, v * v), MathHelper.Clamp((v - 0.015f) * 60f, 0f, 1f));
                    }
                    px[y * w + x] = c;
                }
            var t = new Texture2D(Main.graphics.GraphicsDevice, w, h);
            t.SetData(px);
            return t;
        }

        public override void OnKill(int timeLeft)
        {
            Texture2D body = _body;
            if (body != null) Main.QueueMainThreadAction(body.Dispose);
        }

        private static void Sprite(Texture2D t, Vector2 rw, float deg, Vector2 anchor, Vector2 scale, Color c) =>
            Main.EntitySpriteDraw(t, T(rw) - Main.screenPosition, null, c, MathHelper.ToRadians(deg), new Vector2(anchor.X * t.Width, (1f - anchor.Y) * t.Height), scale / Px, SpriteEffects.None);

        public override bool PreDraw(ref Color lightColor)
        {
            if (_t == 0) return false;
            float stacker = _frames / 1.5f - _t + 1f;
            float ext = MathHelper.Lerp(_lastExt, _ext, stacker), charge = MathHelper.Lerp(_lastCharge, _charge, stacker);
            Vector2 head = Head(ext), dir = Dir, side = Perp(dir);
            Color jawB = Color.Lerp(Black, Color.White, 0.07f);
            Texture2D px = RwMesh.Pixel, circle = RwMesh.Sprite("Circle20");

            float open = Math.Min(InvLerp(0f, 0.3f, charge), InvLerp(1f, 0.7f, charge));
            float t = charge > 0.35f ? InvLerp(1f, 0.65f, charge) : 0f;
            float push = open * InvLerp(0.7f, 0.4f, charge);
            var jaws = new (Vector2 at, float rot)[2];
            var arms = new List<(Vector2 elbow, Vector2 root, Vector2 tip)>();
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1f : 1f;
                Vector2 jaw = head + dir * (60f * push) + side * (s * (MathHelper.Lerp(30f, 12.5f, t) + 10f * (float)Math.Sin(open * open * Math.PI)));
                float rot = VecToDeg(dir) + (float)Math.Sin(open * Math.PI) * (charge < 0.35f ? -20f : -10f) * s;
                jaws[k] = (jaw, rot);
                for (int m = 0; m < 2; m++)
                {
                    float spread = charge >= 0.35f
                        ? (m == 0 ? 43f * Math.Abs((float)Math.Cos(InvLerp(1f, 0.4f, charge) * Math.PI)) : 30f * InvLerp(1f, 0.4f, charge))
                        : (m == 0 ? MathHelper.Lerp(15f, 43f, InvLerp(0.35f, 0.15f, charge)) : 30f * (float)Math.Pow(InvLerp(0f, 0.5f, open), 0.2));
                    Vector2 root = head + side * (s * spread) - dir * (m == 0 ? 22f : 30f);
                    Vector2 tip = jaw + DegToVec(rot) * (m == 0 ? -12f : 10f) + Perp(DegToVec(rot)) * (15f * s);
                    arms.Add((InverseKinematic(root, tip, 55f, 45f, -s), root, tip));
                }
            }
            for (int layer = 0; layer < 2; layer++)
                for (int k = 0; k < 2; k++)
                    Sprite(RwMesh.Sprite(layer == 0 ? (k == 0 ? "EelJaw2A" : "EelJaw1A") : (k == 0 ? "EelJaw2B" : "EelJaw1B")), jaws[k].at, jaws[k].rot, new Vector2(k == 1 ? 0.25f : 0.75f, 0.5f), Vector2.One, layer == 0 ? Black : jawB);
            foreach (var (elbow, root, tip) in arms)
            {
                Sprite(px, elbow, Aim(elbow, root), new Vector2(0.5f, 0f), new Vector2(5f, 55f), Black);
                Sprite(circle, elbow, 0f, new Vector2(0.5f), new Vector2(0.5f), Black);
                Sprite(px, tip, Aim(tip, elbow), new Vector2(0.5f, 0f), new Vector2(5f, 55f), Black);
                Sprite(circle, tip, 0f, new Vector2(0.5f), new Vector2(0.5f), Black);
            }

            Texture2D jagged = Jagged;
            for (int j = 0; j < Segs; j++)
            {
                Vector2 at = Seg(j, head);
                if (Vector2.Dot(at - Base, dir) > 0f) Sprite(jagged, at, 0f, new Vector2(0.5f), Vector2.One * (ChunkRad(j) * 1.06f / 8f * 16f / jagged.Width), Black);
            }
            _body ??= BakeBody(_pattern);
            {
                var verts = new Microsoft.Xna.Framework.Graphics.VertexPositionColorTexture[Segs * 4];
                Vector2 prev = Seg(0, head);
                float prevRad = MeshRad(0), dv = 1f / (Segs * 2 - 1);
                for (int j = 0; j < Segs; j++)
                {
                    Vector2 at = Seg(j, head);
                    Vector2 n = (at - prev).LengthSquared() > 0.01f ? Vector2.Normalize(at - prev) : -dir, perp = Perp(n);
                    float rad = MeshRad(j), stretch = Vector2.Distance(at, prev) / 5f;
                    Vector2[] p = { prev - perp * ((prevRad + rad) * 0.5f) + n * stretch, prev + perp * ((prevRad + rad) * 0.5f) + n * stretch, at - perp * rad - n * stretch, at + perp * rad - n * stretch };
                    for (int q = 0; q < 4; q++)
                    {
                        int k = j * 4 + q;
                        verts[k] = RwMesh.V(T(p[q]), Color.White, k % 2, k / 2 * dv);
                    }
                    prev = at;
                    prevRad = rad;
                }
                var tris = new Microsoft.Xna.Framework.Graphics.VertexPositionColorTexture[(verts.Length - 2) * 3];
                for (int k = 0; k < verts.Length - 2; k++)
                    for (int q = 0; q < 3; q++) tris[k * 3 + q] = verts[k + q];
                RwMesh.Draw(tris, tris.Length, _body);
            }

            for (int part = 0; part < 2; part++)
                for (int n = 0; n < Eyes; n++)
                {
                    Vector2 e = _eyes[n];
                    Vector2 at = head + RotateAroundOrigo(new Vector2(e.X, e.Y * (e.Y > 0f ? LerpMap(Math.Abs(e.X) * open, 0f, 1f, 1f, 1.5f) : 1f)), VecToDeg(dir)) * 45f;
                    float rot = Aim(head, at + dir * MathHelper.Lerp(40f, 80f, open));
                    if (part == 0) Sprite(RwMesh.Sprite("Cicada8head"), at, rot, new Vector2(0.5f, 0.7f), Vector2.One * _eyeScales[n, 0], Black);
                    else Sprite(RwMesh.Sprite("Cicada0shield"), at, rot, new Vector2(0.5f, 0.4f), Vector2.One * _eyeScales[n, 1], Color.Lerp(Hsl(_hslA), Hsl(_hslB), _eyeScales[n, 2]));
                }

            float hole = (ChunkRad(3) * 2f + 30f) / 20f * Math.Min(1f, _t / 4f) * InvLerp(Gone, Gone - 6, _t);
            Sprite(circle, Base, VecToDeg(dir), new Vector2(0.5f), new Vector2(hole, 0.9f), Black);
            return false;
        }

        private static Vector2 RotateAroundOrigo(Vector2 v, float deg)
        {
            float a = -MathHelper.ToRadians(deg), c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            return new Vector2(c * v.X - s * v.Y, s * v.X + c * v.Y);
        }
    }

    public class SwallowedNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;
        public bool Swallowed;

        public override bool PreAI(NPC npc) => !Swallowed;
        public override bool CanHitPlayer(NPC npc, Player target, ref int cooldownSlot) => !Swallowed;
        public override bool? CanBeHitByProjectile(NPC npc, Projectile projectile) => Swallowed ? false : null;
        public override bool? CanBeHitByItem(NPC npc, Player player, Item item) => Swallowed ? false : null;
    }
}
