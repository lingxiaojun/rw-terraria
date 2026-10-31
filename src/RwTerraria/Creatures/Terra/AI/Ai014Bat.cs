using RwTerraria.Core;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 蝙蝠 / 鸟妖：追击与游荡交替，鸟妖可射羽毛。
    [NpcAiStyle(14)]
    internal sealed class Ai014Bat : NpcAi
    {
        internal override void AI(TerraCreature n)
        {
            float[] ai = n.AiState;
            Ai002FloatingEye.Bounce(n);
            n.TargetClosest();
            Ai002FloatingEye.Steer(n, 4f, 1.5f, 0.1f, 0.04f);
            bool twice = ContentDb.Bool(n.AiData, "steerTwice", true);
            if (n.Wet && ContentDb.Bool(n.AiData, "surface", twice)) Ai002FloatingEye.Surface(n);
            if (twice) Ai002FloatingEye.Steer(n, 4f, 1.5f, 0.1f, 0.04f);
            ai[1] += 1f;
            if (ai[1] > 200f) Wander(n);
            Feathers(n);
        }

        private const int FeatherType = 38;

        private static void Feathers(TerraCreature n)
        {
            int damage = ContentDb.Int(n.AiData, "feather", 0);
            if (damage <= 0) return;
            float[] ai = n.AiState;
            ai[0] += 1f;
            if (ai[0] == 30f || ai[0] == 60f || ai[0] == 90f)
            {
                if (n.Target == null) return;
                Vector2 tc = PlayerSys.PlayerBody.For(n.Target).Center;
                if (!n.CanHitLine(n.Center, tc)) return;
                Vector2 aim = tc - n.Center + new Vector2(Random.Range(-100, 101), Random.Range(-100, 101));
                Proj p = HostileShots.Fire(n.Target, n, "feather", FeatherType, n.Center, aim.normalized * 6f, damage);
                if (p != null) p.TimeLeft = 300;
            }
            else if (ai[0] >= 400 + Random.Range(0, 400)) ai[0] = 0f;
        }

        private static void Wander(TerraCreature n)
        {
            float[] ai = n.AiState;
            if (n.Target != null && n.Target.Submersion <= 0f && n.CanHitLine(n.Center, PlayerSys.PlayerBody.For(n.Target).Center)) ai[1] = 0f;
            float[] w = ContentDb.Floats(n.AiData, "wander");
            float ax = w.Length > 0 ? w[0] : 0.2f, ay = w.Length > 1 ? w[1] : 0.1f, mx = w.Length > 2 ? w[2] : 4f, my = w.Length > 3 ? w[3] : 1.5f;
            if (ai[1] > 1000f) ai[1] = 0f;
            ref Vector2 v = ref n.Velocity;
            ai[2] += 1f;
            if (ai[2] > 0f) { if (v.y < my) v.y += ay; }
            else if (v.y > -my) v.y -= ay;
            if (ai[2] < -150f || ai[2] > 150f) { if (v.x < mx) v.x += ax; }
            else if (v.x > -mx) v.x -= ax;
            if (ai[2] > 300f) ai[2] = -300f;
        }

        internal override bool FallThroughPlatforms(TerraCreature n) => true;

        internal override void FindFrame(TerraCreature n)
        {
            if (n.Velocity.x > 0f) n.SpriteDirection = 1;
            if (n.Velocity.x < 0f) n.SpriteDirection = -1;
            n.Rotation = n.Velocity.x * 0.1f;
            n.FrameCounter += 1.0;
            if (n.FrameCounter >= ContentDb.Int(n.AiData, "frameTicks", 6))
            {
                n.Frame++;
                n.FrameCounter = 0.0;
            }
            int used = ContentDb.Int(n.AiData, "frames", n.Spec.Frames - 1);
            if (n.Frame >= Mathf.Max(1, used)) n.Frame = 0;
        }
    }
}
