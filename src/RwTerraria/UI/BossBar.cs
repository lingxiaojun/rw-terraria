using RwTerraria.Core;
using RwTerraria.Bosses;
using RwTerraria.Combat;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // Boss 大血条：UI_BossBar 纵向 6 帧，0 外框、1 填充末端、2 填充、3 底（4、5 为护盾，未用）。
    internal sealed class BossBar
    {
        private const string Tex = "Images/UI/UI_BossBar";
        private const int Frames = 6, FillW = 456, FillH = 22, FillX = 32, FillY = 24;

        private readonly FSprite _back, _fill, _edge, _frame, _icon;
        private readonly TextView _now, _slash, _max;

        internal BossBar(FContainer back, FContainer front)
        {
            _back = Ui.Sprite(back);
            _fill = Ui.Sprite(back);
            _edge = Ui.Sprite(back);
            _frame = Ui.Sprite(front);
            _icon = Ui.Sprite(front);
            _now = new TextView(front, TerraFontId.ItemStack);
            _slash = new TextView(front, TerraFontId.ItemStack);
            _max = new TextView(front, TerraFontId.ItemStack);
        }

        internal void Draw(Boss boss)
        {
            CreatureHealth h = boss?.Health;
            if (h == null) { Hide(); return; }
            Vector2 size = Textures.Size(Tex);
            int w = (int)size.x, fh = (int)size.y / Frames;
            float x = Mathf.Round(Ui.W / 2f - FillW / 2f) - FillX, y = Mathf.Round(Ui.H - 50f - FillH / 2f) - FillY;
            if (!boss.BarLife(out int lifeNow, out int lifeMax)) { Hide(); return; }
            int fill = (int)(FillW * Mathf.Clamp01((float)lifeNow / Mathf.Max(1, lifeMax)));
            fill -= fill % 2;

            Ui.Stretch(_back, Textures.Part(Tex, 0, fh * 3, w, fh), x, y, w, fh, new Color(1f, 1f, 1f, 0.2f));
            Ui.Stretch(_fill, Textures.Part(Tex, FillX, fh * 2 + FillY, 2, FillH), x + FillX, y + FillY, fill, FillH, Color.white);
            _fill.isVisible = fill > 0;
            Ui.Stretch(_edge, Textures.Part(Tex, FillX, fh + FillY, 2, FillH), x + FillX + fill - 2f, y + FillY, 2f, FillH, Color.white);
            _edge.isVisible = fill > 0;
            Ui.Stretch(_frame, Textures.Part(Tex, 0, 0, w, fh), x, y, w, fh, Color.white);

            string icon = Creatures.MonsterSprites.Element(boss.Def.Monster, "icon");
            if (icon != null)
            {
                FAtlasElement e = Futile.atlasManager.GetElementWithName(icon);
                Vector2 c = new Vector2(x + 4f + 13f, y + 20f + 14f);
                Ui.Stretch(_icon, e, c.x - e.sourceSize.x / 2f, c.y - e.sourceSize.y / 2f, e.sourceSize.x, e.sourceSize.y, Color.white);
            }
            else _icon.isVisible = false;

            float cx = x + FillX + FillW / 2, cy = y + FillY + FillH / 2 + 1f;
            string now = lifeNow.ToString(), max = lifeMax.ToString();
            Vector2 ss = _slash.Measure("/", 1f), ns = _now.Measure(now, 1f), ms = _max.Measure(max, 1f);
            _slash.Show("/", cx - ss.x / 2f, cy - ss.y / 2f, 1f, Color.white);
            _now.Show(now, cx - 5f - ns.x, cy - ns.y / 2f, 1f, Color.white);
            _max.Show(max, cx + 5f, cy - ms.y / 2f, 1f, Color.white);
        }

        internal void Hide()
        {
            _back.isVisible = _fill.isVisible = _edge.isVisible = _frame.isVisible = _icon.isVisible = false;
            _now.Hide();
            _slash.Hide();
            _max.Hide();
        }
    }
}
