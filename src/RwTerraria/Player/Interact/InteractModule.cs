namespace RwTerraria.PlayerSys
{
    // 玩家与雨世界实物、管道、避难所、床和坐骑的交互。
    internal static class InteractModule
    {
        internal static void Enable()
        {
            RwGrasps.Enable();
            RwPickup.Enable();
            Items.CritterItems.Enable();
            HeldRwObject.Enable();
            PipeInteract.Enable();
            ShelterAuto.Enable();
            BedSleep.Enable();
            Riding.Enable();
        }
    }
}
