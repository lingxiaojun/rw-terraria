using System.Text.Json;
using RwTerraria.Common;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 宝藏袋：右键按专家掷出该 Boss 掉落表（tools/tml.ps1 收进 Data/bags.json）里的东西。
    public abstract class BossBag() : RwItem
    {
        public override void SetStaticDefaults()
        {
            ItemID.Sets.BossBag[Type] = true;
            ItemID.Sets.PreHardmodeLikeBossBag[Type] = true;
        }

        

        public override bool CanRightClick() => true;

        public override void ModifyItemLoot(ItemLoot loot)
        {
            using JsonDocument doc = JsonDocument.Parse(Mod.GetFileBytes("Data/bags.json"));
            if (!doc.RootElement.TryGetProperty("rw:" + Name, out JsonElement rules)) return;
            foreach (JsonElement r in rules.EnumerateArray())
            {
                string item = Str(r, "item", null);
                if (item == null || item == "rw:VultureMask" || !RwRecipes.Find(item, out int type)) continue;
                (int num, int den) = Chance(r);
                if (num <= 0) continue;
                int min = Int(r, "expertMin", Int(r, "min", 1)), max = Int(r, "expertMax", System.Math.Max(min, Int(r, "max", min)));
                loot.Add(new CommonDrop(type, den, min, max, num));
            }
        }

        private static (int num, int den) Chance(JsonElement r)
        {
            bool expert = r.TryGetProperty("expertChance", out _);
            string[] p = Str(r, expert ? "expertChance" : "chance", "1").Split('/');
            float c = Num(p[0]) / (p.Length > 1 ? System.Math.Max(1f, Num(p[1])) : 1f);
            if (!expert && c < 0.2f) c *= 1.25f;
            return c >= 1f ? (1, 1) : ((int)System.Math.Round(c * 1000f), 1000);
        }

        private static float Num(string s) => float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture);

        private static string Str(JsonElement r, string key, string fallback) => r.TryGetProperty(key, out JsonElement v) ? v.GetString() : fallback;

        private static int Int(JsonElement r, string key, int fallback) => r.TryGetProperty(key, out JsonElement v) ? v.GetInt32() : fallback;
    }

    public class SuLizardBag() : BossBag();

    public class HiVultureBag() : BossBag();

    public class SpiderQueenBag() : BossBag();

    public class VsVultureBag() : BossBag();

    public class SiCentiwingBag() : BossBag();
}
