namespace RwTerraria.PlayerSys
{
    // 交互：右键拾取雨世界实物、进管道口；避难所按雨世界规则自动关门，"没有输入"和"按住下"按泰拉输入判断。
    internal static class InteractModule
    {
        internal static void Enable()
        {
            RwGrasps.Enable();
            RwPickup.Enable();
            HeldRwObject.Enable();
            PipeInteract.Enable();
            ShelterAuto.Enable();
        }
    }
}
