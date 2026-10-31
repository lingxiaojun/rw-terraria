using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 装备引起的移动粒子：跑步靴、多段跳、火箭靴、翅膀、冲刺、滑墙。
    // 在移动帧里调用（可能处于重力镜像中），一律按真实坐标与 gravDir 生成。
    internal sealed partial class TerraBody
    {
        private int _bootFxTick = int.MinValue, _vanityRocket;
        private bool _sailDash, _fairyBoots, _shadowRocket;
        private int _runSoundDelay;

        private void Sound(Audio.TerraSoundStyle s) => Audio.TerraSound.Play(s, _room, TerraScale.ToRoom(RealPos, RealTiles.HeightPx * TerraScale.Px));

        private void Sound(int type, int style = 1) => Audio.TerraSound.Play(type, _room, TerraScale.ToRoom(RealPos, RealTiles.HeightPx * TerraScale.Px), style);

        private Vector2 RealVel => _mirrored ? new Vector2(_vel.x, -_vel.y) : _vel;
        private TileFeedback Fx => TileFeedback.For(_room);
        private bool NoWingLight => _stats.WingsLogic != _visWings;

        private void RefreshBootFx()
        {
            if (_bootFxTick == TerraInput.Ticks) return;
            _bootFxTick = TerraInput.Ticks;
            _vanityRocket = 0;
            _sailDash = _fairyBoots = _shadowRocket = false;
            PlayerInventory inv = PlayerInventory.For(_p);
            for (int i = 0; i < inv.Accessories.Length; i++)
            {
                VanillaDataSys.ItemDef d = inv.Accessories[i]?.Def;
                if (d == null || !d.Accessory || !PlayerStats.AccessorySlotUsable(_p, i)) continue;
                if (d.ExpertOnly && !_stats.Expert && d.EquipType != PlayerStats.EocShield) continue;
                BootVisual(d.Type);
            }
            int head = inv.Armor[0]?.Def?.HeadSlot ?? -1, body = inv.Armor[1]?.Def?.BodySlot ?? -1, legs = inv.Armor[2]?.Def?.LegSlot ?? -1;
            _shadowRocket = head == 5 && body == 5 && legs == 5;
            if (Ridden != null) _vanityRocket = 0;
        }

        private void BootVisual(int type)
        {
            switch (type)
            {
                case 128: _vanityRocket = 1; return;
                case 54: CancelBootRun(); return;
                case 405:
                case 898: CancelBootRun(); _vanityRocket = 2; return;
                case 3200:
                case 3990: CancelBootRun(); _sailDash = true; return;
                case 3993: CancelBootRun(); _fairyBoots = true; _vanityRocket = 2; return;
            }
        }

        private void CancelBootRun() => _sailDash = _fairyBoots = false;

        // 每帧最先调用：粉尘读的玩家速度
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
            else if (_fairyBoots)
            {
                int type = FairyDust();
                for (int k = 1; k < 3; k++)
                {
                    TerraDust d = fx.NewDustDirect(foot, W + 8, 4, type, -v.x * 0.5f, v.y * 0.5f, 0, default, k == 2 ? 1f : 1.5f);
                    d.Velocity *= 1.5f;
                    if (k == 2) d.Position += d.Velocity;
                    d.NoGravity = true;
                    d.NoLightEmittance = true;
                }
            }
            else
            {
                TerraDust d = fx.NewDustDirect(foot, W + 8, 4, 16, -v.x * 0.5f, v.y * 0.5f, 50, default, 1.5f);
                d.Velocity *= 0.2f;
            }
        }

        private static int FairyDust()
        {
            switch (Random.Range(0, 6))
            {
                case 3: return 242;
                case 4: return 64;
                case 5: return 63;
                default: return 61;
            }
        }

        private void DoubleJumpStartFx(bool cloud, bool sail, bool fart)
        {
            Vector2 p = RealPos, v = RealVel;
            TileFeedback fx = Fx;
            int num = _gravDir == -1 ? 0 : H;
            if (sail)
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
            if (!cloud && !fart) return;
            for (int i = 0; i < 10; i++)
            {
                TerraDust d = fx.NewDustDirect(new Vector2(p.x - 34f, p.y + num - 16f), 102, 32, cloud ? 16 : 188, -v.x * 0.5f, v.y * 0.5f, 100, default, 1.5f);
                d.Velocity.x = d.Velocity.x * 0.5f - v.x * 0.1f;
                d.Velocity.y = d.Velocity.y * 0.5f - v.y * 0.3f;
            }
            TerraGore gore = TerraGore.For(_room);
            float y = p.y + num - 16f;
            int first = cloud ? 11 : 435;
            for (int i = 0; i < 3; i++)
            {
                float x = i == 0 ? p.x + W / 2 - 16f : i == 1 ? p.x - 36f : p.x + W + 4f;
                TerraGore.Smoke g = gore.NewGore(new Vector2(x, y), -v, first + Random.Range(0, 3));
                g.Velocity = new Vector2(g.Velocity.x * 0.1f - v.x * 0.1f, g.Velocity.y * 0.1f - v.y * 0.05f);
            }
        }

        private void DoubleJumpVisuals()
        {
            Vector2 p = RealPos, v = RealVel;
            float gd = _gravDir;
            bool rising = gd == 1f && v.y < 0f || gd == -1f && v.y > 0f;
            TileFeedback fx = Fx;
            if (_doingCloud && _stats.JumpCloud && !_canCloud && rising)
            {
                int num = gd == -1f ? -6 : H;
                TerraDust d = fx.NewDustDirect(new Vector2(p.x - 4f, p.y + num), W + 8, 4, 16, -v.x * 0.5f, v.y * 0.5f, 100, default, 1.5f);
                d.Velocity.x = d.Velocity.x * 0.5f - v.x * 0.1f;
                d.Velocity.y = d.Velocity.y * 0.5f - v.y * 0.3f;
            }
            if (_doingFart && _stats.JumpFart && !_canFart && rising)
            {
                int num = gd == -1f ? -6 : H;
                TerraDust d = fx.NewDustDirect(new Vector2(p.x - 4f, p.y + num), W + 8, 4, 188, -v.x * 0.5f, v.y * 0.5f, 100, default, 1.5f);
                d.Velocity.x = d.Velocity.x * 0.5f - v.x * 0.1f;
                d.Velocity.y = d.Velocity.y * 0.5f - v.y * 0.3f;
                d.Velocity *= 0.5f;
            }
            if (_doingSail && _stats.JumpSail && !_canSail && (gd == 1f && v.y < 1f || gd == -1f && v.y > 1f))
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

        private void RocketBootVisuals()
        {
            RefreshBootFx();
            if (_vanityRocket == 0) return;
            Vector2 p = RealPos, v = RealVel;
            float gd = _gravDir;
            int num = gd == -1f ? 4 : H;
            TileFeedback fx = Fx;
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? 2 : -2;
                var r = new Vector2(i == 0 ? (int)p.x - 4 : (int)p.x + W - 4, (int)p.y + num - 10);
                if (_dir == -1) r.x -= 4f;
                int type = 6, alpha = 100;
                float scale = 2.5f;
                var push = new Vector2(-side - v.x * 0.3f, 2f * gd - v.y * 0.3f);
                TerraDust d;
                switch (_vanityRocket)
                {
                    case 1:
                        if (_shadowRocket) { type = 27; scale = 1.5f; }
                        break;
                    case 2:
                        if (_fairyBoots) { type = FairyDust(); scale = 2f; alpha = 120; }
                        else { type = 16; scale = 1.5f; alpha = 20; }
                        break;
                }
                d = fx.NewDustDirect(r, 8, 8, type, 0f, 0f, alpha, default, scale);
                d.Velocity += push;
                switch (_vanityRocket)
                {
                    case 1: d.NoGravity = true; break;
                    case 2: d.Velocity *= 0.1f; break;
                }
                if (_fairyBoots)
                {
                    d.NoGravity = true;
                    d.NoLightEmittance = true;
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

        private void DashTrailDust(int dash)
        {
            if (dash != 1) return;
            Vector2 p = RealPos, v = RealVel;
            float k = H / 42, top = 4f * k;
            int h = (int)(16f * k);
            for (int i = 0; i < 2; i++)
            {
                TerraDust d = v.y != 0f
                    ? Fx.NewDustDirect(new Vector2(p.x, p.y + H / 2 - top * 2f), W, h, 31, 0f, 0f, 100, default, 1.4f)
                    : Fx.NewDustDirect(new Vector2(p.x, p.y + H - top), W, h / 2, 31, 0f, 0f, 100, default, 1.4f);
                d.Velocity *= 0.1f;
                d.Scale *= 1f + Random.Range(0, 20) * 0.01f;
            }
        }

        private void DashStartFx(int dash)
        {
            if (dash != 1) return;
            Vector2 p = RealPos;
            for (int i = 0; i < 20; i++)
            {
                TerraDust d = Fx.NewDustDirect(p, W, H, 31, 0f, 0f, 100, default, 2f);
                d.Position += new Vector2(Random.Range(-5, 6), Random.Range(-5, 6));
                d.LastPos = d.Position;
                d.Velocity *= 0.2f;
                d.Scale *= 1f + Random.Range(0, 20) * 0.01f;
            }
            TerraGore gore = TerraGore.For(_room);
            for (int i = 0; i < 2; i++)
            {
                TerraGore.Smoke g = gore.NewGore(new Vector2(p.x + W / 2 - 24f, p.y + H / 2 - (i == 0 ? 34f : 14f)), Vector2.zero, Random.Range(61, 64));
                g.Velocity = new Vector2(Random.Range(-50, 51) * 0.01f, Random.Range(-50, 51) * 0.01f) * 0.4f;
            }
        }
    }
}
