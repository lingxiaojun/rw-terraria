using System.Collections.Generic;
using RwTerraria.Bosses;
using RwTerraria.Core;
using RwTerraria.Saves;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 裂缝闭合（打败月亮领主）之后：泰拉怪与 NPC 当即离去，世界不再产出泰拉事物（各产出处查 Closed）；再冬眠 endCycles 次即结档，回菜单看统计。
    internal static class Aftermath
    {
        private const string Boss = "moon_lord";
        private static RainWorldGame _announced;

        internal static bool Closed(RainWorldGame game) => BossDirector.Defeated(game, Boss);

        /// <summary>闭合前为 int.MaxValue。</summary>
        internal static int CyclesLeft(RainWorldGame game)
        {
            if (!Closed(game) || !int.TryParse(SaveFlags.Value(game, "bossCycle:" + Boss), out int at)) return int.MaxValue;
            return at + ContentDb.Int(BossDirector.Def(Boss)?.Raw, "endCycles", 20) - Stages.Cycle(game);
        }

        internal static void Enable()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (_announced == self || !self.IsStorySession || PlayerSys.TerraPlayers.Local(self)?.room == null || !Closed(self)) return;
                _announced = self;
                UI.TerraChat.Add(Lang.Get("msg.aftermath.cyclesLeft", "n", CyclesLeft(self)), new Color32(50, 255, 130, 255));
            };
            On.RainWorldGame.Win += (orig, self, malnourished, fromWarpPoint) =>
            {
                orig(self, malnourished, fromWarpPoint);
                if (TerraSession.Active && CyclesLeft(self) <= 0) End(self);
            };
        }

        internal static void Close(RainWorldGame game)
        {
            int n = 0;
            foreach (AbstractRoom ar in game.world.abstractRooms)
                foreach (AbstractCreature ac in new List<AbstractCreature>(ar.creatures))
                {
                    if (ac.creatureTemplate.type != Creatures.TerraTemplate.Type) continue;
                    ac.realizedCreature?.Destroy();
                    ar.RemoveEntity(ac);
                    ac.Destroy();
                    n++;
                }
            Npcs.NpcWorld.Forget(game);
            Log.Info($"aftermath: rift closed at cycle {Stages.Cycle(game)}, removed {n} terra creatures and all npcs");
        }

        // 冬眠已存盘：世界记为结束并写统计，下一个进程由睡眠画面改为主菜单
        private static void End(RainWorldGame game)
        {
            int kills = 0;
            foreach (string k in SaveFlags.Keys(game))
                if (k.StartsWith("story:kills:") && int.TryParse(SaveFlags.Value(game, k), out int c)) kills += c;
            WorldInfo w = TerraSession.World;
            w.Ended = new Dictionary<string, object>
            {
                ["cycles"] = Stages.Cycle(game),
                ["deaths"] = Stages.Data(game).deaths,
                ["minutes"] = game.GetStorySession.saveState.totTime / 60,
                ["kills"] = kills,
                ["bosses"] = SaveFlags.WithPrefix(game, "boss:").Count,
            };
            WorldStore.Write(w);
            UI.TerraMenu.ShowEnded = w;
            game.manager.upcomingProcess = ProcessManager.ProcessID.MainMenu;
            Log.Info($"aftermath: world '{w.Name}' ended at cycle {Stages.Cycle(game)}");
        }
    }
}
