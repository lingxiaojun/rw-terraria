using System.Collections.Generic;

namespace RwTerraria.Items
{
    // 蜈蚣节甲一族的物品；节索与胸铠的 Data 记节数。
    internal static class CentiItems
    {
        internal const int Cord = 100128, Shell = 100129, RedShell = 100130, Mail = 100131, RedMail = 100132;
        internal const int HelmBase = 100133, LegsBase = 100141;
        internal const string SetKey = "item.centiSet";
        internal const int Conduct = 0, Corona = 1, Startle = 2, Repel = 3;
        internal const int Friction = 0, Piezo = 1, Rest = 2, Muscle = 3;

        internal static bool IsHelm(int t) => t >= HelmBase && t < HelmBase + 8;
        internal static bool IsLegs(int t) => t >= LegsBase && t < LegsBase + 8;
        internal static bool IsMail(int t) => t == Mail || t == RedMail;
        internal static bool IsArmor(int t) => IsHelm(t) || IsLegs(t) || IsMail(t);
        internal static bool IsRed(int t) => t == RedMail || IsHelm(t) && t >= HelmBase + 4 || IsLegs(t) && t >= LegsBase + 4;
        internal static int Form(int t) => (t - (IsHelm(t) ? HelmBase : LegsBase)) % 4;

        internal static int SetPart(int t) => IsHelm(t) ? HelmBase : IsLegs(t) ? LegsBase : IsMail(t) ? Mail : t;

        private static readonly string[] HelmSprites = { "conduct", "corona", "startle", "repel" }, LegSprites = { "friction", "piezo", "rest", "muscle" };

        internal static string WornSheet(int t, int plates)
        {
            string dir = "items/sprites/" + (IsRed(t) ? "red_" : "");
            if (IsHelm(t)) return dir + "centi_helm_" + HelmSprites[Form(t)] + "_worn" + (IsRed(t) && (plates & 1) == 0 ? "_bare" : "") + ".png";
            if (IsLegs(t)) return dir + "centi_legs_worn" + (IsRed(t) && (plates & 8) == 0 ? "_bare" : "") + ".png";
            return dir + "centi_mail_worn" + (IsRed(t) ? "_" + ((plates & 2) != 0 ? "f" : "") + ((plates & 4) != 0 ? "b" : "") : "") + ".png";
        }

        internal static int Segments(ItemStack s) => s?.Data != null && int.TryParse(s.Data, out int n) ? n : 0;
    }
}
