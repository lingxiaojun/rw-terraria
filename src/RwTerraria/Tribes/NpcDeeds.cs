namespace RwTerraria.Tribes
{
    // 原版把 NPC 猫的所作所为都记在 0 号玩家头上，这里让社群好感只由真玩家改；拾荒者初见族猫时偏友好。
    internal static class NpcDeeds
    {
        private static int _npc;

        internal static void Enable()
        {
            On.CreatureCommunities.InfluenceLikeOfPlayer += (orig, self, comm, region, player, influence, regionBleed, commBleed) =>
            {
                if (_npc == 0) orig(self, comm, region, player, influence, regionBleed, commBleed);
            };
            On.SocialEventRecognizer.Killing += (orig, self, killer, victim) => By(Npc(killer), () => orig(self, killer, victim));
            On.SocialEventRecognizer.SocialEvent += (orig, self, id, subject, obj, item) => By(Npc(subject), () => orig(self, id, subject, obj, item));
            On.ScavengerTreasury.Update += (orig, self, eu) =>
                By(self.property.Exists(o => o.realizedObject?.grabbedBy.Count > 0 && Npc(o.realizedObject.grabbedBy[0].grabber)), () => orig(self, eu));
            On.Watcher.BoxWormAI.ModifyPlayerRelationship += (orig, self, player, amount) =>
            {
                if (!Npc(player)) orig(self, player, amount);
            };
            On.ScavengerAI.LikeOfPlayer += (orig, self, rel) =>
            {
                if (rel.trackerRep?.representedCreature is AbstractCreature a && Clans.CatOf(a) != null && self.creature.state.socialMemory is SocialMemory m && m.GetRelationship(a.ID) == null)
                {
                    SocialMemory.Relationship r = m.GetOrInitiateRelationship(a.ID);
                    r.like = r.tempLike = 0.5f;
                    r.know = 1f / 3f;
                }
                return orig(self, rel);
            };
            On.SocialEventRecognizer.CreaturePutItemOnGround += (orig, self, item, creature) =>
            {
                if (!Npc(creature)) orig(self, item, creature);
            };
        }

        private static bool Npc(Creature c) => c is Player p && p.isNPC;

        private static void By(bool npc, System.Action act)
        {
            if (npc) _npc++;
            try { act(); }
            finally { if (npc) _npc--; }
        }
    }
}
