using System;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>生物身上的增益格。</summary>
    internal sealed class CreatureBuffs
    {
        internal const int MaxBuffs = 20;

        internal const int Poisoned = 20, OnFire = 24, Bleeding = 30, Confused = 31, Slow = 32, CursedInferno = 39,
            Frozen = 47, Venom = 70, Midas = 72, Slimed = 137, Webbed = 149, ShadowFlame = 153, OnFire3 = 323;

        private readonly CreatureHealth _h;
        internal readonly int[] Type = new int[MaxBuffs], Time = new int[MaxBuffs];

        internal bool Poison, Bleed, Fire, Fire2, Fire3, Venomed, Shadowflamed, Gold, Confuse, Slimy, Slowed, Freeze, Web;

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

        internal int TimeLeft(int type)
        {
            int i = Find(type);
            return i < 0 ? 0 : Time[i];
        }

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

        internal void Remove(int type)
        {
            for (int i = 0; i < MaxBuffs; i++)
                if (Type[i] == type) { Delete(i); return; }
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
            SetFlags(true);
            for (int i = 0; i < MaxBuffs; i++)
                if (Type[i] > 0 && Time[i] <= 0) Delete(i);
            ApplyDots();
            Creature c = _h.Owner;
            if (c != null && c.room != null && !c.inShortcut && !_h.Dead) Vfx(c);
        }

        private void ResetFlags()
        {
            _lifeRegen = 0;
            Poison = Bleed = Fire = Fire2 = Fire3 = Venomed = Shadowflamed = Gold = Confuse = Slimy = Slowed = Freeze = Web = false;
        }

        internal void SetFlags(bool lowerTime)
        {
            for (int i = 0; i < MaxBuffs; i++)
            {
                if (Type[i] <= 0 || Time[i] <= 0) continue;
                if (lowerTime) Time[i]--;
                switch (Type[i])
                {
                    case Poisoned: Poison = true; break;
                    case Bleeding: Bleed = true; break;
                    case Venom: Venomed = true; break;
                    case OnFire: Fire = true; break;
                    case Midas: Gold = true; break;
                    case Confused: Confuse = true; break;
                    case CursedInferno: Fire2 = true; break;
                    case Slimed: Slimy = true; break;
                    case ShadowFlame: Shadowflamed = true; break;
                    case OnFire3: Fire3 = true; break;
                    case Slow: Slowed = true; break;
                    case Frozen: Freeze = true; break;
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
            if (Bleed) Lose(24, ref num, 4);
            if (Fire) Lose(Slimy ? 16 : 8, ref num, 0);
            if (Fire3) Lose(Slimy ? 60 : 30, ref num, 5);
            if (Fire2) Lose(Slimy ? 96 : 48, ref num, 10);
            if (Venomed) Lose(60, ref num, 15);
            if (Shadowflamed) Lose(Slimy ? 60 : 30, ref num, 5);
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
            }
        }

        internal void Physics(Creature c)
        {
            if (Freeze || Web)
            {
                c.stun = Mathf.Max(c.stun, 2);
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    ch.vel.x *= Web ? 0.2f : 0.5f;
                    if (ch.vel.y > 0f) ch.vel.y *= 0.5f;
                }
            }
            else
            {
                float k = Mathf.Min(Slowed ? 0.85f : 1f, Projectiles.Blowgun.Slow(c));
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
            if (Venomed && UnityEngine.Random.Range(0, 10) == 0)
            {
                TerraDust d = fx.NewDustDirect(pos, w, hh, 171, 0f, 0f, 100, default, 0.5f);
                d.NoGravity = true;
                d.FadeIn = 1.5f;
            }
            if (Bleed && UnityEngine.Random.Range(0, 2) == 0)
            {
                TerraDust d = fx.NewDustDirect(pos, w, hh, 5);
                d.Velocity.y += 0.5f;
                d.Velocity *= 0.35f;
            }
            if (Shadowflamed && UnityEngine.Random.Range(0, 5) < 4)
            {
                TerraDust d = fx.NewDustDirect(big, w + 4, hh + 4, 27, vel.x * 0.4f, vel.y * 0.4f, 180, default, 1.95f);
                d.NoGravity = true;
                d.Velocity *= 0.75f;
                d.Velocity.x *= 0.75f;
                d.Velocity.y -= 1f;
                if (UnityEngine.Random.Range(0, 4) == 0) { d.NoGravity = false; d.Scale *= 0.5f; }
            }
            if (Fire) FireDust(fx, big, w, hh, vel, 6, 1.8f, light, 1f, 0.3f, 0.1f, room);
            if (Fire3) FireDust(fx, big, w, hh, vel, 6, 1.8f, light, 1f, 0.3f, 0.1f, room);
            if (Slimy && UnityEngine.Random.Range(0, 4) != 0 && UnityEngine.Random.Range(0, 2) == 0)
                Drip(fx, big, w + 4, hh + 2, 4, 175, new Color32(0, 80, 255, 100), 1.4f, vel);
            if (Fire2) FireDust(fx, big, w, hh, vel, 75, 1.8f, light, 1f, 0.3f, 0.1f, room);
            if (Web && UnityEngine.Random.Range(0, 20) == 0) fx.NewDustDirect(pos, w, hh, 30, 0f, 0f, 0, default, 0.8f).Velocity *= 0.2f;
            if (Freeze && UnityEngine.Random.Range(0, 6) == 0) fx.NewDustDirect(pos, w, hh, 67, 0f, 0f, 100, default, 0.8f).NoGravity = true;
        }

        private static void FireDust(TileFeedback fx, Vector2 at, int w, int h, Vector2 vel, int type, float speed, Vector2 light, float r, float g, float b, Room room)
        {
            if (UnityEngine.Random.Range(0, 4) < 3)
            {
                TerraDust d = fx.NewDustDirect(at, w + 4, h + 4, type, vel.x * 0.4f, vel.y * 0.4f, 100, default, 3.5f);
                d.NoGravity = true;
                d.Velocity *= speed;
                d.Velocity.y -= 0.5f;
                if (UnityEngine.Random.Range(0, 4) == 0) { d.NoGravity = false; d.Scale *= 0.5f; }
            }
            TerraLights.Add(room, light, r, g, b);
        }

        private static void Drip(TileFeedback fx, Vector2 at, int w, int h, int type, int alpha, Color color, float scale, Vector2 vel)
        {
            TerraDust d = fx.NewDustDirect(at, w, h, type, 0f, 0f, alpha, color, scale);
            FadeAlpha(d);
            d.NoLight = true;
            d.Velocity *= 0.2f;
            d.Velocity.y += 0.2f;
            d.Velocity += vel;
        }

        private static void FadeAlpha(TerraDust d)
        {
            if (UnityEngine.Random.Range(0, 2) == 0) d.Alpha += 25;
            if (UnityEngine.Random.Range(0, 2) == 0) d.Alpha += 25;
        }

        internal bool Tint(out Color m)
        {
            float r = 1f, g = 1f, b = 1f;
            if (Poison) { r *= 0.65f; b *= 0.75f; }
            if (Venomed) { g *= 0.45f; r *= 0.75f; }
            if (Bleed) { g *= 0.85f; b *= 0.85f; }
            if (Gold) { b *= 0.3f; r *= 0.85f; }
            if (Slimy) { r *= 0.8f; g *= 0.8f; }
            if (Freeze) { r *= 0.6f; g *= 0.85f; }
            m = new Color(r, g, b, 1f);
            return r < 1f || g < 1f || b < 1f;
        }
    }
}
