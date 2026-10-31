using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 血统演化按阶段放开生物类型（各阶段 stage.json 的 lineageMax 逐阶段累加）；从未列出的类型不受限。
    // 超限演化被拒，存档里的超限进度读取时回退到最近的允许类型。
    internal static class Lineages
    {
        private static List<HashSet<string>> _byTier;

        private static List<HashSet<string>> ByTier
        {
            get
            {
                if (_byTier != null) return _byTier;
                _byTier = new List<HashSet<string>>();
                var acc = new HashSet<string>();
                for (int n = 1; n <= Stages.MaxStage; n++)
                {
                    foreach (string s in ContentDb.Strs(ContentDb.StageRaw(n, "stage.json"), "lineageMax")) acc.Add(s);
                    _byTier.Add(new HashSet<string>(acc));
                }
                return _byTier;
            }
        }

        internal static bool Allowed(int type, int tier)
        {
            List<HashSet<string>> t = ByTier;
            if (t.Count == 0 || type < 0) return true;
            string name = ExtEnum<CreatureTemplate.Type>.values.GetEntry(type);
            if (!t[t.Count - 1].Contains(name)) return true;
            return t[System.Math.Min(tier, t.Count) - 1].Contains(name);
        }

        private static int Tier(SaveState s) => s.deathPersistentSaveData.karmaCap + 1;

        internal static int Effective(World.Lineage l, SaveState save, out int counter)
        {
            counter = -1;
            RegionState rs = save.regionStates[l.region];
            if (rs == null || !rs.lineageCounters.TryGetValue(l.denString, out counter)) return -1;
            int i = counter, tier = Tier(save);
            while (i > 0 && i < l.creatureTypes.Length && !Allowed(l.creatureTypes[i], tier)) i--;
            return i;
        }

        internal static void Enable()
        {
            On.World.Lineage.ChanceToProgress += (orig, self, world) =>
            {
                var save = (world.game.session as StoryGameSession)?.saveState;
                int before = save == null || save.regionStates[self.region] == null || !save.regionStates[self.region].lineageCounters.TryGetValue(self.denString, out int b) ? -1 : b;
                orig(self, world);
                if (before < 0 || save.regionStates[self.region] == null) return;
                Dictionary<string, int> c = save.regionStates[self.region].lineageCounters;
                int now = c[self.denString];
                if (now != before && now < self.creatureTypes.Length && !Allowed(self.creatureTypes[now], Tier(save)))
                {
                    c[self.denString] = before;
                    Log.Info($"lineage {self.denString}: blocked advance to {ExtEnum<CreatureTemplate.Type>.values.GetEntry(self.creatureTypes[now])} at tier {Tier(save)}");
                }
            };
            On.World.Lineage.CurrentType += (orig, self, save) =>
            {
                int i = Effective(self, save, out int counter);
                if (i < 0 || i == counter) return orig(self, save);
                save.regionStates[self.region].lineageCounters[self.denString] = i;
                try { return orig(self, save); }
                finally { save.regionStates[self.region].lineageCounters[self.denString] = counter; }
            };
            On.World.Lineage.CurrentSpawnData += (orig, self, save) =>
            {
                int i = Effective(self, save, out int counter);
                if (i < 0 || i == counter) return orig(self, save);
                save.regionStates[self.region].lineageCounters[self.denString] = i;
                try { return orig(self, save); }
                finally { save.regionStates[self.region].lineageCounters[self.denString] = counter; }
            };
        }
    }
}
