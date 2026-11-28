using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(19)]
    internal sealed class Ai019Spear : ProjAi
    {
        private static void Terms(int type, out float a, out float back, out float outward)
        {
            switch (type)
            {
                case 368: a = 3f; back = 1.5f; outward = 1.4f; break;
                case 47: a = 4f; back = 1.2f; outward = 0.9f; break;
                case 49: a = 4f; back = 1.1f; outward = 0.85f; break;
                default: a = 0f; back = 0f; outward = 0f; break;
            }
        }

        internal override void AI(Proj p)
        {
            var owner = p.Host.Owner;
            p.Direction = owner.Direction;
            owner.MatchItemTimeToItemAnimation();
            int max = Mathf.Max(1, owner.ItemAnimationMax), anim = owner.ItemAnimation, third = max / 3;
            Terms(p.Type, out float a, out float back, out float outward);
            float early = Mathf.Min(anim, third), late = anim - early;
            float offset = a + outward * ((max - third) - late) - back * (third - early);
            p.Center = owner.Center;
            p.Position += p.Velocity * offset;
            p.SpriteDirection = -p.Direction;
            if (p.Type == 47 && PlayerSys.PlayerStats.Of(p.Host.Player).Wet && Random.Range(0, 2) == 0)
                TileFeedback.For(p.Room).NewDustDirect(owner.TopLeft, (int)Core.TerraScale.PlayerW, (int)Core.TerraScale.PlayerH, 15, 0f, 0f, 100, default, 0.8f).Velocity *= 0.1f;
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + Mathf.PI / 2f + Mathf.PI / 4f;
            if (p.SpriteDirection == -1) p.Rotation -= Mathf.PI / 2f;
            p.Ai[0] += 1f;
            if (p.Ai[0] >= max) p.Kill();
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, 0, 1, out Vector2 size);
            float rot = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + 2.355f;
            bool flip = p.Host.Owner.Direction > 0;
            Vector2 origin = Vector2.zero;
            if (flip)
            {
                origin.x = size.x;
                rot -= Mathf.PI / 2f;
            }
            g.Sprite(el, p.Center, size, origin, rot, p.Scale, flip, ProjDraw.Opacity(p));
        }
    }
}
