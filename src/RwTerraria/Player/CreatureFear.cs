using System;
using System.Globalization;
using System.Reflection;
using MonoMod.RuntimeDetour;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 玩家打生物时，按打掉的血量驱动它害怕与因伤回巢；Boss 都不受影响。
    internal static class CreatureFear
    {
        private const float HitFear = 0.25f, CorneredRange = 50f;
        private static Hook _lizardInjury;

        private static bool Boss(AbstractCreature ac) => Combat.CreatureHealth.TryGet(ac, out Combat.CreatureHealth h) && h.Boss;

        private static bool Hurt(AbstractCreature ac) => !Boss(ac) && (!(ac.state is HealthState hs) || hs.health < WorldOptions.Scale("fleeLife", 0.2f, ac.world?.game));

        private static string Key(string community) => "familyFear:" + community;

        internal static void Enable()
        {
            StoryActions.Register("familyFear", (a, c) =>
                SaveFlags.SetValue(c.Game, Key(ContentDb.Str(a, "familyFear")), ContentDb.Float(a, "value", 0.5f).ToString(CultureInfo.InvariantCulture)));
            On.InjuryTracker.Utility += (orig, self) => Hurt(self.AI.creature) ? orig(self) : 0f;
            MethodInfo lizardInjury = typeof(LizardAI).GetNestedType("LizardInjuryTracker", BindingFlags.NonPublic).GetMethod("Utility");
            _lizardInjury = new Hook(lizardInjury, (Func<Func<AIModule, float>, AIModule, float>)((orig, self) => Hurt(self.AI.creature) ? orig(self) : 0f));
            GameplayHooks.Track(_lizardInjury);
            On.LizardAI.IUseARelationshipTracker_UpdateDynamicRelationship += (orig, self, rel) =>
            {
                CreatureTemplate.Relationship r = orig(self, rel);
                CreatureTemplate.Type t = self.creature.creatureTemplate.type;
                if (!(rel.trackerRep.representedCreature.realizedCreature is Player p) || !Creatures.CreatureAttack.Hostile(r.type) || t == CreatureTemplate.Type.BlackLizard || t == CreatureTemplate.Type.RedLizard) return r;
                float f = TempFear(self.creature, p);
                return f > 0f && !RWCustom.Custom.DistLess(self.lizard.mainBodyChunk.pos, p.mainBodyChunk.pos, CorneredRange) ? new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Afraid, f) : r;
            };
        }

        internal static float Family(RainWorldGame game, CreatureCommunities.CommunityID c) =>
            c == null ? 0f : float.TryParse(SaveFlags.Value(game, Key(c.value)), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;

        internal static void SetFamily(RainWorldGame game, CreatureCommunities.CommunityID c, float v) =>
            SaveFlags.SetValue(game, Key(c.value), v <= 0f ? null : v.ToString(CultureInfo.InvariantCulture));

        internal static float TempFear(AbstractCreature ac, Player p)
        {
            SocialMemory mem = ac.state.socialMemory;
            if (mem == null || Boss(ac)) return 0f;
            float family = Family(ac.world.game, ac.creatureTemplate.communityID);
            SocialMemory.Relationship rel = family > 0f ? mem.GetOrInitiateRelationship(p.abstractCreature.ID) : mem.GetRelationship(p.abstractCreature.ID);
            if (rel == null) return 0f;
            // 长期恐惧只来自全族畏惧：畏惧撤掉后也要降回去
            if (rel.fear < family) rel.tempFear = Mathf.Max(rel.tempFear, family);
            rel.fear = family;
            return rel.tempFear;
        }

        /// <summary>n 为打掉的血量占整条血的比例。</summary>
        internal static void Hit(Player p, Creature victim, float n)
        {
            if (n > 0f) victim.State.socialMemory?.GetOrInitiateRelationship(p.abstractCreature.ID).InfluenceTempFear(HitFear * n);
        }
    }
}
