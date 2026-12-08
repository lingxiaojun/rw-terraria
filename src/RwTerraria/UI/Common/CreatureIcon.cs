using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.UI
{
    // 图鉴与开发目录共用的生物图标，保证同一只怪外观一致。
    internal static class CreatureIcon
    {
        internal static void Draw(FSprite main, FSprite tint, string monster, MonsterBody body, Rect box)
        {
            tint.isVisible = false;
            if (Custom(main, monster, box, 1f)) return;
            if (body?.Terra != null) { Terra(main, tint, body.Terra, box, 0, body.Terra.Scale); return; }
            Symbol(main, monster, body, box, 1f);
        }

        internal static void Symbol(FSprite main, string monster, MonsterBody body, Rect box, float cap)
        {
            if (Custom(main, monster, box, cap)) return;
            // 卵石不属于生物模板，用珍珠收藏页的卵石标志。
            if (monster == "fp_trial")
            {
                if (!Futile.atlasManager.DoesContainElementWithName("GuidancePebbles"))
                    Futile.atlasManager.LoadAtlas("Atlases/uiSpritesMSC");
                FAtlasElement oracle = Textures.Get("atlas:GuidancePebbles");
                Fit(main, oracle, oracle.sourceSize, box, cap, Color.white);
                return;
            }
            if (body?.Template == null)
            {
                var icon = InactiveSymbol(body?.From);
                if (icon.name == null) { main.isVisible = false; return; }
                if (!Futile.atlasManager.DoesContainElementWithName(icon.name)) Futile.atlasManager.LoadAtlas("Atlases/uiSpritesMSC");
                FAtlasElement inactive = Textures.Get("atlas:" + icon.name);
                Fit(main, inactive, inactive.sourceSize, box, cap, body?.Tint ?? icon.color);
                return;
            }
            var data = new IconSymbol.IconSymbolData(body.Template, AbstractPhysicalObject.AbstractObjectType.Creature, 0);
            FAtlasElement el = Textures.Get("atlas:" + CreatureSymbol.SpriteNameOfCreature(data));
            Color c = body.Tint ?? CreatureSymbol.ColorOfCreature(data);
            Fit(main, el, el.sourceSize, box, cap, new Color(c.r, c.g, c.b, 1f));
        }

        internal static FAtlasElement Of(AbstractCreature ac, out Color color)
        {
            color = Color.white;
            string custom = MonsterSprites.Element(Monsters.Of(ac), "icon");
            if (custom != null) return Futile.atlasManager.GetElementWithName(custom);
            IconSymbol.IconSymbolData data = CreatureSymbol.SymbolDataFromCreature(ac);
            Color c = Combat.MonsterDefs.Of(ac)?.Body?.Tint ?? CreatureSymbol.ColorOfCreature(data);
            color = new Color(c.r, c.g, c.b, 1f);
            return Textures.Get("atlas:" + CreatureSymbol.SpriteNameOfCreature(data));
        }

        // DLC 未启用时模板未注册，只借用它的图标与颜色。
        private static (string name, Color color) InactiveSymbol(string from) => from switch
        {
            "ZoopLizard" => ("Kill_White_Lizard", new Color(0.95f, 0.73f, 0.73f)),
            "EelLizard" => ("Kill_Salamander", new Color(0.02f, 0.78039217f, 0.2f)),
            "JungleLeech" => ("Kill_Leech", new Color(0.1f, 0.7f, 0.1f)),
            "TerrorLongLegs" => ("Kill_Daddy", new Color(0.3f, 0f, 1f)),
            "MotherSpider" => ("Kill_BigSpider", new Color(0.1f, 0.7f, 0.1f)),
            "StowawayBug" => ("Kill_Stowaway", new Color(0.36862746f, 0.36862746f, 37f / 85f)),
            "AquaCenti" => ("Kill_Centiwing", Color.blue),
            "MirosVulture" => ("Kill_MirosBird", new Color(46f / 51f, 0.05490196f, 0.05490196f)),
            "ScavengerElite" => ("Kill_ScavengerElite", global::Menu.Menu.MenuRGB(global::Menu.Menu.MenuColors.MediumGrey)),
            "SpitLizard" => ("Kill_Spit_Lizard", new Color(0.55f, 0.4f, 0.2f)),
            "Inspector" => ("Kill_Inspector", new Color(38f / 85f, 46f / 51f, 0.76862746f)),
            "Yeek" => ("Kill_Yeek", new Color(0.9f, 0.9f, 0.9f)),
            "BigJelly" => ("Kill_BigJellyFish", new Color(1f, 0.85f, 0.7f)),
            "TrainLizard" => ("Kill_Standard_Lizard", new Color(0.3f, 0f, 1f)),
            "ScavengerKing" => ("Kill_ScavengerKing", global::Menu.Menu.MenuRGB(global::Menu.Menu.MenuColors.MediumGrey)),
            _ => (null, Color.white)
        };

        internal static void Terra(FSprite main, FSprite tint, TerraSpec s, Rect box, int frame, float cap)
        {
            Vector2 size = Textures.Size(s.Sprite);
            int fh = Mathf.Max(1, Mathf.RoundToInt(size.y / s.Frames));
            FAtlasElement el = Textures.Part(s.Sprite, 0, fh * frame, (int)size.x, fh);
            Fit(main, el, new Vector2(size.x, fh), box, cap, new Color(1f, 1f, 1f, (255 - s.Alpha) / 255f));
            Color32 c = s.Color;
            int top = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (!s.HasColor || top <= 0) return;
            Fit(tint, el, new Vector2(size.x, fh), box, cap, new Color(c.r / (float)top, c.g / (float)top, c.b / (float)top, Mathf.Clamp01(Mathf.Max(top / 255f * 0.6f, c.a / 255f))));
        }

        internal static void Fit(FSprite sprite, FAtlasElement element, Vector2 size, Rect box, float cap, Color color)
        {
            float scale = Mathf.Min(cap, Mathf.Min(box.width / size.x, box.height / size.y));
            Ui.Stretch(sprite, element, Mathf.Round(box.center.x - size.x * scale / 2f), Mathf.Round(box.center.y - size.y * scale / 2f), size.x * scale, size.y * scale, color);
        }

        private static bool Custom(FSprite sprite, string monster, Rect box, float cap)
        {
            string icon = MonsterSprites.Element(monster, "icon");
            if (icon == null) return false;
            FAtlasElement element = Futile.atlasManager.GetElementWithName(icon);
            Fit(sprite, element, element.sourceSize, box, cap, Color.white);
            return true;
        }
    }
}
