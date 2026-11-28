using System;
using System.Reflection;
using RwTerraria.Combat;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 玩家的攻击通知会记仇的生物；蜥蜴与秃鹫按打掉的血量比例记仇，不按次数。
    internal static class PlayerSocial
    {
        internal static bool RwStrike;
        private static bool _terraStrike;
        private const float RescueWeight = 0.5f;

        private static readonly Action<LizardAI, float, AbstractCreature> RelationChange =
            (Action<LizardAI, float, AbstractCreature>)Delegate.CreateDelegate(typeof(Action<LizardAI, float, AbstractCreature>),
                typeof(LizardAI).GetMethod("LizardPlayerRelationChange", BindingFlags.Instance | BindingFlags.NonPublic));

        internal static void Enable()
        {
            CreatureHealth.OnPlayerStrike += (p, c, dealt) =>
            {
                if (RwStrike)
                {
                    float n = dealt / (float)Math.Max(1, CreatureHealth.For(c).LifeMax);
                    VultureSocial.Harm(p, c, n);
                    CreatureFear.Hit(p, c, n);
                    return;
                }
                Harm(p, c, dealt);
                _terraStrike = true;
                try { Report(p, c, SocialEventRecognizer.EventID.LethalAttack); }
                finally { _terraStrike = false; }
            };
            On.LizardAI.SocialEvent += (orig, self, id, subject, obj, item) =>
            {
                if (!_terraStrike) orig(self, id, subject, obj, item);
            };
        }

        internal static void Warned(Player p, Creature c)
        {
            if (!(c is Scavenger s) || s.PlayerHasImmunity(p)) return;
            s.AI?.tracker.SeeCreature(p.abstractCreature);
            Report(p, c, SocialEventRecognizer.EventID.NonLethalAttackAttempt);
        }

        private static void Report(Player p, Creature c, SocialEventRecognizer.EventID id)
        {
            if (c.room?.socialEventRecognizer == null) return;
            c.room.socialEventRecognizer.SocialEvent(id, p, c, null);
            if (id == SocialEventRecognizer.EventID.LethalAttack) p.SessionRecord?.BreakPeaceful(c);
        }

        /// <summary>打掉整条血相当于一次致命攻击。</summary>
        internal static void Harm(Player p, Creature victim, int dealt)
        {
            Room room = victim.room;
            if (room == null || dealt <= 0) return;
            CreatureHealth h = CreatureHealth.For(victim);
            float n = dealt / (float)Math.Max(1, h.LifeMax);
            VultureSocial.Harm(p, victim, n);
            CreatureFear.Hit(p, victim, n);
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Lizard l && !l.dead && ac.abstractAI?.RealAI is LizardAI ai) React(ai, p, victim, n);
        }

        private static void React(LizardAI ai, Player p, Creature victim, float n)
        {
            Lizard me = ai.lizard;
            if (victim == me)
            {
                RelationChange(ai, ai.friendTracker.friend == p ? -n / 2f : -n, p.abstractCreature);
                return;
            }
            Tracker.CreatureRepresentation player = ai.tracker.RepresentationForObject(p, false);
            if (player == null) return;
            Tracker.CreatureRepresentation other = ai.tracker.RepresentationForObject(victim, false);
            if (other?.dynamicRelationship == null || player.TicksSinceSeen > 40 && other.TicksSinceSeen > 40) return;
            CreatureTemplate.Relationship.Type type = other.dynamicRelationship.currentRelationship.type;
            if (type == CreatureTemplate.Relationship.Type.Afraid)
            {
                float near = 0.1f;
                if (ai.threatTracker.GetThreatCreature(victim.abstractCreature) != null)
                    near += 0.7f * RWCustom.Custom.LerpMap(Vector2.Distance(me.mainBodyChunk.pos, victim.DangerPos), 120f, 320f, 1f, 0.1f);
                if (victim.grasps != null && Array.Exists(victim.grasps, g => g?.grabbed == me)) near = 2f;
                RelationChange(ai, n * near * RescueWeight, p.abstractCreature);
            }
            else if (type == CreatureTemplate.Relationship.Type.Pack) RelationChange(ai, -n * 0.75f, p.abstractCreature);
        }
    }
}
