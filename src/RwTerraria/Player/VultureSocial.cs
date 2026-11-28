using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 秃鹫好感：补一个"秃鹫"社群（钢鹫不算），叠法照蜥蜴；好感 ≥ 0.5 不攻击玩家。
    internal static class VultureSocial
    {
        internal static CreatureCommunities.CommunityID Community;
        private const float Friendly = 0.5f, Settle = 0.0005f;

        internal static bool Member(Vulture v) => !v.IsMiros;

        private static CreatureCommunities.CommunityID _vanilla;

        // 玩法钩子在模板初始化之后才挂，所以改模板只能在每局开始时做，雨世界存档换回原值
        internal static void EnableGlobal()
        {
            Community = new CreatureCommunities.CommunityID("Vultures", true);
            On.RainWorldGame.ctor += (orig, self, manager) =>
            {
                foreach (CreatureTemplate.Type type in new[] { CreatureTemplate.Type.Vulture, CreatureTemplate.Type.KingVulture })
                {
                    CreatureTemplate t = StaticWorld.GetCreatureTemplate(type);
                    if (t.communityID != Community) _vanilla = t.communityID;
                    t.communityID = Saves.TerraSession.Active ? Community : _vanilla;
                }
                orig(self, manager);
            };
        }

        internal static void Enable()
        {
            On.VultureAI.IUseARelationshipTracker_UpdateDynamicRelationship += (orig, self, rel) =>
            {
                CreatureTemplate.Relationship r = orig(self, rel);
                if (!(self.vulture is Vulture v) || !Member(v)) return r;
                Creature c = rel.trackerRep.representedCreature.realizedCreature;
                if (c is Player p) return Like(v, p) >= Friendly || SeesOffer(self) ? new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Ignores, 0f) : r;
                return Giver(v, c) != null ? new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Eats, 1f) : r;
            };
            On.VultureAI.Update += (orig, self) =>
            {
                orig(self);
                Vulture v = self.vulture;
                if (v?.room == null || !Member(v)) return;
                v.State.socialMemory.EvenOutAllTemps(Settle);
                foreach (AbstractCreature ac in v.room.game.Players)
                    if (ac.realizedCreature is Player p && p.room == v.room && Like(v, p) < Friendly)
                        self.disencouraged = Mathf.Max(self.disencouraged, Mathf.Pow(CreatureFear.TempFear(v.abstractCreature, p), 1f / 3f));
            };
            On.Creature.Grab += (orig, self, obj, graspUsed, chunkGrabbed, shareability, dominance, overrideEquallyDominant, pacifying) =>
            {
                bool got = orig(self, obj, graspUsed, chunkGrabbed, shareability, dominance, overrideEquallyDominant, pacifying);
                if (got && self is Vulture v && Member(v) && obj is Creature food && Giver(v, food) is Player p)
                    Gift(v, p, food.dead, Followers.GiftScale(food));
                return got;
            };
        }

        private static Player Giver(Vulture v, Creature food) =>
            food != null && v.Template.CreatureRelationship(food.Template).type == CreatureTemplate.Relationship.Type.Eats
            && v.room?.socialEventRecognizer.ItemOwnership(food) is SocialEventRecognizer.OwnedItemOnGround g ? g.owner as Player : null;

        private static bool SeesOffer(VultureAI ai)
        {
            Vulture v = ai.vulture;
            if (v.room == null) return false;
            foreach (AbstractCreature ac in v.room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && Giver(v, c) != null && ai.tracker.RepresentationForObject(c, false) != null) return true;
            return false;
        }

        internal static float Like(Vulture v, Player p) => Riding.CommunityLike(v.abstractCreature, p);

        internal static void Harm(Player p, Creature victim, float n)
        {
            if (victim?.room == null || n <= 0f) return;
            bool vultureHit = victim is Vulture hit && Member(hit);
            foreach (AbstractCreature ac in victim.room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is Vulture v) || v.dead || !Member(v) || v.AI == null) continue;
                if (v == victim) Change(v, p, -n);
                else if (vultureHit && Sees(v, p, victim)) Change(v, p, -n * 0.75f);
            }
        }

        private static bool Sees(Vulture v, Player p, Creature victim)
        {
            Tracker.CreatureRepresentation a = v.AI.tracker.RepresentationForObject(p, false), b = v.AI.tracker.RepresentationForObject(victim, false);
            return a != null && a.TicksSinceSeen <= 40 || b != null && b.TicksSinceSeen <= 40;
        }

        private static void Change(Vulture v, Player p, float change)
        {
            SocialMemory.Relationship rel = v.State.socialMemory.GetOrInitiateRelationship(p.abstractCreature.ID);
            rel.InfluenceTempLike(change * 1.5f);
            rel.InfluenceLike(change * 0.75f);
            rel.InfluenceKnow(Mathf.Abs(change) * 0.25f);
            v.room.game.session.creatureCommunities.InfluenceLikeOfPlayer(Community, v.room.world.RegionNumber, p.playerState.playerNumber, change * 0.05f, 0.25f, 0.3f);
        }

        internal static void Gift(Vulture v, Player p, bool dead, float scale)
        {
            float k = (dead ? 1f : 0.5f) * scale;
            SocialMemory.Relationship rel = v.State.socialMemory.GetOrInitiateRelationship(p.abstractCreature.ID);
            rel.InfluenceLike(0.3f * k);
            rel.InfluenceTempLike(0.45f * k);
            v.room.game.session.creatureCommunities.InfluenceLikeOfPlayer(Community, v.room.world.RegionNumber, p.playerState.playerNumber, 0.1f * scale, 0.2f, 0.1f);
        }
    }
}
