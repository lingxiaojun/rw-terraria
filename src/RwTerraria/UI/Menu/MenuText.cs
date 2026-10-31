using System.Collections.Generic;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.UI
{
    // 菜单文字排版：按宽度换行（空格分词的语言在词间断开，中日文逐字断开，句读不放行首），以及缩小字号塞进固定宽度。
    internal static class MenuText
    {
        internal static List<string> Wrap(string text, float scale, float max)
        {
            var lines = new List<string>();
            string line = "";
            foreach (char ch in text)
            {
                string next = line + ch;
                if (line.Length == 0 || NoLineStart(ch) || TerraText.Measure(next, TerraFontId.MouseText, scale).x <= max) { line = next; continue; }
                int sp = line.LastIndexOf(' ');
                if (sp > 0 && Wordy(ch) && Wordy(line[line.Length - 1]) && IsWord(line, sp + 1))
                {
                    lines.Add(line.Substring(0, sp));
                    line = line.Substring(sp + 1) + ch;
                }
                else
                {
                    lines.Add(line.TrimEnd());
                    line = ch == ' ' ? "" : ch.ToString();
                }
            }
            if (line.Length > 0) lines.Add(line);
            return lines;
        }

        internal static float Fit(string text, float scale, float max)
        {
            float w = TerraText.Measure(text, TerraFontId.MouseText, scale).x;
            return w > max && w > 0f ? scale * max / w : scale;
        }

        private static bool NoLineStart(char c) => "。，、；：！？）》」』”’.,;:!?)".IndexOf(c) >= 0;

        private static bool Wordy(char c) => c != ' ' && c < 0x2E80;

        private static bool IsWord(string s, int from)
        {
            for (int i = from; i < s.Length; i++)
                if (!Wordy(s[i])) return false;
            return true;
        }
    }
}
