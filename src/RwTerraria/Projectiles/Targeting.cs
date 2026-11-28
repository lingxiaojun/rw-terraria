using System.Collections.Generic;
using System.Linq;
using RwTerraria.Combat;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>雨世界生物的敌友判定：没在跟随的部族猫算友方，光标对准（弹幕按发射时）才打得到。</summary>
    internal static class Targeting
    {
        private sealed class Cache
        {
            internal int Frame = -1;
            internal bool Friendly;
        }

        private static readonly GameTable<Creature, Cache> Table = new GameTable<Creature, Cache>();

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
            RainWorldGame game = Game(c);
            if (game == null) return false;
            ArtificialIntelligence ai = c.abstractCreature.abstractAI?.RealAI;
            if (PlayerSys.TerraPlayers.IsTerra(ai?.friendTracker?.friend)) return true;
            if (c is Scavenger s)
            {
                foreach (AbstractCreature pa in game.Players)
                    if (pa != null && InConflict(s, pa)) return false;
                return true;
            }
            return PlayerSys.Riding.FriendOfAnyPlayer(c);
        }

        private static RainWorldGame Game(Creature c) => c.room?.game ?? c.abstractCreature.world?.game;

        private static bool InConflict(Scavenger s, AbstractCreature player)
        {
            RelationshipTracker.DynamicRelationship rel = s.AI?.tracker?.RepresentationForCreature(player, false)?.dynamicRelationship;
            if (rel?.state is ScavengerAI.ScavengerTrackState st && rel.currentRelationship.type == CreatureTemplate.Relationship.Type.Attacks && st.taggedViolenceType == ScavengerAI.ViolenceType.Lethal) return true;
            if (Masked(player, s)) return false;
            ScavengerOutpost.PlayerTracker t = s.AI?.outpostModule?.outpost?.playerTrackers.Find(x => x.player == player);
            return t != null && t.killOrder;
        }

        internal static bool Masked(AbstractCreature player, Scavenger s) => player.realizedCreature is Player p && s.PlayerHasImmunity(p);

        internal static bool Grudge(Scavenger s, AbstractCreature player)
        {
            SocialMemory mem = s.abstractCreature.state?.socialMemory;
            return mem != null && mem.GetTempLike(player.ID) < mem.GetLike(player.ID);
        }

        internal static bool Aimed(Player p, Creature c)
        {
            Vector2 m = Items.ItemUser.For(p).MouseWorld;
            Rect r = CreatureHealth.For(c).TerraRect();
            return Vector2.Distance(m, new Vector2(Mathf.Clamp(m.x, r.xMin, r.xMax), Mathf.Clamp(m.y, r.yMin, r.yMax))) <= 16f;
        }

        internal static bool DontTakeDamage(Creature c) => CreatureHealth.TryGet(c, out CreatureHealth h) && h.DontTakeDamage || c.grabbedBy.Exists(g => PlayerSys.TerraPlayers.IsTerra(g.grabber));

        internal static bool Protected(Creature c)
        {
            if (CreatureHealth.TryGet(c, out CreatureHealth h) && h.Parry) return true;
            if (!(c is Scavenger s) || !IsFriendly(c)) return false;
            RainWorldGame game = Game(c);
            if (game == null) return true;
            foreach (AbstractCreature pa in game.Players)
                if (pa != null && !Masked(pa, s) && Grudge(s, pa)) return false;
            return true;
        }

        internal static IEnumerable<Creature> Hostiles(Room room)
        {
            foreach (Creature c in All(room))
                if (!IsFriendly(c) && !DontTakeDamage(c) && !Protected(c)) yield return c;
        }

        internal static bool Hittable(Creature c) => !DontTakeDamage(c) && (c is Scavenger || !IsFriendly(c));

        internal static bool Hittable(Creature c, Player by) => Hittable(c) || by != null && !DontTakeDamage(c) && Aimable(c) && AimedFriend(by, c);

        private static bool Aimable(Creature c) => Tribes.Clans.Wild(c)
            || PlayerSys.Riding.Rideable(c) && PlayerSys.Followers.Leader(c) == null && Bosses.BossDirector.Of(c.abstractCreature) == null;

        private static bool AimedFriend(Player p, Creature c) => Aimed(p, c) && !Hostiles(c.room).Any(x => Aimed(p, x));

        internal static Creature[] AimedFriends(Player p) => p?.room == null ? new Creature[0] : All(p.room).Where(c => Aimable(c) && Hittable(c, p)).ToArray();

        internal static IEnumerable<Creature> Hittable(Room room, ICollection<Creature> aimed = null)
        {
            foreach (Creature c in All(room))
                if (Hittable(c) || aimed != null && aimed.Contains(c)) yield return c;
        }

        internal static IEnumerable<Creature> All(Room room, Creature exclude = null)
        {
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && c != exclude && !c.dead && c.room == room && !c.inShortcut) yield return c;
        }

        /// <summary>中立生物只在被玩家标记时追。</summary>
        internal static bool CanBeChasedBy(Creature c, Room room, bool marked = false)
        {
            if (c == null || c.dead || c.room != room || c.inShortcut || c.slatedForDeletetion) return false;
            if (CreatureHealth.IsCritter(c) || CreatureHealth.For(c).LifeMax <= 5 || Progression.FpScenes.IsSentinel(c)) return false;
            if (!marked && (MonsterDefs.Of(c)?.Passive ?? false)) return false;
            return !DontTakeDamage(c) && !IsFriendly(c) && !Protected(c);
        }
    }
}
