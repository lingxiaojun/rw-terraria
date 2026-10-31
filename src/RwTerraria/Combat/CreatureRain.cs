using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MonoMod.Cil;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>雨与溺水对生物改为按比例扣泰拉血量，而非直接 Die。</summary>
    internal static class CreatureRain
    {
        private const int DotInterval = 10;

        private sealed class Acc
        {
            internal float Life;
            internal int Timer;
        }

        private static readonly ConditionalWeakTable<Creature, Acc> Table = new ConditionalWeakTable<Creature, Acc>();

        private static Dictionary<string, object> Cfg => ContentDb.Obj(ContentDb.Game, "rain");

        internal static void Enable()
        {
            IL.RoomRain.ThrowAroundObjects += il =>
            {
                Replace(il, "Die", c => c.EmitDelegate<Action<Creature>>(Die));
                Replace(il, "Stun", c => c.EmitDelegate<Action<Creature, int>>(Stun));
            };
            IL.AirBreatherCreature.Update += il => Replace(il, "Die", c => c.EmitDelegate<Action<Creature>>(Die));
            On.Creature.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Tick(self);
            };
        }

        private static void Replace(ILContext il, string method, Action<ILCursor> emit)
        {
            var c = new ILCursor(il);
            int n = 0;
            while (c.TryGotoNext(i => i.MatchCallvirt<Creature>(method)))
            {
                c.Remove();
                emit(c);
                n++;
            }
            if (n == 0) Log.Warn($"CreatureRain: no Creature.{method} call in {il.Method.FullName}");
        }

        private static bool Covered(Creature c) => !(c is Player) && !CreatureHealth.IsCritter(c);

        private static void Die(Creature c)
        {
            if (!Covered(c)) c.Die();
        }

        private static void Stun(Creature c, int st)
        {
            if (!(CreatureHealth.TryGet(c, out CreatureHealth h) && h.Boss)) c.Stun(st);
        }

        private static void Tick(Creature c)
        {
            if (c.dead || c.room == null || c is Player) return;
            bool drown = c is AirBreatherCreature ab && ab.lungs < -0.5f;
            float k = Mathf.Max(c.rainDeath * c.rainDeath, drown ? 1f : 0f);
            if (k <= 0f || CreatureHealth.IsCritter(c)) return;
            CreatureHealth h = CreatureHealth.For(c);
            if (h.RealLife != null || h.DontTakeDamage || h.Dead) return;
            Acc a = Table.GetValue(c, x => new Acc());
            a.Life += k * ContentDb.Float(Cfg, h.Boss ? "bossLifePerSecond" : "lifePerSecond", h.Boss ? 0.005f : 0.05f) * h.LifeMax / 40f;
            if (++a.Timer < DotInterval) return;
            a.Timer = 0;
            int whole = (int)a.Life;
            a.Life -= whole;
            h.HurtByDebuff(whole);
        }
    }
}
