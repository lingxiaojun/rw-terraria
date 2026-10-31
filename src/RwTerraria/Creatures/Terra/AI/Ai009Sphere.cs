using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 弹体怪：第一帧瞄准最近玩家，之后直线穿墙飞行，出房间消失。
    [NpcAiStyle(9)]
    internal sealed class Ai009Sphere : NpcAi
    {
        internal override void AI(TerraCreature n)
        {
            var data = n.AiData;
            if (n.LocalAi[0] == 0f)
            {
                n.LocalAi[0] = 1f;
                n.TargetClosest();
                if (n.Target != null)
                {
                    Vector2 d = PlayerSys.PlayerBody.For(n.Target).Center - n.Center;
                    float len = d.magnitude;
                    n.Velocity = d * (ContentDb.Float(data, "speed", 6f) / (len <= 0f ? 1f : len));
                }
            }
            int dust = ContentDb.Int(data, "dust", -1);
            if (dust >= 0)
            {
                TileFeedback fx = TileFeedback.For(n.room);
                for (int k = 0; k < 2; k++)
                    for (int i = 0; i < 3; i++)
                    {
                        TerraDust d = fx.NewDustDirect(n.Position + new Vector2(2f, 2f), n.Width - 4, n.Height - 4, dust, 0f, 0f, 100, default, 1.2f);
                        d.NoGravity = true;
                        d.Velocity = d.Velocity * 0.1f + n.Velocity * 0.5f;
                        d.Position -= n.Velocity / 3f * k;
                    }
                if (Random.Range(0, 5) == 0)
                {
                    TerraDust d = fx.NewDustDirect(n.Position + new Vector2(2f, 2f), n.Width - 4, n.Height - 4, dust, 0f, 0f, 100, default, 0.6f);
                    d.Velocity = d.Velocity * 0.25f + n.Velocity * 0.5f;
                }
            }
            n.Rotation += 0.4f * n.Direction;
            float w = n.Tiles.Grid.Width * 16f;
            if (n.Position.x + n.Width < -64f || n.Position.x > w + 64f || n.Position.y + n.Height < -64f) n.Die();
        }
    }
}
