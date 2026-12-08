namespace RwTerraria.PlayerSys
{
    // 清零雨世界输入，身体交给 TerraBody 模拟；进管道只能直接设置 enteringShortCut。
    internal static class MovementModule
    {
        internal static readonly Player.InputPackage Neutral = new Player.InputPackage(false, Options.ControlSetup.Preset.None, 0, 0, false, false, false, false, false);

        internal static void Enable()
        {
            On.Water.ThroughSurfaceSound += (orig, self, chunk) =>
            {
                if (chunk?.owner is Player pl && TerraBody.Of(pl) != null) return;
                orig(self, chunk);
            };
            On.Player.Update += (orig, self, eu) =>
            {
                TerraBody body = TerraBody.Of(self);
                body?.BeforeUpdate();
                orig(self, eu);
                if (body == null) return;
                body.Tick();
            };
            On.Player.checkInput += (orig, self) =>
            {
                orig(self);
                TerraBody body = TerraBody.Of(self);
                if (body == null) return;
                self.input[0] = body.GuardHeld ? body.GuardInput() : Neutral;
                // 雨世界随后会加 1，使它读到的"没碰输入"时长由泰拉输入决定；残魂不算闲着，免得关上避难所门
                self.touchedNoInputCounter = PlayerStats.Of(self).CanInteract ? Core.TerraInput.IdleTicks - 1 : 0;
            };
            On.Player.SpitOutOfShortCut += (orig, self, pos, newRoom, spitOutAllSticks) =>
            {
                orig(self, pos, newRoom, spitOutAllSticks);
                TerraBody.Of(self)?.NotePipeExit(pos, newRoom);
            };
            On.Player.SuperHardSetPosition += (orig, self, pos) =>
            {
                orig(self, pos);
                TerraBody.Of(self)?.RequestResync();
            };
            // 泰拉身体静止时位置完全不变，捕食者会把它当作不动的猎物放弃；清零该计数让捕食者照常进攻
            On.PreyTracker.TrackedPrey.Update += (orig, self) =>
            {
                orig(self);
                if (self.critRep.representedCreature.realizedCreature is Player p && PlayerSys.TerraPlayerState.For(p).DrivenByTerraMovement)
                    self.atPositionButCantSeeCounter = 0;
            };
            PlayerContact.Enable();
            RwLanding.Enable();
            StartSpawn.Enable();
        }
    }
}
