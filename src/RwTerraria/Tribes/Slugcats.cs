using System;
using System.Collections.Generic;
using MonoMod.RuntimeDetour;
using MoreSlugcats;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // NPC 猫的身体：成年职业取怪物数据的 slugcat 块，属性、毛色、体型按 ID 种子定。
    internal static class Slugcats
    {
        private static Player _painting;

        internal static void Enable()
        {
            On.Player.GetInitialSlugcatClass += (orig, self) =>
            {
                orig(self);
                if (self.isNPC) Adopt(self);
            };
            On.Player.NPCStats.ctor += (orig, self, player) =>
            {
                orig(self, player);
                if (player.isSlugpup && player.abstractCreature.ID.spawner == Clans.Spawner) player.npcCharacterStats = new SlugcatStats(MoreSlugcatsEnums.SlugcatStatsName.Slugpup, player.npcCharacterStats.malnourished);
            };
            GameplayHooks.Track(new Hook(typeof(Player).GetProperty("slugcatStats").GetGetMethod(),
                (Func<Func<Player, SlugcatStats>, Player, SlugcatStats>)((orig, self) => self.npcCharacterStats ?? orig(self))));
            On.Player.SetMalnourished += (orig, self, m, byCreature) =>
            {
                if (!Adult(self)) orig(self, m, byCreature);
            };
            On.Player.ShortCutColor += (orig, self) => Adult(self) ? ColorOf(self) : orig(self);
            GameplayHooks.Track(new Hook(typeof(PlayerGraphics).GetProperty("useJollyColor").GetGetMethod(),
                (Func<Func<PlayerGraphics, bool>, PlayerGraphics, bool>)((orig, self) => !Adult(self.player) && orig(self))));
            On.PlayerGraphics.SlugcatColor += (orig, name) => _painting != null ? ColorOf(_painting) : orig(name);
            On.PlayerGraphics.ApplyPalette += (orig, self, sLeaser, rCam, palette) =>
            {
                _painting = Adult(self.player) ? self.player : null;
                try { orig(self, sLeaser, rCam, palette); }
                finally { _painting = null; }
            };
            On.PlayerGraphics.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                _painting = Adult(self.player) ? self.player : null;
                try { orig(self, sLeaser, rCam, timeStacker, camPos); }
                finally { _painting = null; }
                if (Adult(self.player)) Widen(self.player, sLeaser);
            };
            On.PlayerGraphics.ctor += (orig, self, ow) =>
            {
                orig(self, ow);
                if (!Adult(self.player)) return;
                float rad = 0.85f + 0.3f * self.player.npcStats.Wideness, length = 0.75f + 0.5f * self.player.npcStats.Size;
                foreach (TailSegment t in self.tail)
                {
                    t.rad *= rad;
                    t.connectionRad *= length;
                }
            };
        }

        internal static AbstractCreature Create(World world, WorldCoordinate at, EntityID id, SlugcatStats.Name cls, bool fullGrown)
        {
            string monster = cls == MoreSlugcatsEnums.SlugcatStatsName.Slugpup ? "SlugNPC" : "slug_" + cls.value.ToLowerInvariant();
            AbstractCreature ac = Monsters.Create(monster, world, at, id);
            if (ac?.state is PlayerState s)
            {
                s.forceFullGrown = fullGrown;
                s.isPup = !fullGrown;
            }
            return ac;
        }

        internal static bool Adult(Player p) => p.isNPC && !p.isSlugpup;

        internal static Color ColorOf(Player p) => Custom.HSL2RGB(p.npcStats.H, p.npcStats.S, Mathf.Clamp(p.npcStats.Dark ? 1f - p.npcStats.L : p.npcStats.L, 0.01f, 1f));

        private static void Adopt(Player p)
        {
            Dictionary<string, object> d = ContentDb.Obj(MonsterDefs.Of(p.abstractCreature)?.Raw, "slugcat");
            if (d == null || !ExtEnumBase.TryParse(typeof(SlugcatStats.Name), ContentDb.Str(d, "class"), false, out ExtEnumBase cls)) return;
            p.SlugCatClass = (SlugcatStats.Name)cls;
            Player.NPCStats n = p.npcStats = new Player.NPCStats(p);
            if (d.ContainsKey("hue")) Roll(n, d, p.abstractCreature.ID.RandomSeed);
            p.npcCharacterStats = new SlugcatStats(p.SlugCatClass, false);
        }

        private static void Roll(Player.NPCStats n, Dictionary<string, object> d, int seed)
        {
            UnityEngine.Random.State state = UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed ^ 0x5A17C0);
            n.H = Between(d, "hue");
            n.S = Between(d, "saturation");
            n.L = Between(d, "lightness");
            n.Dark = false;
            UnityEngine.Random.state = state;
        }

        private static float Between(Dictionary<string, object> d, string key)
        {
            float[] r = ContentDb.Floats(d, key);
            return UnityEngine.Random.Range(r[0], r[1]);
        }

        private static void Widen(Player p, RoomCamera.SpriteLeaser sLeaser)
        {
            float wide = 0.9f + 0.2f * p.npcStats.Wideness;
            sLeaser.sprites[0].scaleX *= wide;
            sLeaser.sprites[1].scaleX *= wide;
            sLeaser.sprites[3].scaleX *= wide;
        }
    }
}
