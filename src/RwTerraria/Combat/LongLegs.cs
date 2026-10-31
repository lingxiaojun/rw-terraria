using System;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>长腿菌触手：攻击判定碰到触手时只伤该触手。</summary>
    internal static class LongLegs
    {
        private sealed class Sprayed
        {
            internal int Body = -1;
            internal int[] Tentacles;
            internal float Pending;
        }

        private static readonly ConditionalWeakTable<Creature, Sprayed> Spraying = new ConditionalWeakTable<Creature, Sprayed>();

        private sealed class Touch
        {
            internal int Tentacle = -1, Frame = -1;
        }

        private static readonly ConditionalWeakTable<Creature, Touch> Touches = new ConditionalWeakTable<Creature, Touch>();

        internal static bool Touched(Creature c, int tentacle)
        {
            if (!(c is DaddyLongLegs) && tentacle < 0) return true;
            Touch t = Touches.GetOrCreateValue(c);
            t.Tentacle = tentacle;
            t.Frame = Time.frameCount;
            return true;
        }

        internal static bool StrikeTentacle(Creature c, int damage)
        {
            if (!Touches.TryGetValue(c, out Touch t) || t.Tentacle < 0 || t.Frame != Time.frameCount) return false;
            int i = t.Tentacle;
            t.Tentacle = -1;
            Strike(c, i, damage);
            return true;
        }

        internal static int TentacleAt(Creature c, Rect box, float roomH)
        {
            if (!(c is DaddyLongLegs d)) return -1;
            for (int i = 0; i < d.tentacles.Length; i++)
                foreach (Tentacle.TentacleChunk ch in d.tentacles[i].tChunks)
                {
                    Vector2 tc = TerraScale.ToTerra(ch.pos, roomH);
                    float r = ch.rad / TerraScale.Px;
                    if ((tc - new Vector2(Mathf.Clamp(tc.x, box.xMin, box.xMax), Mathf.Clamp(tc.y, box.yMin, box.yMax))).sqrMagnitude <= r * r) return i;
                }
            return -1;
        }

        private static void Strike(Creature c, int tentacle, int damage) =>
            Hurt((DaddyLongLegs)c, tentacle, Mathf.Min(1f, (float)damage / Math.Max(1, CreatureHealth.For(c).LifeMax) * c.Template.baseDamageResistance));

        private static void Hurt(DaddyLongLegs d, int i, float damage)
        {
            if (!(d.State is DaddyLongLegs.DaddyState st) || i >= st.tentacleHealth.Length) return;
            damage /= d.SizeClass ? 2.2f : 1.7f;
            st.tentacleHealth[i] -= damage;
            DaddyTentacle t = d.tentacles[i];
            t.stun = Math.Max(t.stun, Math.Max(1, (int)(damage * 48f)));
            t.grabChunk = null;
            AutoTest.Runner.Trace($"tentacle {i} hurt {damage:0.###}: health {st.tentacleHealth[i]:0.##}, stun {t.stun}");
        }

        internal static void Spray(Player by, Room room, Rect box, float roomH)
        {
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is DaddyLongLegs d) || d.dead || d.room != room) continue;
                bool body = Items.ItemUser.OverlapsBody(d, box, roomH);
                int tentacle = body ? -1 : TentacleAt(d, box, roomH);
                if (!body && tentacle < 0) continue;
                Sprayed s = Spraying.GetValue(d, x => new Sprayed { Tentacles = new int[d.tentacles.Length] });
                int tick = room.game.clock;
                if (tentacle >= 0)
                {
                    if (s.Tentacles[tentacle] == tick) continue;
                    s.Tentacles[tentacle] = tick;
                    Hurt(d, tentacle, WorldSys.RotGrowth.Tuning("tentacleDps") / 40f);
                    continue;
                }
                if (s.Body == tick) continue;
                s.Body = tick;
                float dps = WorldSys.RotGrowth.Tuning("bodyDps");
                s.Pending += dps / 40f;
                if (s.Pending < dps / 4f) continue;
                CreatureHealth h = CreatureHealth.For(d);
                h.LastAttacker = by.abstractCreature;
                h.HurtByDebuff((int)s.Pending);
                s.Pending -= (int)s.Pending;
            }
        }
    }
}
