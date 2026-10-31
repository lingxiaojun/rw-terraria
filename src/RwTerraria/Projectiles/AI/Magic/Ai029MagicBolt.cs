using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>法杖光弹：地形碰撞盒各边缩 4，命中判定各边扩 4。</summary>
    [AiStyle(29)]
    internal sealed class Ai029MagicBolt : ProjAi
    {
        internal override void AI(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            if (p.Type == 731)
            {
                if (++p.FrameCounter >= 4)
                {
                    p.FrameCounter = 0;
                    if (++p.Frame >= p.Def.Frames) p.Frame = 0;
                }
                p.Alpha = Mathf.Max(0, p.Alpha - 15);
                p.Ai[0]++;
                if ((int)p.Ai[0] % 2 != 0 && Random.Range(0, 4) == 0) p.Ai[0]++;
                const float kink = 5f;
                switch ((int)p.Ai[0])
                {
                    case 10: p.Velocity.y -= kink; break;
                    case 12: p.Velocity.y += kink; break;
                    case 18: p.Velocity.y += kink; break;
                    case 20: p.Velocity.y -= kink; p.Ai[0] = 0f; break;
                }
                if (Random.Range(0, 3) == 0)
                {
                    TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 226, p.Velocity.x, p.Velocity.y, 50, default, 0.4f);
                    d.NoGravity = true;
                    d.Velocity = p.Velocity * 0.5f;
                    if (Random.Range(0, 3) != 0) d.Velocity *= 1.4f;
                }
                TerraLights.Add(p.Room, p.Center, 0.2f, 0.5f, 0.7f);
                return;
            }
            int dust = p.Type - 121 + 86;
            for (int i = 0; i < 2; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, dust, p.Velocity.x, p.Velocity.y, 50, default, 1.2f);
                d.NoGravity = true;
                d.Velocity *= 0.3f;
            }
            if (p.Ai[1] == 0f)
            {
                p.Ai[1] = 1f;
                ProjSound.Item(p, 8, p.Position);
            }
        }

        internal override void CollisionSize(Proj p, out int w, out int h)
        {
            w = p.Width - 8;
            h = p.Height - 8;
        }

        internal override Rect DamageHitbox(Proj p)
        {
            Rect r = p.Box;
            return new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f);
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            if (p.Type == 731)
            {
                for (int i = 0; i < 15; i++)
                {
                    TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 226, p.OldVelocity.x * 0.5f, p.OldVelocity.y * 0.5f, 50, default, 0.5f);
                    if (Random.Range(0, 3) == 0) continue;
                    d.NoGravity = true;
                    d.Scale *= 1.5f;
                    d.Velocity *= 0.5f;
                }
                return;
            }
            int dust = p.Type - 121 + 86;
            for (int i = 0; i < 15; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, dust, p.OldVelocity.x, p.OldVelocity.y, 50, default, 1.2f);
                d.NoGravity = true;
                d.Scale *= 1.25f;
                d.Velocity *= 0.5f;
            }
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, p.Frame, p.Def.Frames, out Vector2 size);
            Color body = ProjDraw.Opacity(p);
            if (p.Type == 731)
            {
                Vector2 half = new Vector2(p.Width, p.Height) * 0.5f;
                int n = Mathf.Min(19, p.OldPos.Length - 1);
                for (int i = n; i > 0; i--)
                {
                    float t = 1f - (float)i / (n + 1);
                    Color c = Color.Lerp(Color.white, Color.blue, 0.5f);
                    c.a = body.a * t * 0.5f;
                    g.Sprite(el, p.OldPos[i] + half, size, size * 0.5f, p.Rotation, p.Scale * Mathf.Lerp(0.5f, 1f, t), false, c, true);
                }
            }
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation, p.Scale, false, body, true);
        }
    }
}
