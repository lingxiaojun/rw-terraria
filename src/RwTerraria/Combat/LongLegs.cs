using System.Collections.Generic;
using System;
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
            internal float Pending;
        }

        private static readonly GameTable<Creature, Sprayed> Spraying = new GameTable<Creature, Sprayed>();

        private sealed class Touch
        {
            internal int Tentacle = -1, Frame = -1;
        }

        private static readonly GameTable<Creature, Touch> Touches = new GameTable<Creature, Touch>();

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

        internal static int TentacleAt(Creature c, Rect box, float roomH, Vector2 sweep = default)
        {
            if (!(c is DaddyLongLegs d)) return -1;
            for (int i = 0; i < d.tentacles.Length; i++)
                foreach (Tentacle.TentacleChunk ch in d.tentacles[i].tChunks)
                    if (Items.ItemUser.Touches(box, TerraScale.ToTerra(ch.pos, roomH), ch.rad, sweep)) return i;
            return -1;
        }

        private static void Strike(Creature c, int tentacle, int damage) =>
            Hurt((DaddyLongLegs)c, tentacle, Mathf.Min(1f, (float)damage / Math.Max(1, CreatureHealth.For(c).LifeMax) * c.Template.baseDamageResistance) / (((DaddyLongLegs)c).SizeClass ? 2.2f : 1.7f));

        private static void Hurt(DaddyLongLegs d, int i, float damage)
        {
            if (!(d.State is DaddyLongLegs.DaddyState st) || i >= st.tentacleHealth.Length) return;
            st.tentacleHealth[i] -= damage;
            DaddyTentacle t = d.tentacles[i];
            t.stun = Math.Max(t.stun, Math.Max(1, (int)(damage * 48f)));
            t.grabChunk = null;
        }

        private static float BodySeconds(DaddyLongLegs d)
        {
            Dictionary<string, object> t = ContentDb.Obj(ContentDb.Obj(ContentDb.Game, "rotSpray"), "bodySeconds");
            return ContentDb.Float(t, d.Template.type.value, ContentDb.Float(t, "DaddyLongLegs", 4f));
        }

        internal static void Spray(Player by, Room room, Rect box, float roomH)
        {
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is DaddyLongLegs d) || d.dead || d.room != room) continue;
                bool body = Items.ItemUser.OverlapsBody(d, box, roomH);
                int tentacle = body ? -1 : TentacleAt(d, box, roomH);
                if (!body && tentacle < 0) continue;
                if (tentacle >= 0)
                {
                    if (d.State is DaddyLongLegs.DaddyState st && tentacle < st.tentacleHealth.Length && st.tentacleHealth[tentacle] > 0f) Hurt(d, tentacle, st.tentacleHealth[tentacle]);
                    continue;
                }
                Sprayed s = Spraying.GetOrCreateValue(d);
                if (s.Body == room.game.clock) continue;
                s.Body = room.game.clock;
                CreatureHealth h = CreatureHealth.For(d);
                float dps = h.LifeMax / Mathf.Max(BodySeconds(d), 0.1f);
                s.Pending += dps / 40f;
                if (s.Pending < dps / 4f) continue;
                h.LastAttacker = by.abstractCreature;
                h.HurtByDebuff((int)s.Pending);
                s.Pending -= (int)s.Pending;
            }
        }
    }
}
