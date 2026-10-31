using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;
using Fish = RwTerraria.Fishing.Fishing;

namespace RwTerraria.Projectiles
{
    [AiStyle(61)]
    internal sealed class Ai061Bobber : ProjAi
    {
        internal override bool AutoDirection => false;

        internal static float WaterLine(Proj p) =>
            p.Room != null && p.Room.water ? p.Host.ToTerra(new Vector2(0f, p.Room.floatWaterLevel)).y : float.PositiveInfinity;

        internal static bool IsWet(Proj p) => p.Position.y + p.Height > WaterLine(p);

        internal override void AI(Proj p)
        {
            ItemUser u = p.Owner;
            Player pl = p.Host.Player;
            ItemDef held = PlayerInventory.For(pl).Held?.Def;
            p.TimeLeft = 60;
            if (held == null || held.FishingPole == 0 || held.Shoot != p.Type || pl.dead) { p.Kill(); return; }
            bool wet = IsWet(p);
            if (p.Ai[1] > 0f && p.LocalAi[1] != 0f)
            {
                p.LocalAi[1] = 0f;
                Splash(p);
            }
            if (p.Ai[0] >= 1f)
            {
                if (p.Ai[0] == 2f)
                {
                    p.Ai[0] += 1f;
                    ProjSound.Item(p, 17, p.Position);
                    Splash(p);
                }
                p.TileCollide = false;
                Vector2 d = u.Center - p.Center;
                float len = d.magnitude;
                if (len > 3000f) { p.Kill(); return; }
                if (len > 1e-3f) d *= 15.9f / len;
                p.Velocity = (p.Velocity * 9f + d) / 10f;
                p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + 1.57f;
                if (p.Box.Overlaps(u.Body)) p.Kill();
                return;
            }
            bool settled = false;
            Vector2 to = u.Center - p.Center;
            p.Rotation = Mathf.Atan2(to.y, to.x) + 1.57f;
            if (to.magnitude > 900f) p.Ai[0] = 1f;
            if (wet)
            {
                p.Rotation = 0f;
                p.Velocity.x *= 0.9f;
                if (p.Velocity.y > 0f) p.Velocity.y *= 0.5f;
                float line = WaterLine(p);
                if (p.Center.y > line)
                {
                    p.Velocity.y -= 0.1f;
                    if (p.Velocity.y < -8f) p.Velocity.y = -8f;
                    if (p.Center.y + p.Velocity.y < line) p.Velocity.y = line - p.Center.y;
                }
                else p.Velocity.y = line - p.Center.y;
                if (Mathf.Abs(p.Velocity.y) <= 0.01f) settled = true;
            }
            else
            {
                if (p.Velocity.y == 0f) p.Velocity.x *= 0.95f;
                p.Velocity.x *= 0.98f;
                p.Velocity.y = Mathf.Min(p.Velocity.y + 0.2f, 15.9f);
            }
            if (p.Ai[1] != 0f) settled = true;
            if (!settled) return;
            System.Random rng = Fish.Rng;
            if (p.Ai[1] == 0f)
            {
                int fl = Fish.Conditions(pl).Final;
                if (rng.Next(300) < fl) p.LocalAi[1] += rng.Next(1, 3);
                p.LocalAi[1] += fl / 30;
                p.LocalAi[1] += rng.Next(1, 3);
                if (rng.Next(60) == 0) p.LocalAi[1] += 60f;
                if (p.LocalAi[1] > 660f)
                {
                    p.LocalAi[1] = 0f;
                    Fish.Check(p);
                }
            }
            else if (p.Ai[1] < 0f)
            {
                if (p.Velocity.y == 0f || wet && Mathf.Abs(p.Velocity.y) <= 0.01f)
                {
                    p.Velocity.y = rng.Next(100, 500) * 0.015f;
                    p.Velocity.x = rng.Next(-100, 101) * 0.015f;
                }
                p.Ai[1] += rng.Next(1, 5);
                if (p.Ai[1] >= 0f)
                {
                    p.Ai[1] = 0f;
                    p.LocalAi[1] = 0f;
                }
            }
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (p.Velocity.x != last.x) p.Velocity.x = last.x * -0.3f;
            if (p.Velocity.y != last.y && last.y > 1f) p.Velocity.y = last.y * -0.3f;
            return false;
        }

        internal override bool CanDamage(Proj p) => false;

        internal override void OnKill(Proj p)
        {
            if (p.Ai[1] > 0f) Fish.Give(p.Host.Player, (int)p.Ai[1]);
            p.Ai[1] = 0f;
        }

        private static void Splash(Proj p) => ProjSound.Play(p, Audio.TerraSoundID.Splash, p.Position, 0);

        internal override void Draw(Proj p, ProjDraw g)
        {
            ItemUser u = p.Owner;
            int dir = u.Direction;
            Vector2 tip = u.Center + new Vector2(43f * dir - (dir < 0 ? 13f : 0f), -34f);
            Vector2 at = p.Center;
            if (p.Ai[0] == 0f && p.Room != null && p.Room.water && IsWet(p))
            {
                Vector2 r = p.Host.ToRoom(p.Center);
                at.y += (p.Room.floatWaterLevel - p.Room.FloatWaterLevel(r)) / TerraScale.Px;
            }
            Color line = LineColor(PlayerInventory.For(p.Host.Player).Held?.Type ?? 0);
            Vector2 d = at - tip;
            float sag = p.Ai[0] != 0f || p.Ai[1] != 0f ? 0f : Mathf.Min(d.magnitude * 0.2f, 48f);
            Vector2 mid = (tip + at) * 0.5f + new Vector2(0f, sag);
            Vector2 prev = tip;
            for (int i = 1; i <= 10; i++)
            {
                float t = i / 10f;
                Vector2 q = (1 - t) * (1 - t) * tip + 2 * (1 - t) * t * mid + t * t * at;
                g.Line("Images/FishingLine", prev, q, line);
                prev = q;
            }
            string el = ProjDraw.FrameElement(p.Def.Texture, 0, p.Def.Frames, out Vector2 size);
            g.Sprite(el, at, size, size * 0.5f, p.Rotation, p.Scale, false, ProjDraw.Opacity(p));
        }

        private static Color LineColor(int pole)
        {
            Color32 c;
            switch (pole)
            {
                case 2293: c = new Color32(203, 190, 210, 100); break;
                default: c = new Color32(200, 200, 200, 100); break;
            }
            return c;
        }
    }
}
