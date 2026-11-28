using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed class SavingsView
    {
        private readonly FSprite _piggy, _safe;
        private readonly TextView _label;
        private readonly FSprite[] _coins = new FSprite[4];
        private readonly TextView[] _counts = new TextView[4];

        internal SavingsView(FContainer icons, FContainer text)
        {
            _safe = Ui.Sprite(icons);
            _piggy = Ui.Sprite(icons);
            _label = new TextView(text, TerraFontId.MouseText);
            for (int i = 0; i < 4; i++)
            {
                _coins[i] = Ui.Sprite(icons);
                _counts[i] = new TextView(text, TerraFontId.ItemStack);
            }
        }

        internal void Hide()
        {
            _piggy.isVisible = _safe.isVisible = false;
            _label.Hide();
            for (int i = 0; i < 4; i++) { _coins[i].isVisible = false; _counts[i].Hide(); }
        }

        internal void Draw(PlayerInventory inv, float x, float y, bool horizontal, Color labelColor)
        {
            long bank = Coins.Sum(inv.Bank), safe = Coins.Sum(inv.Safe), all = bank + safe;
            if (all <= 0) { Hide(); return; }
            Box(_safe, safe > 0 ? 346 : 0, x + 80f, y + 50f);
            Box(_piggy, bank > 0 ? 87 : 0, x + 70f, y + 60f);
            string label = TerraLang.Interface(66);
            _label.Show(label, x, y + 40f, 1f, labelColor);
            float labelW = _label.Measure(label, 1f).x, line = _counts[0].Measure("0", 1f).y;
            long[] split = { all / 1000000, all / 10000 % 100, all / 100 % 100, all % 100 };
            for (int i = 0; i < 4; i++)
            {
                int count = (int)System.Math.Min(999L, split[i]);
                CoinAnim.State st = CoinAnim.Saving(i, count);
                Vector2 at = horizontal ? new Vector2(x + labelW + 24f * i + 45f, y + 50f) : new Vector2(x + 11f + 24f * i, y + 75f);
                string tex = "Images/Coin_" + (3 - i);
                Vector2 size = Textures.Size(tex);
                int fw = (int)size.x, fh = (int)size.y / 8;
                Ui.Stretch(_coins[i], Textures.Part(tex, 0, st.Frame * fh, fw, fh), at.x - fw / 2f, at.y - st.YOffset - fh / 2f, fw, fh, Color.white);
                float s = 0.75f * st.TextScale, tx = horizontal ? at.x - 11f : x + 24f * i + (i == 0 && count > 99 ? -6f : 0f);
                _counts[i].Show(count.ToString(), tx, at.y + line * 0.75f - line * s, s, Color.white);
            }
        }

        private static void Box(FSprite s, int item, float cx, float cy)
        {
            if (item == 0) { s.isVisible = false; return; }
            string tex = new ItemStack(item).Texture;
            Vector2 size = Textures.Size(tex) * 0.65f;
            Ui.Stretch(s, Textures.Part(tex, 0, 0, (int)Textures.Size(tex).x, (int)Textures.Size(tex).y), cx - size.x / 2f, cy - size.y / 2f, size.x, size.y, Color.white);
        }
    }
}
