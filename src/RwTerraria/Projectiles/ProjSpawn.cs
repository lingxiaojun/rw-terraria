namespace RwTerraria.Projectiles
{
    /// <summary>按类型的通用初始化：aiStyle 1 速度压到 16 以内、部分类型的 timeLeft。</summary>
    internal static class ProjSpawn
    {
        internal static void Apply(Proj p)
        {
            if (p.Def.AiStyle == 1)
                while (p.Velocity.x >= 16f || p.Velocity.x <= -16f || p.Velocity.y >= 16f || p.Velocity.y < -16f) p.Velocity *= 0.97f;
            switch (p.Type)
            {
                case 28: case 519: case 30: case 37: case 397:
                    p.TimeLeft = 180;
                    break;
                case 1086: case 1087: case 29: case 470:
                    p.TimeLeft = 300;
                    break;
            }
        }
    }
}
