using RwTerraria.Core;
using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed class BuffDisplay
    {
        private const float X = 32f, Y = 76f, Dx = 38f, Dy = 50f;
        private const int PerRow = 11;

        private readonly FContainer _icons, _text;
        private readonly List<FSprite> _sprites = new List<FSprite>();
        private readonly List<TextView> _times = new List<TextView>();
        private readonly Dictionary<int, float> _alpha = new Dictionary<int, float>();
        private bool _misc;
        private int _perColumn;

        internal BuffDisplay(FContainer icons, FContainer text)
        {
            _icons = icons;
            _text = text;
        }

        private static bool Custom(int type) => type >= Items.RwItems.FirstId;

        private static string Tex(int type) => Custom(type) ? IdStrings.Of("items/sprites/buff_", type, ".png") : IdStrings.Of("Images/Buff_", type);

        internal void Layout(bool misc, int perColumn)
        {
            _misc = misc;
            _perColumn = perColumn;
        }

        private Vector2 Pos(int i) => _misc
            ? new Vector2(Ui.W - 84f - i / _perColumn * 46f, Ui.EquipTop + 247f + i % _perColumn * 46f)
            : new Vector2(X + i % PerRow * Dx, Y + i / PerRow * Dy);

        internal int Hover(PlayerBuffs b, Vector2 mouse)
        {
            for (int i = 0; i < b.Active.Count; i++)
            {
                Vector2 p = Pos(i), size = Textures.Size(Tex(b.Active[i].Type));
                if (mouse.x > p.x && mouse.x < p.x + size.x && mouse.y > p.y && mouse.y < p.y + size.y) return b.Active[i].Type;
            }
            return 0;
        }

        internal int Draw(Player player, PlayerBuffs b, bool show, Vector2 mouse, int frames)
        {
            int n = show ? b.Active.Count : 0, hovered = 0;
            while (_sprites.Count < n)
            {
                _sprites.Add(Ui.Sprite(_icons));
                _times.Add(new TextView(_text, TerraFontId.ItemStack));
            }
            for (int i = 0; i < _sprites.Count; i++)
            {
                if (i >= n) { _sprites[i].isVisible = false; _times[i].Hide(); continue; }
                PlayerBuffs.Buff buff = b.Active[i];
                string tex = Tex(buff.Type);
                Vector2 p = Pos(i), size = Textures.Size(tex);
                bool hover = mouse.x > p.x && mouse.x < p.x + size.x && mouse.y > p.y && mouse.y < p.y + size.y;
                if (hover) hovered = buff.Type;
                float alpha = _alpha.TryGetValue(buff.Type, out float al) ? al : 0.4f;
                for (int f = 0; f < frames; f++) alpha = Mathf.Clamp(alpha + (hover ? 0.1f : -0.05f), _misc ? 0.65f : 0.4f, 1f);
                _alpha[buff.Type] = alpha;
                float a = alpha * 255f;
                Ui.Put(_sprites[i], tex, p.x, p.y, 1f, Ui.Pm(a, a, a, a));
                string text = MinionCount(player, buff.Type) ?? Combat.CentiArmor.BuffText(player, buff.Type) ?? (buff.Time > 2f && ShowsTime(buff.Type) ? Duration((int)(buff.Time / 60f)) : null);
                if (text != null) _times[i].Show(text, p.x, p.y + size.y, 0.8f, Ui.Pm(a, a, a, a));
                else _times[i].Hide();
            }
            return hovered;
        }

        private static bool ShowsTime(int type)
        {
            EquipData.BuffDef d = EquipData.Buff(type);
            return d == null || !d.NoTimeDisplay && !d.VanityPet && !d.LightPet;
        }

        private static string MinionCount(Player player, int buff)
        {
            int n = 0;
            foreach (Projectiles.Proj pr in Projectiles.ProjectileHost.For(player).All)
            {
                int t = pr.Type;
                bool dragonPart = Projectiles.Ai121StardustDragon.IsDragon(t) && t != Projectiles.Ai121StardustDragon.HeadOf(t) + 1;
                if (pr.Active && pr.Def.Minion && !dragonPart && Projectiles.Minions.BuffOf(t) == buff) n++;
            }
            return n > 0 ? "x" + n : null;
        }

        internal static List<TipLine> Tooltip(Player player, int type)
        {
            if (Custom(type)) return new List<TipLine> { new TipLine(Lang.Get("buff." + type)), new TipLine(type == Combat.CentiArmor.ChargeBuff ? Combat.CentiArmor.ChargeLine(player) ?? "" : Lang.Get("buff." + type + ".tip")) };
            string key = EquipData.Buff(type)?.Key;
            var l = new List<TipLine> { new TipLine(key != null ? TerraLang.Get("BuffName." + key) : "Buff " + type) };
            if (key == null) return l;
            string desc = "BuffDescription." + key;
            if (type == PlayerBuffs.WellFedBuff && Progression.WorldOptions.Difficulty != Progression.Difficulty.Classic && TerraLang.Has(desc + "_Expert")) desc += "_Expert";
            string text = TerraLang.Get(desc);
            if (type == PlayerBuffs.ManaSickness) text += (int)(PlayerStats.Of(player).Num("manaSickReduction") * 100f) + 1 + "%";
            foreach (string line in text.Split('\n'))
                if (line.Length > 0) l.Add(new TipLine(line));
            return l;
        }

        private static string Duration(int seconds)
        {
            var t = System.TimeSpan.FromSeconds(seconds);
            if (t.Days > 0) return Unit(t.Days, t > System.TimeSpan.FromDays(1), "Misc.ShortDays");
            if (t.Hours > 0) return Unit(t.Hours, t > System.TimeSpan.FromHours(1), "Misc.ShortHours");
            if (t.Minutes > 0) return Unit(t.Minutes, t > System.TimeSpan.FromMinutes(1), "Misc.ShortMinutes");
            return t.Seconds + " " + TerraLang.Get("Misc.ShortSeconds");
        }

        private static string Unit(int n, bool over, string key) => (over ? n + 1 : n) + " " + TerraLang.Get(key);
    }
}
