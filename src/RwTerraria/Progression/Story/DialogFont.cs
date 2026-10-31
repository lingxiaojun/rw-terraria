using HUD;
using RWCustom;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 西文字体没有汉字：台词含 CJK 时把对话框标签换成中文字体（含西文字形）
    internal static class DialogFont
    {
        internal static void Ensure(DialogBox box, string text)
        {
            if (box?.label == null || !HasCjk(text)) return;
            InGameTranslator.LanguageID lang = Custom.rainWorld.inGameTranslator.currentLanguage;
            if (InGameTranslator.LanguageID.UsesLargeFont(lang)) return;
            string font = ChineseFont();
            if (box.label._fontName == font) return;
            if (!Futile.atlasManager.DoesContainFontWithName(font)) InGameTranslator.LoadFonts(InGameTranslator.LanguageID.Chinese, null);
            if (!Futile.atlasManager.DoesContainFontWithName(font)) { Log.Warn("dialog font: " + font + " not available"); return; }
            FLabel old = box.label;
            var label = new FLabel(font, "") { alignment = old.alignment, anchorX = old.anchorX, anchorY = old.anchorY };
            FContainer c = old.container;
            if (c != null)
            {
                c.AddChildAtIndex(label, c.GetChildIndex(old));
                old.RemoveFromContainer();
            }
            box.label = label;
            Log.Info("dialog font: switched to " + font);
        }

        private static string ChineseFont()
        {
            string s = LocalizationTranslator.LangShort(InGameTranslator.LanguageID.Chinese);
            return ModManager.NonPrepackagedModsInstalled && ModManager.InitializationScreenFinished ? "font" + s + "Full" : "font" + s;
        }

        private static bool HasCjk(string s)
        {
            foreach (char ch in s ?? "")
                if (ch >= 0x2E80) return true;
            return false;
        }
    }
}
