using RwTerraria.Combat;

namespace RwTerraria.PlayerSys
{
    // 玩家的泰拉攻击通知会记仇的生物（拾荒者声望、哨站、商队）：泰拉武器、弹幕、召唤物的命中都算致命攻击。
    // 投掷的雨世界实物按 Weapon 自己发事件，命中期间置 Quiet 免得重复。
    internal static class PlayerSocial
    {
        internal static bool Quiet;

        internal static void Enable()
        {
            CreatureHealth.OnPlayerStrike += (p, c, dealt) =>
            {
                if (Quiet || c.room == null || c.room.socialEventRecognizer == null) return;
                c.room.socialEventRecognizer.SocialEvent(SocialEventRecognizer.EventID.LethalAttack, p, c, null);
                p.SessionRecord?.BreakPeaceful(c);
            };
        }
    }
}
