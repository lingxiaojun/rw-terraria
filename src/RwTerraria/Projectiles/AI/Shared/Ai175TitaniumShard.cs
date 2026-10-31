using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>钛金套的钛金碎片：钛金风暴增益在时环绕玩家，按同类序号均分一圈、每 300 帧转 6 圈，半径 24 + 6 × 片数，竖向压扁到 0.05。</summary>
    [AiStyle(175)]
    internal sealed class Ai175TitaniumShard : ProjAi
    {
        private const int Frames = 12;

        internal override void AI(Proj p)
        {
            Player owner = p.Host.Player;
            if (owner.dead || PlayerHealth.For(owner).Dead || !PlayerStats.Of(owner).Flag("hasTitaniumStormBuff"))
            {
                p.Kill();
                return;
            }
            if (p.FrameCounter == 0)
            {
                p.FrameCounter = 1;
                p.Frame = Random.Range(0, Frames);
                p.Rotation = Random.value * Mathf.PI * 2f;
            }
            p.Rotation += Mathf.PI / 200f;
            int index = 0, total = 0;
            foreach (Proj o in p.Host.All)
            {
                if (!o.Active || o.Type != p.Type) continue;
                if (o == p) index = total;
                total++;
            }
            float f = ((float)index / total + TerraPlayerState.For(owner).MiscCounter / 300f * 6f) * Mathf.PI * 2f;
            float radius = 24f + total * 6f;
            p.Center += p.OwnerBody.Velocity;
            p.LocalAi[0] = Mathf.Sin(f);
            Vector2 want = p.OwnerBody.Center + new Vector2(Mathf.Cos(f), Mathf.Sin(f) * 0.05f) * radius;
            p.Center = Vector2.Lerp(p.Center, want, 0.3f);
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string tex = p.Def.Texture;
            Vector2 full = Textures.Size(tex);
            int fw = (int)full.x / Frames;
            string el = Textures.Element(tex, new RectInt(fw * Mathf.Clamp(p.Frame, 0, Frames - 1), 0, fw, (int)full.y));
            var size = new Vector2(fw, full.y);
            float a = ProjectileHost.FrameCount / 60f * 8f + p.Serial;
            Vector2 at = p.Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 4f;
            g.Sprite(el, at, size, size / 2f, p.Rotation, p.Scale, false, ProjDraw.Opacity(p));
        }
    }
}
