using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 菌体钩：每根触手是一条弹性质点链，人物是链末端的重质点。
    internal sealed partial class TerraBody
    {
        private const float RotMinLength = 40f, RotMaxSpeed = 16f, MaxRopePull = 8f, RotStiffness = 0.9f, RotPlayerInvMass = 0.25f;
        private const float RotSwingAccel = 0.3f, RotAirDrag = 0.999f;
        private const int RotIterations = 16;

        private bool SwingAttached()
        {
            foreach (Proj p in ProjectileHost.For(_p).All)
                if (IsRot(p) || (p.Tusk != null && p.Active && p.Room == _p.room && p.Ai[0] == 2f)) return true;
            return false;
        }

        private bool IsRot(Proj p) => p.Active && p.Room == _p.room && p.Ai[0] == 2f && p.Rope != null;

        private Vector2 Mir(Vector2 a) { if (_mirrored) a.y = _t.HeightPx - a.y; return a; }

        private void SwingMovement(in Controls c, float gravity, float maxFall, int jumpHeight, float jumpSpeed)
        {
            RefreshJumps();
            RefreshFlight();
            if (!c.Jump) _releaseJump = true;
            else if (_releaseJump)
            {
                _releaseJump = false;
                Grapples.ReleaseAll(_p);
                _vel.y = Mathf.Min(_vel.y, -jumpSpeed);
                _jump = jumpHeight;
                return;
            }
            _vel.x += ((c.Right ? 1f : 0f) - (c.Left ? 1f : 0f)) * RotSwingAccel;
            _vel *= RotAirDrag;
            _vel.y += gravity;
            if (_vel.y > maxFall) _vel.y = maxFall;
            _vel = Vector2.ClampMagnitude(_vel, RotMaxSpeed);
            _fallStart = TerraCollision.Cell(_pos.y);
            if (!_stats.CCed && !TerraPlayerState.For(_p).LockDirection && c.Left != c.Right) _dir = c.Right ? 1 : -1;
        }

        private void RotReel(in Controls c)
        {
            if (!c.Up && !c.Down) return;
            Vector2 player = Mir(_pos + new Vector2(W * 0.5f, H * 0.5f));
            foreach (Proj p in ProjectileHost.For(_p).All)
            {
                if (!IsRot(p)) continue;
                float delta = c.Up ? -3f : 0f;
                if (c.Down && Vector2.Distance(player, p.Center) >= p.Rope.Length - 2f) delta += 4.5f;
                if (delta != 0f) p.Rope.Length = Mathf.Clamp(p.Rope.Length + delta, RotMinLength, GrappleSpec.ForProj(p.Type).Reach);
            }
        }

        private void SolveRotRopes(float gravity, bool supported)
        {
            ProjectileHost host = ProjectileHost.For(_p);
            Vector2 half = new Vector2(W * 0.5f, H * 0.5f);
            Vector2 playerStart = Mir(_pos + half), player = playerStart;
            TerraTiles t = RealTiles;
            bool any = false;
            foreach (Proj p in host.All)
                if (IsRot(p)) { any = true; p.Rope.SetEnd(player); p.Rope.Integrate(p.Center, gravity, t); }
            if (!any) return;
            if (supported)
            {
                foreach (Proj p in host.All)
                    if (IsRot(p)) p.Rope.Length = Mathf.Clamp(Vector2.Distance(playerStart, p.Center), RotMinLength, GrappleSpec.ForProj(p.Type).Reach);
                for (int k = 0; k < RotIterations; k++)
                    foreach (Proj p in host.All)
                        if (IsRot(p)) { Vector2 fixedEnd = playerStart; p.Rope.Solve(p.Center, ref fixedEnd, RotStiffness, 0f, t); }
                foreach (Proj p in host.All)
                    if (IsRot(p)) p.Rope.SetEnd(playerStart);
                return;
            }
            for (int k = 0; k < RotIterations; k++)
                foreach (Proj p in host.All)
                    if (IsRot(p)) p.Rope.Solve(p.Center, ref player, RotStiffness, RotPlayerInvMass, t);
            foreach (Proj p in host.All)
                if (IsRot(p))
                {
                    Vector2 d = player - p.Center;
                    float len = d.magnitude, max = p.Rope.Length * 1.3f;
                    if (len > max && RotLineClear(t, p.Center, player)) player = p.Center + d * (max / len);
                }
            foreach (Proj p in host.All)
                if (IsRot(p)) p.Rope.SetEnd(player);
            Vector2 corr = player - playerStart;
            MoveStepped(Vector2.ClampMagnitude(new Vector2(corr.x, _mirrored ? -corr.y : corr.y), MaxRopePull));
            _vel = Vector2.ClampMagnitude(_pos - _prevPos, RotMaxSpeed);
            _fallStart = TerraCollision.Cell(_pos.y);
        }

        private static bool RotLineClear(in TerraTiles t, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float dist = d.magnitude;
            if (dist < 0.001f) return true;
            Vector2 dir = d / dist;
            for (float s = 2f; s < dist; s += 3f)
            {
                Vector2 pt = a + dir * s;
                if (t.Solid(TerraCollision.Cell(pt.x), TerraCollision.Cell(pt.y))) return false;
            }
            return true;
        }
    }
}
