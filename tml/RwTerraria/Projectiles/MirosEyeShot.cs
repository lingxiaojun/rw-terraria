using System;
using Microsoft.Xna.Framework;
using RwTerraria.Common;
using Terraria;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 钢鹫喙炮：按住蓄力，蓄满松手开火，没蓄满松手作罢。
    public class MirosEyeShot : ModProjectile
    {
        private const float Range = 1600f, Radius = 80f, SplashScale = 0.5f, Muzzle = 30f, BeamWidth = 8f;
        private const int Fade = 15;
        private static readonly Color Laser = new(1f, 0.72f, 0.12f), Blast = new(1f, 0.4f, 0.3f);

        private Vector2 _from, _end;
        private int _target = -1, _tick;

        public override string Texture => "Terraria/Images/MagicPixel";

        private Player Owner => Main.player[Projectile.owner];
        private bool Charged => Projectile.ai[0] >= Projectile.ai[1];
        private float Charge => MathHelper.Clamp(Projectile.ai[0] / Math.Max(1f, Projectile.ai[1]), 0f, 1f);

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 8;
            Projectile.friendly = true;
            Projectile.DamageType = DamageClass.Ranged;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = -1;
            Projectile.hide = true;
        }

        public override void DrawBehind(int index, System.Collections.Generic.List<int> behindNPCsAndTiles, System.Collections.Generic.List<int> behindNPCs, System.Collections.Generic.List<int> behindProjectiles, System.Collections.Generic.List<int> overPlayers, System.Collections.Generic.List<int> overWiresUI) => overPlayers.Add(index);

        public override void OnSpawn(Terraria.DataStructures.IEntitySource source) => Projectile.ai[1] = Math.Max(1, Owner.itemAnimationMax);

        public override bool? CanDamage() => Projectile.ai[2] == 1f;

        public override void AI()
        {
            Player p = Owner;
            _tick++;
            Projectile.timeLeft = 2;
            Hold(p);
            if (Projectile.ai[2] >= 1f)
            {
                Projectile.ai[2] = 2f;
                float k = 1f - Projectile.localAI[0] / Fade;
                Lighting.AddLight(_from, Laser.ToVector3() * k * 1.5f);
                if (++Projectile.localAI[0] > Fade) Projectile.Kill();
                return;
            }
            bool canUse = !p.dead && p.active && !p.CCed && !p.noItems && p.HeldItem.shoot == Type;
            if (p.whoAmI == Main.myPlayer)
            {
                Vector2 aim = (Main.MouseWorld - p.MountedCenter).SafeNormalize(Vector2.UnitX * p.direction);
                if (Vector2.Distance(aim, Projectile.velocity) > 0.01f) Projectile.netUpdate = true;
                Projectile.velocity = aim;
            }
            Trace(p);
            if (!p.channel || !canUse)
            {
                if (!canUse || !Charged) { Projectile.Kill(); return; }
                Fire();
            }
            else if (!Charged) Projectile.ai[0]++;
            Lighting.AddLight(_from, Laser.ToVector3() * (0.3f + 0.6f * Charge));
        }

        private void Hold(Player p)
        {
            Vector2 dir = Projectile.velocity.SafeNormalize(Vector2.UnitX * p.direction);
            Projectile.Center = p.MountedCenter;
            Projectile.direction = dir.X < 0f ? -1 : 1;
            p.ChangeDir(Projectile.direction);
            p.SetDummyItemTime(2);
            p.itemRotation = (float)Math.Atan2(dir.Y * Projectile.direction, dir.X * Projectile.direction);
        }

        private void Trace(Player p)
        {
            Vector2 dir = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            _from = p.MountedCenter + dir * Muzzle;
            float best = Range;
            for (float d = 0f; d < Range; d += 8f)
            {
                Point t = (_from + dir * d).ToTileCoordinates();
                if (WorldGen.SolidTile(t.X, t.Y)) { best = d; break; }
            }
            _target = -1;
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (!n.CanBeChasedBy(Projectile)) continue;
                float at = Enter(n.Hitbox, dir);
                if (at < -Muzzle || at >= best) continue;
                best = Math.Max(-Muzzle, at);
                _target = n.whoAmI;
            }
            _end = _from + dir * best;
        }

        private float Enter(Rectangle box, Vector2 dir)
        {
            box.Inflate((int)(BeamWidth / 2f), (int)(BeamWidth / 2f));
            float near = float.MinValue, far = float.MaxValue;
            for (int axis = 0; axis < 2; axis++)
            {
                float o = axis == 0 ? _from.X : _from.Y, d = axis == 0 ? dir.X : dir.Y, lo = axis == 0 ? box.Left : box.Top, hi = axis == 0 ? box.Right : box.Bottom;
                if (Math.Abs(d) < 1e-5f)
                {
                    if (o < lo || o > hi) return float.MaxValue;
                    continue;
                }
                float a = (lo - o) / d, b = (hi - o) / d;
                near = Math.Max(near, Math.Min(a, b));
                far = Math.Min(far, Math.Max(a, b));
            }
            return near <= far && far >= -Muzzle ? near : float.MaxValue;
        }

        private void Fire()
        {
            Projectile.ai[2] = 1f;
            Projectile.netUpdate = true;
            float rad = Radius * 0.625f;
            RwFx.ExplosionLight(_end, rad * 1.1f, 1f, 7, Blast);
            RwFx.ExplosionLight(_end, rad * 0.9f, 1f, 3, Color.White);
            RwFx.ShockWave(_end, rad * 1.3f, 0.045f, 5);
            for (int i = 0; i < 10; i++)
                RwFx.Spark(_end + Main.rand.NextVector2Unit() * 16f, Main.rand.NextVector2Unit() * MathHelper.Lerp(5f, 20f, Main.rand.NextFloat()), Color.Lerp(Blast, Color.White, Main.rand.NextFloat()), 8, 20);
            RwSound.Play("Bomb_Explode", _end, 0.8f, 1.1f);
            RwFx.ScreenMovement(_end, 0.3f);
        }

        public override bool? CanHitNPC(NPC target)
        {
            if (target.whoAmI == _target) return null;
            Vector2 near = target.Hitbox.ClosestPointInRect(_end);
            return Vector2.Distance(near, _end) <= Radius && Collision.CanHitLine(_end, 1, 1, target.position, target.width, target.height) ? null : false;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) => true;

        public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
        {
            if (target.whoAmI != _target) modifiers.SourceDamage *= SplashScale;
            modifiers.HitDirectionOverride = target.Center.X >= _end.X ? 1 : -1;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (_tick <= 1) return false;
            Vector2 a = _from, b = _end, glowAt = a + Vector2.Normalize(b - a) * 6f;
            float glowSize, glowAlpha;
            if (Projectile.ai[2] >= 1f)
            {
                float k = 1f - Projectile.localAI[0] / Fade;
                RwMesh.Beam(a, b, MathHelper.Lerp(0f, 14f, k), RwMesh.A(Laser, k), RwMesh.A(Laser, k * 0.8f));
                RwMesh.Beam(a, b, MathHelper.Lerp(0f, 5f, k), RwMesh.A(Color.White, k), RwMesh.A(Color.White, k));
                glowSize = 16f * MathHelper.Lerp(1f, 5f, k);
                glowAlpha = k;
            }
            else
            {
                float k = Charge;
                bool full = k >= 1f;
                Color c = full ? Color.Lerp(Laser, Color.White, Main.rand.NextFloat()) : Laser;
                float start = MathHelper.Lerp(0.15f, 0.9f, k);
                RwMesh.Beam(a, b, full ? 2f : 1f, RwMesh.A(c, start), RwMesh.A(c, full ? start : start * start));
                glowSize = 16f * MathHelper.Lerp(0.4f, 2.2f, k);
                glowAlpha = MathHelper.Lerp(0.2f, 0.9f, k);
            }
            var light = RwMesh.Light;
            Main.EntitySpriteDraw(light, glowAt - Main.screenPosition, null, Laser * glowAlpha, 0f, light.Size() / 2f, glowSize / light.Width, Microsoft.Xna.Framework.Graphics.SpriteEffects.None);
            return false;
        }
    }
}
