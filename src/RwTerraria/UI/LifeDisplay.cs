using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed class LifeDisplay
    {
        private const string Dir = "Images/UI/PlayerResourceSets/FancyClassic/";
        private const int LifePerHeart = 20, MaxHearts = 20, Bubbles = 10;

        private readonly FSprite[] _panels = new FSprite[MaxHearts], _fills = new FSprite[MaxHearts], _bubbles = new FSprite[Bubbles];
        private readonly TextView _label, _value;
        // 读数逐帧画，只在数值变了时重新拼字
        private int _life = -1, _max = -1;
        private string _title, _text, _widest;

        internal LifeDisplay(FContainer back, FContainer front, FContainer text)
        {
            for (int i = 0; i < MaxHearts; i++)
            {
                _panels[i] = Ui.Sprite(back);
                _fills[i] = Ui.Sprite(front);
                _fills[i].anchorX = _fills[i].anchorY = 0.5f;
            }
            for (int i = 0; i < Bubbles; i++) _bubbles[i] = Ui.Sprite(front);
            _label = new TextView(text, TerraFontId.MouseText);
            _value = new TextView(text, TerraFontId.MouseText);
        }

        internal void Draw(PlayerHealth h, float cursorScale, Color textColor, Vector2? headTop, bool inventory)
        {
            int fruits = Mathf.Max(0, (h.MaxLife - 400) / 5);
            float perHeart = fruits > 0 ? h.MaxLife / 20f : LifePerHeart;
            int row1 = Mathf.Clamp((int)(h.LifeMax2 / perHeart), 0, 10), row2 = Mathf.Clamp((int)((h.LifeMax2 - 200) / perHeart), 0, 10);
            int lastPanel = row1 + row2 - 1, lastFilling = (int)(h.Life / perHeart);
            var anchor = new Vector2(Ui.W - 300f + 4f, 15f + 6f);

            Vector2 center = anchor + new Vector2(-4f, 3f) + new Vector2(130f, -24f);
            if (h.Life != _life || h.LifeMax2 != _max || UiStrings.Life != _title)
            {
                _life = h.Life;
                _max = h.LifeMax2;
                _title = UiStrings.Life;
                _text = _life + "/" + _max;
                _widest = _title + " " + _max + "/" + _max;
            }
            string value = _text;
            float whole = _label.Measure(_widest, 1f).x;
            _label.Show(UiStrings.Life, center.x - whole / 2f, center.y, 1f, textColor);
            _value.Show(value, center.x + whole / 2f - _value.Measure(value, 1f).x, center.y, 1f, textColor);

            int n = 0;
            for (int row = 0; row < 2; row++)
            {
                int count = row == 0 ? row1 : row2, first = row * 10, last = first + count - 1;
                Vector2 pos = anchor + new Vector2(0f, 28f * row);
                Vector2 fillPos = pos + new Vector2(15f, 15f);
                for (int i = first; i <= last; i++, n++)
                {
                    string tex = Dir + "Heart_Left";
                    Vector2 off = Vector2.zero;
                    if (i == last && i == first) { tex = Dir + "Heart_Single_Fancy"; off = new Vector2(-4f, -4f); }
                    else if (i == last && last == lastPanel) { tex = Dir + "Heart_Right_Fancy"; off = new Vector2(-8f, -4f); }
                    else if (i == last) tex = Dir + "Heart_Right";
                    else if (i != first) tex = Dir + "Heart_Middle";
                    Vector2 size = Textures.Size(tex);
                    float fade = Ui.PipeFade(pos.x + off.x, pos.y + off.y, size.x, size.y);
                    Ui.Put(_panels[n], tex, pos.x + off.x, pos.y + off.y, 1f, new Color(1f, 1f, 1f, fade));
                    pos.x += size.x;

                    string fillTex = i < fruits ? Dir + "Heart_Fill_B" : Dir + "Heart_Fill";
                    float fill = Mathf.InverseLerp(perHeart * i, perHeart * (i + 1), h.Life);
                    float scale = fill + (i == lastFilling && fill > 0f ? cursorScale - 1f : 0f);
                    FSprite f = _fills[n];
                    f.element = Textures.Get(fillTex);
                    f.color = new Color(1f, 1f, 1f, fade);
                    f.scale = scale;
                    f.x = Mathf.Round(fillPos.x);
                    f.y = Ui.H - Mathf.Round(fillPos.y);
                    f.isVisible = scale > 0f;
                    fillPos.x += Textures.Size(fillTex).x + 2f;
                }
            }
            for (; n < MaxHearts; n++) _panels[n].isVisible = _fills[n].isVisible = false;

            bool show = headTop.HasValue && h.Breath < h.BreathMax && !h.Dead;
            int bubbles = Mathf.Min(Bubbles, h.BreathMax / 20);
            Vector2 bh = Textures.Size("Images/Bubble");
            for (int i = 1; i <= Bubbles; i++)
            {
                FSprite b = _bubbles[i - 1];
                if (!show || i > bubbles) { b.isVisible = false; continue; }
                float a = 255f, s = 1f;
                if (h.Breath < i * 20)
                {
                    float frac = (h.Breath - (i - 1) * 20) / 20f;
                    a = Mathf.Max(30f, 30f + 225f * frac);
                    s = Mathf.Max(0.75f, frac / 4f + 0.75f);
                }
                Vector2 v = headTop.Value + new Vector2(0f, (inventory ? Core.TerraScale.PlayerH - 20f : -100f) * Core.TerraScale.Px);
                Ui.Put(b, "Images/Bubble", v.x + 26f * (i - 1) - 125f, v.y + 32f + (bh.y - bh.y * s) / 2f, s, Ui.Pm(a, a, a, a));
            }
        }
    }
}
