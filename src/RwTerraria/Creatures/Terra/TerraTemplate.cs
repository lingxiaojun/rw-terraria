using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Creatures
{
    // 所有泰拉风格身体共用的雨世界生物模板：随插件常驻（StaticWorld 初始化时就要有），实体化只在泰拉会话中挂上。
    internal static class TerraTemplate
    {
        internal static CreatureTemplate.Type Type;

        private static readonly CreatureTemplate.Relationship Ignore = new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Ignores, 0f);

        internal static void EnableGlobal()
        {
            On.RainWorld.OnModsInit += (orig, self) =>
            {
                orig(self);
                Register();
            };
            On.StaticWorld.InitCustomTemplates += orig =>
            {
                orig();
                Register();
                var t = new CreatureTemplate(Type, null, new List<TileTypeResistance>(), new List<TileConnectionResistance>(), Ignore)
                {
                    name = "TerraNpc",
                    AI = false,
                    requireAImap = false,
                    doPreBakedPathing = false,
                    saveCreature = false,
                    quantified = false,
                    offScreenSpeed = 0f,
                    bodySize = 0.5f,
                    grasps = 0,
                    canFly = false,
                    dangerousToPlayer = 0.3f,
                    communityID = CreatureCommunities.CommunityID.None,
                    countsAsAKill = 0,
                };
                StaticWorld.creatureTemplates[Type.Index] = t;
            };
            On.StaticWorld.InitStaticWorld += orig =>
            {
                orig();
                CreatureTemplate mine = StaticWorld.GetCreatureTemplate(Type);
                if (mine == null) return;
                foreach (CreatureTemplate t in StaticWorld.creatureTemplates)
                    if (t?.relationships != null && mine.index < t.relationships.Length) t.relationships[mine.index] = Ignore;
            };
        }

        internal static void Enable()
        {
            // 先放上泰拉身体再走原方法（原版见到已有实体即返回），别的 mod 挂在这里的钩子照常执行（Rain Meadow 靠它标记已实体化）
            On.AbstractCreature.Realize += (orig, self) =>
            {
                if (self.creatureTemplate.type == Type && self.realizedCreature == null && self.Room != null) self.realizedCreature = new TerraCreature(self, self.world);
                orig(self);
            };
            // 雨世界击杀记录按模板类型写进存档 KILLS（不看 countsAsAKill），泰拉怪的击杀只记在 mod 自己的计数里
            On.PlayerSessionRecord.AddKill += (orig, self, victim) =>
            {
                if (!(victim is TerraCreature)) orig(self, victim);
            };
        }

        private static void Register()
        {
            if (Type == null || Type.Index == -1) Type = new CreatureTemplate.Type("RwtTerraNpc", true);
        }

        internal static AbstractCreature NewAbstract(World world, WorldCoordinate pos, EntityID id)
        {
            CreatureTemplate t = Type == null ? null : StaticWorld.GetCreatureTemplate(Type);
            if (t == null) { Log.Error("terra creature template not registered"); return null; }
            return new AbstractCreature(world, t, null, pos, id) { saveCreature = false, destroyOnAbstraction = true };
        }
    }
}
