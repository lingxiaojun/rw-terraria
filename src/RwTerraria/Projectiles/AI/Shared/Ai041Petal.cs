using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>山铜套的花瓣：生成时尺寸随机放大到 1.3 倍、帧取 3 帧之一，按水平速度慢转。</summary>
    [AiStyle(41)]
    internal sealed class Ai041Petal : ProjAi
    {
        private const int BaseSize = 20;

        internal override void OnSpawn(Proj p)
        {
            p.Scale = 1f + Random.Range(0, 30) * 0.01f;
            p.Resize((int)(BaseSize * p.Scale), (int)(BaseSize * p.Scale));
        }

        internal override void AI(Proj p)
        {
            if (p.LocalAi[0] == 0f)
            {
                p.LocalAi[0] = 1f;
                p.Frame = Random.Range(0, 3);
            }
            p.Rotation += p.Velocity.x * 0.01f;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, p.Frame, p.Def.Frames, out Vector2 size);
            var origin = new Vector2(size.x * 0.5f, p.Height * 0.5f);
            var at = new Vector2(p.Position.x + size.x * 0.5f, p.Position.y + p.Height * 0.5f);
            const float a = 200f / 255f;
            for (int i = 9; i >= 1; i--)
                g.Sprite(el, at - p.Velocity * (i * 0.5f), size, origin, p.Rotation, p.Scale, p.SpriteDirection == -1, new Color(1f, 1f, 1f, a * (1f - i * 0.1f)), true);
            g.Sprite(el, at, size, origin, p.Rotation, p.Scale, p.SpriteDirection == -1, new Color(1f, 1f, 1f, a), true);
        }
    }
}
