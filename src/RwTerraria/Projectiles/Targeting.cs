using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>雨世界生物的敌友判定。</summary>
    internal static class Targeting
    {
        private sealed class Cache
        {
            internal int Frame = -1;
            internal bool Friendly;
        }

        private static readonly ConditionalWeakTable<Creature, Cache> Table = new ConditionalWeakTable<Creature, Cache>();

        internal static bool IsFriendly(Creature c)
        {
            if (c is Player || c is Overseer) return true;
            Cache k = Table.GetValue(c, x => new Cache());
            if (k.Frame != Time.frameCount)
            {
                k.Frame = Time.frameCount;
                k.Friendly = ComputeFriendly(c);
            }
            return k.Friendly;
        }

        private static bool ComputeFriendly(Creature c)
        {
            RainWorldGame game = c.room?.game ?? c.abstractCreature.world?.game;
            if (game == null) return false;
            ArtificialIntelligence ai = c.abstractCreature.abstractAI?.RealAI;
            if (ai?.friendTracker?.friend is Player) return true;
            SocialMemory mem = c.abstractCreature.state?.socialMemory;
            foreach (AbstractCreature pa in game.Players)
            {
                if (pa == null) continue;
                if (c is Lizard && mem != null && mem.GetLike(pa.ID) > 0.5f) return true;
                if (c is Scavenger s && ScavengerFriendly(s, pa)) return true;
            }
            return false;
        }

        private static bool ScavengerFriendly(Scavenger s, AbstractCreature player)
        {
            if (player.realizedCreature is Player p && s.PlayerHasImmunity(p)) return true;
            if (s.AI?.tracker == null) return false;
            Tracker.CreatureRepresentation rep = s.AI.tracker.RepresentationForCreature(player, false);
            if (rep?.dynamicRelationship == null || !(rep.dynamicRelationship.state is ScavengerAI.ScavengerTrackState)) return false;
            CreatureTemplate.Relationship.Type t = rep.dynamicRelationship.currentRelationship.type;
            if (t == CreatureTemplate.Relationship.Type.Attacks || t == CreatureTemplate.Relationship.Type.Afraid) return false;
            return s.AI.LikeOfPlayer(rep.dynamicRelationship) > 0.5f;
        }

        internal static bool DontTakeDamage(Creature c) => CreatureHealth.TryGet(c, out CreatureHealth h) && h.DontTakeDamage || c.grabbedBy.Exists(g => g.grabber is Player);

        internal static IEnumerable<Creature> Hostiles(Room room)
        {
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && !c.dead && c.room == room && !c.inShortcut && !IsFriendly(c) && !DontTakeDamage(c)) yield return c;
        }

        internal static IEnumerable<Creature> All(Room room, Creature exclude = null)
        {
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && c != exclude && !c.dead && c.room == room && !c.inShortcut) yield return c;
        }

        internal static bool CanBeChasedBy(Creature c, Room room)
        {
            if (c == null || c.dead || c.room != room || c.inShortcut || c.slatedForDeletetion) return false;
            if (CreatureHealth.IsCritter(c) || CreatureHealth.For(c).LifeMax <= 5 || Progression.FpScenes.IsSentinel(c)) return false;
            return !DontTakeDamage(c) && !IsFriendly(c);
        }
    }
}
