using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 绳钩数值（共用 content 的 hooks.json）与地形判定。
    internal readonly record struct RopeSpec(float Reach, float Retract, int MaxLatched)
    {
        internal static RopeSpec Of(int proj) =>
            proj == ModContent.ProjectileType<BlueRotHookProj>() ? new(460f, 15f, 2)
            : proj == ModContent.ProjectileType<YellowRotHookProj>() ? new(340f, 15f, 1)
            : new(800f, 20f, 1);

        internal static void RetractOne(Projectile p)
        {
            if (p.ModProjectile is KingTuskHookProj k) k.StartRetract();
            else p.ai[0] = 1f;
        }

        internal static bool Solid(int i, int j)
        {
            if (!WorldGen.InWorld(i, j)) return true;
            Tile t = Main.tile[i, j];
            return t.HasUnactuatedTile && Main.tileSolid[t.TileType] && !Main.tileSolidTop[t.TileType];
        }

        internal static bool Platform(int i, int j)
        {
            if (!WorldGen.InWorld(i, j)) return false;
            Tile t = Main.tile[i, j];
            return t.HasUnactuatedTile && Main.tileSolidTop[t.TileType];
        }

        internal static bool CanLatch(int i, int j) => Solid(i, j) || Platform(i, j);

        internal static bool CanLatch(Vector2 at) => CanLatch(Cell(at.X), Cell(at.Y));

        internal static int Cell(float v) => (int)System.Math.Floor(v / 16f);
    }

    public abstract class RotHookProj(bool blue) : ModProjectile
    {
        internal RotRope Rope;
        private System.Collections.Generic.HashSet<Point> _noLatch;

        public override string Texture => "Terraria/Images/Projectile_13";

        private Player Owner => Main.player[Projectile.owner];

        internal bool Latched => Projectile.active && Projectile.ai[0] == 2f && Rope != null;

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 10;
            Projectile.aiStyle = ProjAIStyleID.Hook;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 36000;
        }

        public override bool? CanUseGrapple(Player player) => true;

        public override bool PreAI()
        {
            Rope ??= new RotRope(Projectile.identity, RopeSpec.Of(Type).Reach);
            _noLatch ??= NoLatch();
            Vector2 owner = Owner.Center, d = owner - Projectile.Center;
            float dist = d.Length();
            Projectile.rotation = (float)System.Math.Atan2(d.Y, d.X) - 1.57f;
            if (dist > 2500f || Owner.dead || !Owner.active || OtherHook()) { Projectile.Kill(); return false; }
            RopeSpec spec = RopeSpec.Of(Type);
            if (Projectile.ai[0] == 0f)
            {
                if (dist > spec.Reach) Projectile.ai[0] = 1f;
                TryLatch(spec);
            }
            else if (Projectile.ai[0] == 1f)
            {
                if (dist < 24f) { Projectile.Kill(); return false; }
                Projectile.velocity = d * (spec.Retract / dist);
            }
            else if (!RopeSpec.CanLatch(Projectile.Center)) Projectile.ai[0] = 1f;
            if (Projectile.ai[0] != 2f) Rope.Straight(Projectile.Center, owner);
            return false;
        }

        // 发射别的钩会收掉菌体钩
        private bool OtherHook()
        {
            foreach (Projectile h in Main.ActiveProjectiles)
                if (h.owner == Projectile.owner && h.aiStyle == ProjAIStyleID.Hook && h.ModProjectile is not RotHookProj && h.ModProjectile is not KingTuskHookProj) return true;
            return false;
        }

        private void TryLatch(RopeSpec spec)
        {
            Vector2 a = Projectile.Center - new Vector2(5f, 5f);
            int i0 = RopeSpec.Cell(a.X - 16f), i1 = RopeSpec.Cell(a.X + 42f), j0 = RopeSpec.Cell(a.Y - 16f), j1 = RopeSpec.Cell(a.Y + 42f);
            for (int i = i0; i < i1; i++)
                for (int j = j0; j < j1; j++)
                {
                    float tx = i * 16f, ty = j * 16f;
                    if (!(a.X + 10f > tx && a.X < tx + 16f && a.Y + 10f > ty && a.Y < ty + 16f) || !RopeSpec.CanLatch(i, j) || _noLatch.Contains(new Point(i, j))) continue;
                    Latch(spec, i, j);
                    return;
                }
        }

        private System.Collections.Generic.HashSet<Point> NoLatch()
        {
            var set = new System.Collections.Generic.HashSet<Point>();
            void Block(int i, int j) { if (RopeSpec.Platform(i, j)) set.Add(new Point(i, j)); }
            foreach (Projectile h in Main.ActiveProjectiles)
            {
                if (h.owner != Projectile.owner || h.aiStyle != ProjAIStyleID.Hook || h.ai[0] != 2f) continue;
                Point c = h.Center.ToTileCoordinates();
                for (int i = c.X - 1; i <= c.X + 1; i++)
                    for (int j = c.Y - 1; j <= c.Y + 1; j++) Block(i, j);
            }
            for (int i = RopeSpec.Cell(Owner.position.X); i <= RopeSpec.Cell(Owner.position.X + Owner.width - 0.01f); i++)
                for (int j = RopeSpec.Cell(Owner.position.Y); j <= RopeSpec.Cell(Owner.position.Y + Owner.height - 0.01f); j++) Block(i, j);
            return set;
        }

        private void Latch(RopeSpec spec, int i, int j)
        {
            int n = 0;
            Projectile oldest = null;
            foreach (Projectile h in Main.ActiveProjectiles)
            {
                if (h.owner != Projectile.owner || h.aiStyle != ProjAIStyleID.Hook || (h.ai[0] != 2f && h != Projectile)) continue;
                n++;
                if (oldest == null || h.timeLeft < oldest.timeLeft) oldest = h;
            }
            if (n > spec.MaxLatched) oldest.Kill();
            Projectile.velocity = Vector2.Zero;
            Projectile.ai[0] = 2f;
            Projectile.Center = new Vector2(i * 16f + 8f, j * 16f + 8f);
            Rope.Length = MathHelper.Clamp(Vector2.Distance(Owner.Center, Projectile.Center) * 0.8f, 40f, spec.Reach);
            Rope.Init(Projectile.Center, Owner.Center);
            SoundEngine.PlaySound(SoundID.Dig, new Vector2(i * 16f, j * 16f));
        }

        public override bool PreDrawExtras() => false;

        public override bool PreDraw(ref Color lightColor)
        {
            Rope?.Draw(blue);
            return false;
        }
    }

    public class BlueRotHookProj() : RotHookProj(true);

    public class YellowRotHookProj() : RotHookProj(false);

    // 菌体钩的触手：33 个质点的弹性链，根在扎点、末端是人物（由 HookPlayer 积分并解约束）。
    internal sealed class RotRope
    {
        internal const int Count = 33;
        private const float Px = 0.625f;
        internal readonly Vector2[] X = new Vector2[Count];
        private readonly Vector2[] _prev = new Vector2[Count];
        internal float Length;
        private bool _ready;
        private readonly (Vector2 pos, float size, float eye)[] _bumps;

        internal RotRope(int seed, float reach)
        {
            var random = new System.Random(seed);
            float Next() => (float)random.NextDouble();
            int segments = (int)(reach * Px / 10f);
            _bumps = new (Vector2, float, float)[segments / 2 + random.Next(5, 8)];
            for (int i = 0; i < _bumps.Length; i++)
            {
                float t = i == 0 ? 1f : (float)System.Math.Pow(Next(), 0.3f);
                Vector2 pos = new(MathHelper.Lerp(-1f, 1f, Next()) * 3f * t, MathHelper.Lerp(Utils.GetLerpValue(0f, segments, segments - 20, true), 1f, t));
                float size = MathHelper.Lerp(Next(), t, Next());
                float eye = Next() < MathHelper.Lerp(0f, 0.6f, t) ? MathHelper.Lerp(0.2f, 0.8f, (float)System.Math.Pow(Next(), MathHelper.Lerp(1.5f, 0.5f, t))) : 0f;
                _bumps[i] = (pos, size, eye);
            }
        }

        internal void Init(Vector2 anchor, Vector2 player)
        {
            for (int i = 0; i < Count; i++) X[i] = _prev[i] = Vector2.Lerp(anchor, player, i / (float)(Count - 1));
            _ready = true;
        }

        internal void Straight(Vector2 tip, Vector2 root)
        {
            for (int i = 0; i < Count; i++) X[i] = _prev[i] = Vector2.Lerp(tip, root, i / (float)(Count - 1));
            _ready = false;
        }

        internal void SetEnd(Vector2 player) => X[Count - 1] = player;

        internal void Integrate(Vector2 anchor, float gravity)
        {
            if (!_ready) Init(anchor, X[Count - 1]);
            X[0] = _prev[0] = anchor;
            for (int i = 1; i < Count - 1; i++)
            {
                Vector2 cur = X[i];
                X[i] += (X[i] - _prev[i]) * 0.98f + new Vector2(0f, gravity);
                _prev[i] = cur;
                PushOut(ref X[i]);
            }
        }

        internal void Solve(Vector2 anchor, ref Vector2 player, float stiff, float playerInvMass)
        {
            float rest = Length / (Count - 1);
            X[0] = anchor;
            for (int i = 0; i < Count - 1; i++) Constrain(i, ref player, rest, stiff, playerInvMass);
            for (int i = Count - 2; i >= 0; i--) Constrain(i, ref player, rest, stiff, playerInvMass);
            for (int i = 1; i < Count - 1; i++) PushOut(ref X[i]);
            X[Count - 1] = player;
        }

        private void Constrain(int i, ref Vector2 player, float rest, float stiff, float playerInvMass)
        {
            bool bPlayer = i + 1 == Count - 1;
            Vector2 a = X[i], b = bPlayer ? player : X[i + 1];
            float wa = i == 0 ? 0f : 1f, wb = bPlayer ? playerInvMass : 1f;
            Vector2 d = b - a;
            float len = d.Length();
            if (len < 1e-4f || len <= rest) return;
            Vector2 corr = (len - rest) / (wa + wb) * stiff * (d / len);
            if (wa > 0f) X[i] += wa * corr;
            if (bPlayer) player -= wb * corr;
            else X[i + 1] -= wb * corr;
        }

        private static void PushOut(ref Vector2 p)
        {
            int x = RopeSpec.Cell(p.X), y = RopeSpec.Cell(p.Y);
            if (!RopeSpec.Solid(x, y)) return;
            float left = p.X - x * 16f, top = p.Y - y * 16f;
            float edge = System.Math.Min(System.Math.Min(left, 16f - left), System.Math.Min(top, 16f - top));
            if (edge == left) p.X = x * 16f - 0.1f;
            else if (edge == 16f - left) p.X = (x + 1) * 16f + 0.1f;
            else if (edge == top) p.Y = y * 16f - 0.1f;
            else p.Y = (y + 1) * 16f + 0.1f;
        }

        internal void Draw(bool blue)
        {
            Color effect = blue ? new Color(0f, 0f, 1f) : new Color(0.7f, 0.7f, 0.4f);
            float radius = (blue ? 2f : 1.7f) / Px;
            var verts = new Vector2[Mesh.LongVerts(Count - 1, false)];
            var colors = new Color[verts.Length];
            for (int i = 0; i < Count - 1; i++)
            {
                Vector2 a = X[i], b = X[i + 1];
                Vector2 n = new Vector2(-(b - a).Y, (b - a).X).SafeNormalize(Vector2.UnitY);
                verts[i * 4] = a + n * radius;
                verts[i * 4 + 1] = a - n * radius;
                verts[i * 4 + 2] = b + n * radius;
                verts[i * 4 + 3] = b - n * radius;
                for (int k = 0; k < 4; k++)
                {
                    float along = (k < 2 ? i : i + 1f) / (Count - 1);
                    colors[i * 4 + k] = Shade(effect, (float)System.Math.Pow(Utils.GetLerpValue(0.3f, 1f, 1f - along, true), 1.5f) * 0.4f, verts[i * 4 + k]);
                }
            }
            Mesh.DrawLong(verts, colors, Count - 1, false);
            Texture2D circle = Mesh.Circle;
            foreach (var bump in _bumps)
            {
                float along = (1f - bump.pos.Y) * (Count - 1);
                int seg = System.Math.Clamp((int)System.Math.Floor(along), 0, Count - 2);
                Vector2 a = X[seg], b = X[seg + 1], dir = (a - b).SafeNormalize(Vector2.UnitY);
                Vector2 at = Vector2.Lerp(a, b, along - seg) + new Vector2(-dir.Y, dir.X) * (bump.pos.X / Px);
                float diameter = 20f * MathHelper.Lerp(2f, 6f, bump.size) / 10f / Px;
                Vector2 screen = at - Main.screenPosition;
                Main.EntitySpriteDraw(circle, screen, null, Shade(effect, (float)System.Math.Pow(bump.pos.Y, 1.5f) * 0.4f, at), 0f, circle.Size() / 2f, diameter / circle.Width, SpriteEffects.None);
                if (bump.eye > 0f)
                    Main.EntitySpriteDraw(circle, screen, null, blue ? Shade(effect, 1f, at) : Shade(effect, 0f, at), 0f, circle.Size() / 2f, diameter * bump.eye / circle.Width, SpriteEffects.None);
            }
        }

        private static readonly Color Dark = new(14, 12, 16);

        private static Color Shade(Color effect, float t, Vector2 at)
        {
            Color lit = Lighting.GetColor(at.ToTileCoordinates());
            return Color.Lerp(Dark.MultiplyRGB(lit), effect, t);
        }
    }
}
