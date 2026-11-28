using System.Collections.Generic;
using Microsoft.Xna.Framework;
using RwTerraria.Projectiles;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Players
{
    // 绳钩挂着时的移动：悬空时摆荡，人物当作触手链末端的重质点一起解约束。
    public class HookPlayer : ModPlayer
    {
        private const float RotMinLength = 40f, RotMaxSpeed = 16f, MaxRopePull = 8f, RotStiffness = 0.9f, RotPlayerInvMass = 0.25f;
        private const float RotSwingAccel = 0.3f, RotAirDrag = 0.999f;
        private const int RotIterations = 16;

        private Vector2 _start, _vel;
        internal uint ImpaleUntil;
        private bool _swing, _releaseJump = true;

        private IEnumerable<RotHookProj> Ropes()
        {
            foreach (Projectile p in Main.projectile)
                if (p.active && p.owner == Player.whoAmI && p.ModProjectile is RotHookProj r && r.Latched) yield return r;
        }

        private IEnumerable<KingTuskHookProj> Tusks()
        {
            foreach (Projectile p in Main.projectile)
                if (p.active && p.owner == Player.whoAmI && p.ModProjectile is KingTuskHookProj k && k.Rope != null && p.ai[0] >= 2f) yield return k;
        }

        private bool SwingAttached()
        {
            foreach (RotHookProj _ in Ropes()) return true;
            foreach (KingTuskHookProj k in Tusks()) if (k.Projectile.ai[0] == 2f) return true;
            return false;
        }

        // 翅膀时长在 SwingMovement 里补满
        public override void PostUpdateEquips()
        {
            if (!SwingAttached() || Supported()) return;
            Player.blockExtraJumps = true;
            Player.wingTime = 0f;
        }

        public override void PreUpdateMovement()
        {
            _start = Player.position;
            _swing = SwingAttached();
            if (!Player.controlJump) _releaseJump = true;
            else if (!_swing) _releaseJump = false;
            if (!_swing) return;
            if (!Supported()) SwingMovement();
            RotReel();
        }

        private void SwingMovement()
        {
            Player.RefreshMovementAbilities();
            Vector2 v = _vel;
            if (Player.controlJump && _releaseJump)
            {
                _releaseJump = false;
                Player.RemoveAllGrapplingHooks();
                v.Y = Player.gravDir > 0f ? System.Math.Min(v.Y, -Player.jumpSpeed) : System.Math.Max(v.Y, Player.jumpSpeed);
                Player.jump = Player.jumpHeight;
                Player.velocity = v;
                return;
            }
            v.X += ((Player.controlRight ? 1f : 0f) - (Player.controlLeft ? 1f : 0f)) * RotSwingAccel;
            v *= RotAirDrag;
            v.Y += Player.gravity * Player.gravDir;
            if (v.Y * Player.gravDir > Player.maxFallSpeed) v.Y = Player.maxFallSpeed * Player.gravDir;
            Player.velocity = ClampLength(v, RotMaxSpeed);
            Player.fallStart = (int)(Player.position.Y / 16f);
        }

        private void RotReel()
        {
            if (!Player.controlUp && !Player.controlDown) return;
            foreach (RotHookProj r in Ropes())
            {
                float delta = Player.controlUp ? -3f : 0f;
                if (Player.controlDown && Vector2.Distance(Player.Center, r.Projectile.Center) >= r.Rope.Length - 2f) delta += 4.5f;
                if (delta != 0f) r.Rope.Length = MathHelper.Clamp(r.Rope.Length + delta, RotMinLength, RopeSpec.Of(r.Type).Reach);
            }
        }

        public override void PostUpdate()
        {
            if (_swing) SolveRotRopes(Supported() && !Player.controlUp);
            SolveTusks();
            _vel = Player.velocity;
        }

        private void SolveRotRopes(bool supported)
        {
            var ropes = new List<RotHookProj>(Ropes());
            if (ropes.Count == 0) return;
            Vector2 playerStart = Player.Center, player = playerStart;
            foreach (RotHookProj r in ropes)
            {
                r.Rope.SetEnd(player);
                r.Rope.Integrate(r.Projectile.Center, Player.gravity);
            }
            if (supported)
            {
                foreach (RotHookProj r in ropes) r.Rope.Length = MathHelper.Clamp(Vector2.Distance(playerStart, r.Projectile.Center), RotMinLength, RopeSpec.Of(r.Type).Reach);
                for (int k = 0; k < RotIterations; k++)
                    foreach (RotHookProj r in ropes)
                    {
                        Vector2 fixedEnd = playerStart;
                        r.Rope.Solve(r.Projectile.Center, ref fixedEnd, RotStiffness, 0f);
                    }
                foreach (RotHookProj r in ropes) r.Rope.SetEnd(playerStart);
                return;
            }
            for (int k = 0; k < RotIterations; k++)
                foreach (RotHookProj r in ropes) r.Rope.Solve(r.Projectile.Center, ref player, RotStiffness, RotPlayerInvMass);
            foreach (RotHookProj r in ropes)
            {
                Vector2 d = player - r.Projectile.Center;
                float len = d.Length(), max = r.Rope.Length * 1.3f;
                if (len > max && LineClear(r.Projectile.Center, player)) player = r.Projectile.Center + d * (max / len);
            }
            foreach (RotHookProj r in ropes) r.Rope.SetEnd(player);
            Player.position += Collision.TileCollision(Player.position, ClampLength(player - playerStart, MaxRopePull), Player.width, Player.height, false, false, (int)Player.gravDir);
            Player.velocity = ClampLength(Player.position - _start, RotMaxSpeed);
            Player.fallStart = (int)(Player.position.Y / 16f);
        }

        private void SolveTusks()
        {
            foreach (KingTuskHookProj k in Tusks())
            {
                NPC npc = k.Impaled;
                if (k.Projectile.ai[0] == 3f && npc == null) continue;
                Vector2 player = Player.Center, anchor = npc?.Center ?? k.Projectile.Center;
                k.Rope.Update(player, anchor);
                bool payOut = k.Reel(Player.controlUp, Player.controlDown);
                float excess = k.Rope.TotalLength - k.Length;
                if (excess <= 0f) continue;
                k.Strain();
                float npcMass = npc == null ? 0f : Mass(npc);
                float playerShare = npc == null || float.IsPositiveInfinity(npcMass) ? 1f : npcMass / (npcMass + PlayerMass);
                if (npc != null && playerShare < 1f)
                {
                    Vector2 v = (k.Rope.BConnect - anchor).SafeNormalize(Vector2.Zero) * (excess * (1f - playerShare) * k.Elasticity);
                    npc.position += v;
                    npc.velocity += v / 1.5f;
                }
                Vector2 n = (k.Rope.AConnect - player).SafeNormalize(Vector2.Zero);
                Vector2 moved = Collision.TileCollision(Player.position, n * System.Math.Min(excess * playerShare * k.Elasticity, MaxRopePull), Player.width, Player.height, false, false, (int)Player.gravDir);
                Player.position += moved;
                float inward = Vector2.Dot(Player.velocity, n), rate = payOut ? -KingTuskHookProj.ReelSpeed : Vector2.Dot(moved, n);
                if (inward < rate) Player.velocity += n * (rate - inward);
                Player.velocity = ClampLength(Player.velocity, RotMaxSpeed);
                Player.fallStart = (int)(Player.position.Y / 16f);
            }
        }

        // 泰拉敌怪没有质量，按碰撞箱面积比折算再除以击退系数
        private const float PlayerMass = 0.7f;

        internal static float Mass(NPC n) => n.knockBackResist <= 0f ? float.PositiveInfinity : PlayerMass * n.width * n.height / (20f * 42f) / n.knockBackResist;

        private bool Supported()
        {
            float x0 = Player.position.X, x1 = Player.position.X + Player.width - 0.01f;
            if (Player.gravDir < 0f)
            {
                float top = Player.position.Y;
                int jt = RopeSpec.Cell(top - 0.01f);
                if (System.Math.Abs(top - (jt + 1) * 16f) > 0.01f) return false;
                for (int i = RopeSpec.Cell(x0); i <= RopeSpec.Cell(x1); i++)
                    if (RopeSpec.Solid(i, jt)) return true;
                return false;
            }
            float bottom = Player.position.Y + Player.height;
            int j = RopeSpec.Cell(bottom + 0.01f);
            if (System.Math.Abs(bottom - j * 16f) > 0.01f) return false;
            for (int i = RopeSpec.Cell(x0); i <= RopeSpec.Cell(x1); i++)
                if (RopeSpec.Solid(i, j) || RopeSpec.Platform(i, j)) return true;
            return false;
        }

        private static bool LineClear(Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float dist = d.Length();
            if (dist < 0.001f) return true;
            Vector2 dir = d / dist;
            for (float s = 2f; s < dist; s += 3f)
            {
                Vector2 pt = a + dir * s;
                if (RopeSpec.Solid(RopeSpec.Cell(pt.X), RopeSpec.Cell(pt.Y))) return false;
            }
            return true;
        }

        private static Vector2 ClampLength(Vector2 v, float max) => v.Length() > max ? v * (max / v.Length()) : v;
    }
}
