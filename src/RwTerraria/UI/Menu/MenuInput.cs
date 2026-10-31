using UnityEngine;

namespace RwTerraria.UI
{
    // 自绘菜单共用的点击与文字输入；测试可模拟一次点击或直接输入一段文字。
    internal static class MenuInput
    {
        internal static bool SimulatedMouseDown;
        internal static string SimulatedText;

        internal static bool Clicked()
        {
            bool c = SimulatedMouseDown || Input.GetMouseButtonDown(0);
            SimulatedMouseDown = false;
            return c;
        }

        internal static string TypedText()
        {
            string s = Input.inputString;
            if (SimulatedText != null) { s += SimulatedText; SimulatedText = null; }
            return s;
        }
    }

    internal sealed class TextInput
    {
        internal string Text = "";
        internal int MaxLength = 20;

        internal void Update()
        {
            Input.imeCompositionMode = IMECompositionMode.On;
            foreach (char ch in MenuInput.TypedText())
            {
                if (ch == '\b') { if (Text.Length > 0) Text = Text.Substring(0, Text.Length - 1); }
                else if (!char.IsControl(ch) && Text.Length < MaxLength) Text += ch;
            }
        }

        internal string Display(float time) => Text + Input.compositionString + ((int)(time * 2f) % 2 == 0 ? "|" : " ");

        internal static void Release() => Input.imeCompositionMode = IMECompositionMode.Auto;
    }
}
