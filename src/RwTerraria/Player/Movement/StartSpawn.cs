using RWCustom;

namespace RwTerraria.PlayerSys
{
    // 雨世界的出生点在 1 格高爬道里，泰拉人物进不去且跳下会摔死，所以放在爬道下方的地面出生。
    internal static class StartSpawn
    {
        internal static void Enable()
        {
            On.RainWorldGame.TryGetPlayerStartPos += (On.RainWorldGame.orig_TryGetPlayerStartPos orig, string room, out IntVector2 pos) =>
            {
                bool found = orig(room, out pos);
                if (room == "SU_C04")
                {
                    pos = new IntVector2(15, 5);
                    return true;
                }
                return found;
            };
        }
    }
}
