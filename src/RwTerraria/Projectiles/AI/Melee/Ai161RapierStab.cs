using UnityEngine;

namespace RwTerraria.Projectiles
{
    // 短剑刺击：贴着玩家沿出手方向伸出，16 次更新后消失。
    [AiStyle(161)]
    internal sealed class Ai161RapierStab : ProjAi
    {
        internal override void AI(Proj p)
        {
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + Mathf.PI / 2f;
            p.Ai[0] += 1f;
            float opacity = Mathf.Clamp01(p.Ai[0] / 7f) * Mathf.Clamp01((16f - p.Ai[0]) / 4f);
            p.Alpha = (int)(255f * (1f - opacity));
            p.Center = p.Host.Owner.Center + p.Velocity * (p.Ai[0] - 1f);
            p.SpriteDirection = p.Velocity.x < 0f ? -1 : 1;
            if (p.Ai[0] >= 16f) p.Kill();
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box) =>
            p.Host.Overlaps(c, box) || (p.Type == 802 || p.Type == 842 || p.Type >= 938 && p.Type <= 945)
            && Geom.LineHits(Combat.CreatureHealth.For(c).TerraRect(), p.Center, p.Center + p.Velocity * 6f, 10f * p.Scale);

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, 0, 1, out Vector2 size);
            float rot = p.Rotation - (p.Type >= 938 && p.Type <= 945 ? Mathf.PI / 4f * p.SpriteDirection : 0f);
            g.Sprite(el, p.Center, size, size * 0.5f, rot, p.Scale, p.SpriteDirection == -1, ProjDraw.Opacity(p));
        }
    }
}
