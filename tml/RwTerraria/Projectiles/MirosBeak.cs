using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Common;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 钢鸟剪喙的一次开合：合拢那一帧才判伤。
    public class MirosBeak : ModProjectile
    {
        private const float Length = 100f, Unit = Length / 65f;
        private const int Teeth = 14;
        private static readonly Color Black = new(4, 4, 6);

        public override string Texture => "Terraria/Images/MagicPixel";

        private Player Owner => Main.player[Projectile.owner];
        private float Size => Owner.GetAdjustedItemScale(Owner.HeldItem);
        private float Progress => MathHelper.Clamp(Projectile.ai[0] / Math.Max(1f, Projectile.ai[1]), 0f, 1f);
        private Vector2 Dir => Projectile.rotation.ToRotationVector2();

        private static float Open(float t) => t < 0.25f ? MathHelper.Lerp(0f, 0.42f, t / 0.25f)
            : t < 0.5f ? 0.42f : MathHelper.Lerp(0.42f, 0f, Utils.GetLerpValue(0.5f, 0.625f, t, true));

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 16;
            Projectile.friendly = true;
            Projectile.DamageType = DamageClass.Melee;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = -1;
            Projectile.hide = true;
        }

        public override void DrawBehind(int index, System.Collections.Generic.List<int> behindNPCsAndTiles, System.Collections.Generic.List<int> behindNPCs, System.Collections.Generic.List<int> behindProjectiles, System.Collections.Generic.List<int> overPlayers, System.Collections.Generic.List<int> overWiresUI) => overPlayers.Add(index);

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
        {
            foreach (Projectile old in Main.ActiveProjectiles)
                if (old.owner == Projectile.owner && old.type == Type && old.whoAmI != Projectile.whoAmI) old.Kill();
            Projectile.ai[1] = Math.Max(1, Owner.itemAnimationMax);
            Projectile.rotation = Projectile.velocity.ToRotation();
        }

        public override bool? CanDamage() => Projectile.ai[2] == 1f;

        public override void AI()
        {
            Player p = Owner;
            if (p.dead || !p.active || p.CCed)
            {
                Projectile.Kill();
                return;
            }
            if (Projectile.ai[2] == 1f)
            {
                if (Projectile.localAI[2] > 0f) RwSound.Play("Miros_Beak_Snap_Hit_Slugcat", Projectile.Center, 0.8f, 1.1f);
                else RwSound.Play("Miros_Beak_Snap_Miss", Projectile.Center, 0.8f, 1.1f);
                Projectile.ai[2] = 2f;
            }
            float before = Progress;
            Projectile.ai[0]++;
            float t = Progress;
            if (t <= 0.5f && p.whoAmI == Main.myPlayer)
            {
                Vector2 aim = (Main.MouseWorld - p.MountedCenter).SafeNormalize(Vector2.UnitX * p.direction);
                if (aim.ToRotation() != Projectile.rotation) Projectile.netUpdate = true;
                Projectile.rotation = aim.ToRotation();
            }
            Vector2 dir = Dir;
            Projectile.direction = dir.X < 0f ? -1 : 1;
            p.ChangeDir(Projectile.direction);
            p.itemRotation = (float)Math.Atan2(dir.Y * Projectile.direction, dir.X * Projectile.direction);
            Projectile.Center = p.MountedCenter + dir * (18f * Size);
            Projectile.velocity = dir;
            if (before < 0.625f && t >= 0.625f) Projectile.ai[2] = 1f;
            if (Projectile.ai[0] > Projectile.ai[1] + 2f) Projectile.Kill();
        }

        private bool Touches(Rectangle target, bool tip)
        {
            float size = Size, length = Length * size;
            Vector2 start = Projectile.Center + Dir * (tip ? length - 24f * size : 3f * size), end = Projectile.Center + Dir * length;
            float _ = 0f;
            if (!Collision.CheckAABBvLineCollision(target.TopLeft(), target.Size(), start, end, 24f * size, ref _)) return false;
            Vector2 line = end - start;
            Vector2 nearest = start + line * MathHelper.Clamp(Vector2.Dot(target.Center.ToVector2() - start, line) / line.LengthSquared(), 0f, 1f);
            return Collision.CanHitLine(Owner.MountedCenter, 1, 1, nearest, 1, 1);
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) => Touches(targetHitbox, false);

        public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
        {
            if (Touches(target.Hitbox, true)) modifiers.SetCrit();
            modifiers.HitDirectionOverride = Projectile.direction;
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            Projectile.localAI[2]++;
            Vector2 tip = Projectile.Center + Dir * Length * Size;
            for (int i = 0; i < 3; i++) RwFx.Spark(tip, Main.rand.NextVector2Circular(3f, 3f), new Color(0.8f, 0.8f, 0.7f), 3, 7);
        }

        private static float Shape(float t) => Math.Max(1f - t, (float)Math.Sin(t * Math.PI));

        private static Vector2 Vertex(int jaw, int vertex, float open)
        {
            float side = jaw == 0 ? -1f : 1f;
            if (vertex == 0) return new Vector2(6f, 0f) * Unit;
            if (vertex == 1) return new Vector2(0f, side * 6f) * Unit;
            Vector2 dir = (side * open * MathHelper.Pi / 3f).ToRotationVector2();
            Vector2 inward = new Vector2(dir.Y, -dir.X) * side;
            float width = MathHelper.Lerp(5f, 7f, open);
            if (vertex == 12) return (dir * 65f + inward * (width * 0.75f * open)) * Unit;
            float t = vertex / 2 / 6f;
            Vector2 at = Vector2.UnitX * (6f * (1f - t) * open) + dir * (65f * t);
            return (at - (vertex % 2 == 1 ? inward * (width * Shape(t)) : Vector2.Zero)) * Unit;
        }

        private static void Tooth(int jaw, int tooth, float open, out Vector2 at, out Vector2 direction, out float length)
        {
            float side = jaw == 0 ? -1f : 1f;
            float t = MathHelper.Lerp(0.12f, 0.9f, tooth / (float)(Teeth - 1));
            Vector2 dir = (side * open * MathHelper.Pi / 3f).ToRotationVector2();
            Vector2 inward = new Vector2(dir.Y, -dir.X) * side;
            at = (Vector2.UnitX * (6f * (1f - t) * open) + dir * (65f * t)) * Unit;
            direction = Vector2.Normalize(-inward - dir * MathHelper.Lerp(-1f, 1f, t));
            length = Shape(t) * Utils.GetLerpValue(0f, 0.1f, open, true) * (3f + tooth % 3) * Unit;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            float open = Open(Progress), size = Size, angle = Projectile.rotation;
            Vector2 root = Projectile.Center;
            Vector2 Point(Vector2 v) => root + v.RotatedBy(angle) * size;
            var verts = new VertexPositionColorTexture[2 * 11 * 3];
            int k = 0;
            for (int jaw = 0; jaw < 2; jaw++)
                for (int i = 0; i < 11; i++)
                    for (int j = 0; j < 3; j++) verts[k++] = RwMesh.V(Point(Vertex(jaw, i + j, open)), Black);
            RwMesh.Draw(verts, k);
            Texture2D px = Terraria.GameContent.TextureAssets.MagicPixel.Value, scale = RwMesh.Sprite("LizardScaleA6"), circle = RwMesh.Sprite("Circle20");
            Vector2 s = Main.screenPosition;
            for (int jaw = 0; jaw < 2; jaw++)
                for (int i = 0; i < Teeth; i++)
                {
                    Tooth(jaw, i, open, out Vector2 at, out Vector2 dir, out float length);
                    Vector2 facing = dir.RotatedBy(angle);
                    Main.EntitySpriteDraw(scale, Point(at) - s, null, Black, (float)Math.Atan2(facing.X, -facing.Y),
                        new Vector2(scale.Width / 2f, scale.Height * 0.2f), new Vector2(0.35f * size, length * size / 10f), SpriteEffects.None);
                }
            Main.EntitySpriteDraw(px, Point(new Vector2(-12f, 0f)) - s, new Rectangle(0, 0, 1, 1), Black, angle + MathHelper.PiOver2, new Vector2(0.5f, 1f), new Vector2(4f, 16f) * size, SpriteEffects.None);
            Main.EntitySpriteDraw(circle, root - s, null, Black, angle, circle.Size() / 2f, new Vector2(0.6f, 0.75f) * size, SpriteEffects.None);
            return false;
        }
    }
}
