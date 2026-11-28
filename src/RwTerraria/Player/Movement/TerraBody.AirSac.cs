using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 气囊：优先消耗的五向空中跳跃。
    internal sealed partial class TerraBody
    {
        private const float GasJumpSpeed = 11.5f;
        private int _gasLeft;
        private int _gasFrames;

        private void StartGasJump(in Controls c)
        {
            int x = (c.Right ? 1 : 0) - (c.Left ? 1 : 0);
            Vector2 direction = new Vector2(x, x == 0 || c.Up ? -1f : 0f).normalized;
            if (_vel.y > 0f) _vel.y = 0f;
            if (x != 0 && _vel.x * x < 0f) _vel.x = 0f;
            float along = Vector2.Dot(_vel, direction);
            if (along < GasJumpSpeed) _vel += direction * (GasJumpSpeed - along);
            _gasLeft--;
            _gasFrames = 20;
            TerraPlayerState.For(_p).GasFlame = 14;
            _jump = 0;
            _fallStart = TerraCollision.Cell(_pos.y);
            RwLanding.Cancel(_p);
            _releaseJump = false;
            _doing = ExtraJump.None;
            if (x != 0 && !TerraPlayerState.For(_p).LockDirection) _dir = x;
            TerraPlayerState.For(_p).GasExhaust = new Vector2(-direction.x * _dir, -direction.y);
            _p.room.PlaySound(SoundID.Cyan_Lizard_Medium_Jump, _p.mainBodyChunk);
            _p.room.InGameNoise(new global::Noise.InGameNoise(_p.mainBodyChunk.pos, 500f, _p, 1f));
            Vector2 center = RealPos + new Vector2(W * 0.5f, H * 0.5f);
            Vector2 exhaust = new Vector2(-direction.x, _mirrored ? direction.y : -direction.y);
            for (int i = 0; i < 12; i++)
            {
                TerraDust d = Fx.NewDustDirect(center + exhaust * 10f, 6, 6, 31,
                    exhaust.x * 5f, exhaust.y * 5f, 80, new Color(0.05f, 0.8f, 0.85f), 1.2f);
                d.NoGravity = true;
                d.Velocity = exhaust * Random.Range(3f, 7f) + Random.insideUnitCircle * 2f;
            }
        }
    }
}
