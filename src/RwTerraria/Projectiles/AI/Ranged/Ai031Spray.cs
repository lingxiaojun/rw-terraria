namespace RwTerraria.Projectiles
{
    /// <summary>环境改造枪的喷流：不可见，射程内只对腐化生效。</summary>
    [AiStyle(31)]
    internal sealed class Ai031Spray : ProjAi
    {
        private const int Dust = 110;

        internal override void AI(Proj p)
        {
            if (p.Item?.Type == Items.RwItems.RotSprayer)
            {
                if (p.Ai[0] * p.Velocity.magnitude > WorldSys.RotGrowth.Tuning("range") * 20f / Core.TerraScale.Px) { p.Kill(); return; }
                UnityEngine.Vector2 at = p.Host.ToRoom(p.Center);
                WorldSys.RotGrowth.Spray(p.Room, at);
                Combat.LongLegs.Spray(p.Host.Player, p.Room, p.Box, p.Host.RoomH);
                Bosses.SsRot.RotBoss.Spray(p.Room, at);
            }
            if (p.TimeLeft > 133) p.TimeLeft = 133;
            float n = p.Ai[0]++;
            if (n > 7f)
            {
                float scale = n < 12f ? (n - 7f) * 0.2f : 1f;
                var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, Dust, p.Velocity.x * 0.2f, p.Velocity.y * 0.2f, 100);
                d.NoGravity = true;
                d.Scale *= 1.75f * scale;
                d.Velocity *= 2f;
            }
            p.Rotation += 0.3f * p.Direction;
        }
    }
}
