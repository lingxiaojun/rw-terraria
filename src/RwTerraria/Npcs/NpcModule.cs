using RwTerraria.UI;

namespace RwTerraria.Npcs
{
    // 城镇 NPC：房间实体化时生成住户、卸载时记回；冬眠成功（周期切换）时重查房屋、按阶段入住 NPC 并写存档；HUD 加 NPC 界面。
    internal static class NpcModule
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Room, object> Ready = new System.Runtime.CompilerServices.ConditionalWeakTable<Room, object>();

        internal static void Enable()
        {
            NpcLines.Enable();
            // 管道数据就绪后的第一次 Update 才生成住户（出生点要找出口）
            On.Room.Update += (orig, self) =>
            {
                orig(self);
                if (self.game != null && self.shortcuts != null && !Ready.TryGetValue(self, out _))
                {
                    Ready.Add(self, new object());
                    NpcWorld.For(self.game)?.OnRoomLoaded(self);
                }
            };
            On.Room.Unloaded += (orig, self) =>
            {
                if (self.game != null) NpcWorld.For(self.game)?.OnRoomUnloaded(self);
                orig(self);
            };
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                NpcWorld w = NpcWorld.For(game);
                // 联机时入住只由房主抽，客户端下个周期从房主的存档读
                if (w != null && survived && Online.OnlineModule.IsHost)
                {
                    w.CycleArrivals();
                    w.WriteTo(self);
                }
                NpcUi.Reset();
                orig(self, game, survived, malnourished);
            };
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                orig(self, cam);
                if (self.owner is Player p) self.AddPart(new NpcHud(self, p));
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                NpcUi.Reset();
                orig(self);
            };
            Progression.StoryActions.Register("shop", (a, c) => NpcUi.OpenShop(Core.ContentDb.Str(a, "shop"), c.Player));
        }
    }
}
