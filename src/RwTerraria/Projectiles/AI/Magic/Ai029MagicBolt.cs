using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(29)]
    internal sealed class Ai029MagicBolt : ProjAi
    {
        internal override bool Independent => true;

        internal override void AI(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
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

        internal override Rect DamageHitbox(Proj p)
        {
            Rect r = p.Box;
            return new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f);
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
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
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation, p.Scale, false, body, true);
        }
    }
}
