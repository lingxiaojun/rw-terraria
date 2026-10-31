using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>计数宝石：占随从位、不攻击，绕玩家头顶排列。</summary>
    [AiStyle(164)]
    internal sealed class Ai164StormTigerGem : ProjAi
    {
        internal override bool AutoDirection => false;

        internal override bool CanDamage(Proj p) => false;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            p.LocalAi[1] += 1f;
            if (p.Type == 970 && host.Count(970) > 1 && p.LocalAi[0] == 0f)
            {
                p.LocalAi[0] = 1f;
                ProjSound.Play(p, Audio.TerraSoundID.AbigailUpgrade, p.Center);
            }
            if (++p.FrameCounter >= 4)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= 6) p.Frame = 0;
            }
            Minions.GroupIndex(p, out int index, out int total);
            if (index == 0 && p.Type == 970) UpdateAbigail(host, p);
            p.Center = Home(p, index, total);
        }

        internal static int HighestOriginalDamage(ProjectileHost host, int type)
        {
            int best = 0;
            foreach (Proj o in host.All)
                if (o.Active && o.Type == type && o.OriginalDamage > best) best = o.OriginalDamage;
            return best;
        }

        private static void UpdateAbigail(ProjectileHost host, Proj gem)
        {
            const int abigail = 963;
            if (host.Count(abigail) < 1) host.Spawn(abigail, host.OwnerBody.Center, Vector2.zero, 0, 0f, 0, gem.Item);
            foreach (Proj o in host.All)
                if (o.Active && o.Type == abigail) o.TimeLeft = 2;
        }

        private static Vector2 Home(Proj p, int index, int total)
        {
            var owner = p.Host.Owner;
            TerraPlayerState s = TerraPlayerState.For(p.Host.Player);
            Vector2 off = new Vector2(0f, HeadgearY(s.BodyFrame) - 2f);
            float spin = Mathf.Repeat(Time.time * 60f, 300f) / 300f * 2f;
            int ring = index / 4, rings = total / 4;
            if (total % 4 > 0) rings++;
            int inRing = (total - ring * 4) % 4;
            if (inRing == 0) inRing = 4;
            if (rings - 1 != ring) inRing = 4;
            int k = index % inRing;
            float frac = (float)k / inRing;
            spin += ring / 8f;
            if (index >= (rings - 1) * 4 && ring > 0)
            {
                spin = 0f;
                switch (inRing)
                {
                    case 1: frac = 0f; break;
                    case 2: frac = 0.25f + k * 0.5f; break;
                    case 3: frac = (k - 1) / 6f; break;
                    case 4: frac = (k - 1.5f) / 6f; break;
                }
            }
            float a = (spin + frac) * Mathf.PI * 2f;
            Vector2 v = new Vector2(0f, -8 - 12 * ring);
            v = new Vector2(v.x * Mathf.Cos(a) - v.y * Mathf.Sin(a), v.x * Mathf.Sin(a) + v.y * Mathf.Cos(a));
            off += v + new Vector2(0f, -40f);
            Vector2 r = owner.Center + new Vector2(0f, -s.StepOffsetY / TerraScale.Px - 21f) + off;
            return new Vector2(Mathf.Floor(r.x), Mathf.Floor(r.y));
        }

        private static float HeadgearY(int frame) => (frame >= 7 && frame <= 9) || (frame >= 14 && frame <= 16) ? 0f : 2f;

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p));
    }
}
