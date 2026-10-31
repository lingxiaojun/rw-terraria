using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 魔力星：右上角竖排，每星 20 点。
    internal sealed class ManaDisplay
    {
        private const string Dir = "Images/UI/PlayerResourceSets/FancyClassic/";
        private const int ManaPerStar = 20, MaxStars = 20;

        private readonly FSprite[] _panels = new FSprite[MaxStars], _fills = new FSprite[MaxStars];

        internal ManaDisplay(FContainer back, FContainer front)
        {
            for (int i = 0; i < MaxStars; i++)
            {
                _panels[i] = Ui.Sprite(back);
                _fills[i] = Ui.Sprite(front);
                _fills[i].anchorX = _fills[i].anchorY = 0.5f;
            }
        }

        internal void Draw(PlayerMana m, float cursorScale)
        {
            int max = m.ManaMax2, count = Mathf.Clamp(max / ManaPerStar, 0, MaxStars), lastFilling = m.Mana / ManaPerStar;
            var pos = new Vector2(Ui.W - 40f, 22f);
            var fillPos = pos + new Vector2(15f, 16f);
            for (int i = 0; i < MaxStars; i++)
            {
                if (i >= count) { _panels[i].isVisible = _fills[i].isVisible = false; continue; }
                string tex = count == 1 ? Dir + "Star_Single" : i == 0 ? Dir + "Star_A" : i == count - 1 ? Dir + "Star_C" : Dir + "Star_B";
                Ui.Put(_panels[i], tex, pos.x, pos.y, 1f, Color.white);
                pos.y += Textures.Size(tex).y;

                string fillTex = Dir + "Star_Fill";
                float fill = Mathf.InverseLerp(ManaPerStar * i, ManaPerStar * (i + 1), m.Mana);
                float scale = fill + (i == lastFilling && fill > 0f ? cursorScale - 1f : 0f);
                FSprite f = _fills[i];
                f.element = Textures.Get(fillTex);
                f.scale = scale;
                f.x = Mathf.Round(fillPos.x);
                f.y = Ui.H - Mathf.Round(fillPos.y);
                f.isVisible = scale > 0f;
                fillPos.y += Textures.Size(fillTex).y - 2f;
            }
        }
    }
}
