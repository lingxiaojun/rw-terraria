using System;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    internal sealed class CreatureBuffs
    {
        internal const int MaxBuffs = 20;

        internal const int Poisoned = 20, OnFire = 24, Slow = 32, Frozen = 47, Webbed = 149;

        private readonly CreatureHealth _h;
        internal readonly int[] Type = new int[MaxBuffs], Time = new int[MaxBuffs];

        internal bool Poison, Fire, Slowed, Web;

        private int _lifeRegen, _lifeRegenCount;

        internal CreatureBuffs(CreatureHealth h) => _h = h;

        internal bool Any
        {
            get
            {
                for (int i = 0; i < MaxBuffs; i++) if (Type[i] > 0) return true;
                return false;
            }
        }

        internal static bool IsDebuff(int type) => type > 0 && (VanillaDataSys.EquipData.Buff(type)?.Debuff ?? false);

        internal int Find(int type)
        {
            if (_h.IsImmune(type)) return -1;
            for (int i = 0; i < MaxBuffs; i++) if (Time[i] >= 1 && Type[i] == type) return i;
            return -1;
        }

        internal bool Has(int type) => Find(type) >= 0;

        internal bool Add(int type, int time)
        {
            if (type <= 0 || time <= 0 || _h.IsImmune(type)) return false;
            int slot = -1;
            for (int i = 0; i < MaxBuffs; i++)
            {
                if (Type[i] != type) continue;
                if (Time[i] >= time) return false;
                slot = i;
                break;
            }
            while (slot == -1)
            {
                int replace = -1;
                for (int j = 0; j < MaxBuffs; j++)
                    if (!IsDebuff(Type[j])) { replace = j; break; }
                if (replace == -1) return false;
                for (int k = replace; k < MaxBuffs; k++)
                    if (Type[k] == 0) { slot = k; break; }
                if (slot == -1) Delete(replace);
            }
            Type[slot] = type;
            Time[slot] = time;
            return true;
        }

        internal void Clear()
        {
            Array.Clear(Type, 0, MaxBuffs);
            Array.Clear(Time, 0, MaxBuffs);
            _lifeRegenCount = 0;
        }

        private void Delete(int index)
        {
            Time[index] = 0;
            Type[index] = 0;
            for (int i = 0; i < MaxBuffs - 1; i++)
            {
                if (Time[i] != 0 && Type[i] != 0) continue;
                for (int j = i + 1; j < MaxBuffs; j++)
                {
                    Time[j - 1] = Time[j];
                    Type[j - 1] = Type[j];
                    Time[j] = 0;
                    Type[j] = 0;
                }
            }
        }

        internal void Frame()
        {
            ResetFlags();
            SetFlags();
            for (int i = 0; i < MaxBuffs; i++)
                if (Type[i] > 0 && Time[i] <= 0) Delete(i);
            ApplyDots();
            Creature c = _h.Owner;
            if (c != null && c.room != null && !c.inShortcut && !_h.Dead) Vfx(c);
        }

        private void ResetFlags()
        {
            _lifeRegen = 0;
            Poison = Fire = Slowed = Web = false;
        }

        private void SetFlags()
        {
            for (int i = 0; i < MaxBuffs; i++)
            {
                if (Type[i] <= 0 || Time[i] <= 0) continue;
                Time[i]--;
                switch (Type[i])
                {
                    case Poisoned: Poison = true; break;
                    case OnFire: Fire = true; break;
                    case Slow: Slowed = true; break;
                    case Webbed: Web = true; break;
                }
            }
        }

        private void Lose(int regen, ref int perTick, int minPerTick)
        {
            if (_lifeRegen > 0) _lifeRegen = 0;
            _lifeRegen -= regen;
            if (perTick < minPerTick) perTick = minPerTick;
        }

        private void ApplyDots()
        {
            if (_h.DontTakeDamage || _h.Dead) return;
            int num = -1;
            if (Poison) Lose(12, ref num, 0);
            if (Fire) Lose(8, ref num, 0);
            if (_lifeRegen <= -240 && num < 2) num = 2;
            _lifeRegenCount += _lifeRegen;
            while (_lifeRegenCount >= 120)
            {
                _lifeRegenCount -= 120;
                if (_h.Life < _h.LifeMax) _h.Life++;
            }
            int chunk = num > 0 ? num : 1;
            while (_lifeRegenCount <= -120 * chunk && !_h.Dead)
            {
                _lifeRegenCount += 120 * chunk;
                _h.HurtByDebuff(chunk);
                if (_h.LastAttacker?.realizedCreature is Player p && PlayerSys.TerraPlayers.IsTerra(p) && _h.Owner != null) PlayerSys.PlayerSocial.Harm(p, _h.Owner, chunk);
            }
        }

        private const float BossSlowShare = 1f / 3f;

        internal void Physics(Creature c)
        {
            if (Web)
            {
                c.stun = Mathf.Max(c.stun, 2);
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    ch.vel.x *= 0.2f;
                    if (ch.vel.y > 0f) ch.vel.y *= 0.5f;
                }
            }
            else
            {
                float k = Mathf.Min(Slowed ? 0.85f : 1f, Projectiles.PoisonNeedle.Slow(c));
                if (_h.Boss) k = 1f - (1f - k) * BossSlowShare;
                if (k < 1f)
                    foreach (BodyChunk ch in c.bodyChunks)
                    {
                        ch.vel.x *= k;
                        if (ch.vel.y > 0f) ch.vel.y *= k;
                    }
            }
        }

        private static Vector2 TerraVel(Creature c)
        {
            Vector2 v = c.mainBodyChunk.vel / (TerraScale.Px * TerraScale.FramesPerTick);
            return new Vector2(v.x, -v.y);
        }

        private void Vfx(Creature c)
        {
            Room room = c.room;
            Rect r = _h.TerraRect();
            Vector2 pos = r.position, vel = TerraVel(c);
            int w = (int)r.width, hh = (int)r.height;
            TileFeedback fx = TileFeedback.For(room);
            var big = new Vector2(pos.x - 2f, pos.y - 2f);
            var light = new Vector2(r.x, r.y + 16f);
            if (Poison && UnityEngine.Random.Range(0, 30) == 0)
            {
                TerraDust d = fx.NewDustDirect(pos, w, hh, 46, 0f, 0f, 120, default, 0.2f);
                d.NoGravity = true;
                d.FadeIn = 1.9f;
            }
            if (Fire) FireDust(fx, big, w, hh, vel, light, room);
            if (Web && UnityEngine.Random.Range(0, 20) == 0) fx.NewDustDirect(pos, w, hh, 30, 0f, 0f, 0, default, 0.8f).Velocity *= 0.2f;
        }

        private static void FireDust(TileFeedback fx, Vector2 at, int w, int h, Vector2 vel, Vector2 light, Room room)
        {
            if (UnityEngine.Random.Range(0, 4) < 3)
            {
                TerraDust d = fx.NewDustDirect(at, w + 4, h + 4, 6, vel.x * 0.4f, vel.y * 0.4f, 100, default, 3.5f);
                d.NoGravity = true;
                d.Velocity *= 1.8f;
                d.Velocity.y -= 0.5f;
                if (UnityEngine.Random.Range(0, 4) == 0) { d.NoGravity = false; d.Scale *= 0.5f; }
            }
            TerraLights.Add(room, light, 1f, 0.3f, 0.1f);
        }

        internal bool Tint(out Color m)
        {
            float r = 1f, g = 1f, b = 1f;
            if (Poison) { r *= 0.65f; b *= 0.75f; }
            m = new Color(r, g, b, 1f);
            return r < 1f || g < 1f || b < 1f;
        }
    }
}
