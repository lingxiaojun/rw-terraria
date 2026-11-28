using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 装备引起的移动粒子；可能处于重力镜像中，一律按真实坐标与 gravDir 生成。
    internal sealed partial class TerraBody
    {
        private int _bootFxTick = int.MinValue;
        private bool _sailDash;
        private int _runSoundDelay;

        private void Sound(Audio.TerraSoundStyle s) => Audio.TerraSound.Play(s, _room, TerraScale.ToRoom(RealPos, RealTiles.HeightPx * TerraScale.Px));

        private void Sound(int type, int style = 1) => Audio.TerraSound.Play(type, _room, TerraScale.ToRoom(RealPos, RealTiles.HeightPx * TerraScale.Px), style);

        private Vector2 RealVel => _mirrored ? new Vector2(_vel.x, -_vel.y) : _vel;
        private TileFeedback Fx => TileFeedback.For(_room);

        private void RefreshBootFx()
        {
            if (_bootFxTick == TerraInput.Ticks) return;
            _bootFxTick = TerraInput.Ticks;
            _sailDash = false;
            PlayerInventory inv = PlayerInventory.For(_p);
            for (int i = 0; i < inv.Accessories.Length; i++)
            {
                VanillaDataSys.ItemDef d = inv.Accessories[i]?.Def;
                if (d == null || !d.Accessory || !PlayerStats.AccessorySlotUsable(_p, i) || !_stats.Grants(d)) continue;
                BootVisual(d.Type);
            }
        }

        private void BootVisual(int type)
        {
            switch (type)
            {
                case 54: _sailDash = false; return;
                case 3200: _sailDash = true; return;
            }
        }

        // 要每帧最先调用：粉尘读的是这时的玩家速度。
        private void MoveFxFrame()
        {
            TerraDust.PlayerVel = RealVel;
            TerraDust.PlayerWet = _wet;
            if (_runSoundDelay > 0) _runSoundDelay--;
            RefreshBootFx();
        }

        private void SpawnFastRunParticles()
        {
            RefreshBootFx();
            if (_runSoundDelay == 0 && _vel.y == 0f)
            {
                Sound(Audio.TerraSoundID.Run, -1);
                _runSoundDelay = 9;
            }
            Vector2 p = RealPos, v = RealVel;
            TileFeedback fx = Fx;
            int num = _gravDir == -1 ? -H : 0;
            var foot = new Vector2(p.x - 4f, p.y + H + num);
            if (_sailDash)
            {
                for (int i = 0; i < 4; i++)
                {
                    TerraDust d = fx.NewDustDirect(new Vector2(p.x - 4f, p.y), W + 8, H, 253, -v.x * 0.5f, v.y * 0.5f, 100, default, 1.5f);
                    d.NoGravity = true;
                    d.Velocity *= 0.2f;
                    d.Scale += Random.Range(-5, 3) * 0.1f;
                }
            }
            else
            {
                TerraDust d = fx.NewDustDirect(foot, W + 8, 4, 16, -v.x * 0.5f, v.y * 0.5f, 50, default, 1.5f);
                d.Velocity *= 0.2f;
            }
        }

        private void DoubleJumpStartFx(ExtraJump k)
        {
            if (k == ExtraJump.Sandstorm || k == ExtraJump.Blizzard) return;
            Vector2 p = RealPos, v = RealVel;
            TileFeedback fx = Fx;
            int num = _gravDir == -1 ? 0 : H;
            bool fart = k == ExtraJump.Fart;
            if (k == ExtraJump.Sail)
            {
                for (int l = 0; l < 30; l++)
                {
                    TerraDust d = fx.NewDustDirect(new Vector2(p.x, p.y + num), W, 12, 253, v.x * 0.3f, v.y * 0.3f, 100, default, 1.5f);
                    d.Velocity.x += (l % 2 == 0 ? 1f : -1f) * Random.Range(30, 71) * 0.1f;
                    d.Velocity.y += Random.Range(-10, 31) * 0.1f;
                    d.NoGravity = true;
                    d.Scale += Random.Range(-10, 41) * 0.01f;
                    d.Velocity *= d.Scale * 0.7f;
                }
                return;
            }
            for (int i = 0; i < 10; i++)
            {
                TerraDust d = fx.NewDustDirect(new Vector2(p.x - 34f, p.y + num - 16f), 102, 32, fart ? 188 : 16, -v.x * 0.5f, v.y * 0.5f, 100, default, 1.5f);
                d.Velocity.x = d.Velocity.x * 0.5f - v.x * 0.1f;
                d.Velocity.y = d.Velocity.y * 0.5f - v.y * 0.3f;
            }
            TerraGore gore = TerraGore.For(_room);
            float y = p.y + num - 16f;
            for (int i = 0; i < 3; i++)
            {
                float x = i == 0 ? p.x + W / 2 - 16f : i == 1 ? p.x - 36f : p.x + W + 4f;
                TerraGore.Smoke g = gore.NewGore(new Vector2(x, y), -v, (fart ? 435 : 11) + Random.Range(0, 3));
                g.Velocity = new Vector2(g.Velocity.x * 0.1f - v.x * 0.1f, g.Velocity.y * 0.1f - v.y * 0.05f);
            }
        }

        private void RocketVisuals(int rocket)
        {
            Vector2 p = RealPos, v = RealVel;
            int top = (_gravDir == -1f ? 4 : H) - 10;
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? 2 : -2;
                float x = (i == 0 ? p.x - 4f : p.x + W - 4f) - (_dir == -1 ? 4f : 0f);
                TerraDust d = Fx.NewDustDirect(new Vector2(x, p.y + top), 8, 8, 6, 0f, 0f, 100, default, 2.5f);
                d.NoGravity = rocket == 1;
                d.Velocity += new Vector2(-side - v.x * 0.3f, 2f * _gravDir - v.y * 0.3f);
                if (rocket == 2) d.Velocity *= 0.1f;
            }
        }

        private void DoubleJumpVisuals()
        {
            Vector2 p = RealPos, v = RealVel;
            float gd = _gravDir;
            bool rising = gd == 1f && v.y < 0f || gd == -1f && v.y > 0f;
            TileFeedback fx = Fx;
            if (Doing(ExtraJump.Cloud) && (CanJump(ExtraJump.Sandstorm) || !HasJump(ExtraJump.Sandstorm)) && rising)
            {
                int num = gd == -1f ? -6 : H;
                TerraDust d = fx.NewDustDirect(new Vector2(p.x - 4f, p.y + num), W + 8, 4, 16, -v.x * 0.5f, v.y * 0.5f, 100, default, 1.5f);
                d.Velocity.x = d.Velocity.x * 0.5f - v.x * 0.1f;
                d.Velocity.y = d.Velocity.y * 0.5f - v.y * 0.3f;
            }
            if (Doing(ExtraJump.Sandstorm) && rising)
            {
                int num = gd == -1f ? -6 : H;
                float k = (_jump / 75f + 1f) / 2f;
                for (int i = 0; i < 3; i++)
                {
                    TerraDust d = fx.NewDustDirect(new Vector2(p.x, p.y + num / 2), W, 32, 124, v.x * 0.3f, v.y * 0.3f, 150, default, k);
                    d.Velocity *= 0.5f * k;
                    d.FadeIn = 1.5f * k;
                }
                _sandStorm = true;
                if (_miscCounter % 3 == 0)
                {
                    TerraGore.Smoke g = TerraGore.For(_room).NewGore(new Vector2(p.x + W / 2 - 18f, p.y + num / 2), -v, 220 + Random.Range(0, 3), k);
                    g.Velocity = v * 0.3f * k;
                    g.Alpha = 100;
                }
            }
            if (Doing(ExtraJump.Fart) && rising)
            {
                int num = gd == -1f ? -6 : H;
                TerraDust d = fx.NewDustDirect(new Vector2(p.x - 4f, p.y + num), W + 8, 4, 188, -v.x * 0.5f, v.y * 0.5f, 100, default, 1.5f);
                d.Velocity.x = d.Velocity.x * 0.5f - v.x * 0.1f;
                d.Velocity.y = d.Velocity.y * 0.5f - v.y * 0.3f;
                d.Velocity *= 0.5f;
            }
            if (Doing(ExtraJump.Blizzard) && rising)
            {
                int num = gd == -1f ? 6 : H - 6;
                for (int i = 0; i < 2; i++)
                {
                    TerraDust d = fx.NewDustDirect(new Vector2(p.x, p.y + num), W, 12, 76, v.x * 0.3f, v.y * 0.3f);
                    d.Velocity = d.Velocity * 0.1f + v * (i == 0 ? 0.03f : -0.03f) - v * 0.1f;
                    d.NoGravity = d.NoLight = true;
                }
                for (int i = 0; i < 3; i++)
                {
                    TerraDust d = fx.NewDustDirect(new Vector2(p.x, p.y + num), W, 12, 76, v.x * 0.3f, v.y * 0.3f);
                    d.FadeIn = 1.5f;
                    d.Velocity = d.Velocity * 0.6f + v * 0.8f;
                    d.NoGravity = d.NoLight = true;
                }
                for (int i = 0; i < 3; i++)
                {
                    TerraDust d = fx.NewDustDirect(new Vector2(p.x, p.y + num), W, 12, 76, v.x * 0.3f, v.y * 0.3f);
                    d.FadeIn = 1.5f;
                    d.Velocity = d.Velocity * 0.6f - v * 0.8f;
                    d.NoGravity = d.NoLight = true;
                }
            }
            if (Doing(ExtraJump.Sail) && (gd == 1f && v.y < 1f || gd == -1f && v.y > 1f))
            {
                int n = _jump > 0 ? 2 : 1, num = gd == -1f ? 6 : H - 6;
                for (int j = 0; j < n; j++)
                {
                    TerraDust d = fx.NewDustDirect(new Vector2(p.x, p.y + num), W, 12, 253, v.x * 0.3f, v.y * 0.3f, 100, default, 1.5f);
                    d.Scale += Random.Range(-5, 3) * 0.1f;
                    if (_jump <= 0) d.Scale *= 0.8f;
                    else d.Velocity -= v / 5f;
                    d.NoGravity = true;
                }
            }
        }

        private void WallslideDust()
        {
            Vector2 p = RealPos;
            var at = new Vector2(p.x + W / 2 + (W / 2 - 4) * _slideDir, p.y + H / 2 + (H / 2 - 4) * _gravDir);
            if (_slideDir < 0) at.x -= 10f;
            if (_gravDir < 0) at.y -= 12f;
            TerraDust d = Fx.NewDustDirect(at, 8, 8, 31);
            d.Velocity *= 0.1f;
            d.Scale *= 1.2f;
            d.NoGravity = true;
        }
    }
}
