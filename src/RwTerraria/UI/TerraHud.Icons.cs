using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.UI
{
    // 物品栏旁的图标（地图按钮、其他页、防御）与提示框。
    internal sealed partial class TerraHud
    {
        private string DrawMapIcons(bool show, Vector2 m, int style)
        {
            int was = _mapIconHover;
            _mapIconHover = -1;
            string tip = null;
            string[] tips = { "hud.mapIcon.fullscreen", "hud.mapIcon.close", "hud.mapIcon.minimap", "hud.mapIcon.overlay" };
            for (int k = 0; k < 4; k++)
            {
                if (!show) { _mapIcons[k].isVisible = false; continue; }
                float x = Ui.W - 440f + k * 32f, y = 40f;
                bool over = Ui.In(m, x, y, 32f, 30f);
                float a = over ? 255f : k > 0 && style == k - 1 ? 200f : 120f;
                Ui.Put(_mapIcons[k], "Images/Map_" + (k + (over ? 4 : 0)), x, y, 1f, Ui.Pm(a, a, a, a));
                if (over) { _mapIconHover = k; tip = Lang.Get(tips[k]); }
            }
            if (_mapIconHover != was && _mapIconHover >= 0) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            return tip;
        }

        private void MapIconClicked(int k)
        {
            if (k == 0) FullMap.Current?.SetOpen(true, false);
            else
            {
                TerraSettings.MapStyle = k - 1;
                TerraSettings.Save();
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            }
        }

        private void CycleMapStyle()
        {
            TerraSettings.MapStyle = (TerraSettings.MapStyle + 1) % 3;
            TerraSettings.Save();
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }

        private void ToggleInfo(int icon)
        {
            if (!TerraSettings.HiddenInfo.Remove(icon)) TerraSettings.HiddenInfo.Add(icon);
            TerraSettings.Save();
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }

        private bool _miscIconHover;

        private bool DrawMiscIcon(bool show, Vector2 m)
        {
            if (!show) { _miscIcon.isVisible = _miscHover.isVisible = _miscIconHover = false; return false; }
            Vector2 p = MiscIconPos;
            bool hover = Inv.Mouse == null && Ui.In(m, p.x, p.y, 40f, 40f);
            if (hover && !_miscIconHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _miscIconHover = hover;
            Ui.Put(_miscIcon, ShowMisc ? "Images/UI/DisplaySlots_3" : "Images/UI/DisplaySlots_2", p.x, p.y, 0.9f, Color.white);
            if (hover) Ui.Put(_miscHover, "Images/UI/DisplaySlots_6", p.x - 2f * 0.9f, p.y - 2f * 0.9f, 0.9f, Color.white);
            else _miscHover.isVisible = false;
            return hover;
        }

        // 空杂项栏的提示图（Extra_54 的帧号）与悬停名（LegacyInterface），按 miscEquips 下标
        private static readonly int[] MiscHintFrame = { 10, 17, 7, 13, 4 };
        private static readonly int[] MiscTip = { 92, 94, 93, 91, 90 };

        private float DrawFit(int id, float x, float y, float s, ItemStack item, ItemStack held, Color glow)
        {
            bool fits = held == null || id < Equip || InventorySlots.Movement(Inv, id, held) >= 0 || item?.Type == held.Type;
            bool show = held != null && id >= Equip && fits && item?.Type != held.Type;
            if (show && !_glow.ContainsKey(id)) _glow[id] = Ui.Sprite(_back);
            if (_glow.TryGetValue(id, out FSprite g))
            {
                g.isVisible = show;
                if (show) Ui.Put(g, "Images/Inventory_Back22", x, y, s, glow);
            }
            return fits ? 1f : 0.5f;
        }

        private static int HintFrame(int id)
        {
            int misc = InventorySlots.MiscIndex(id);
            if (misc >= 0) return MiscHintFrame[misc];
            if (id >= Equip && id < Equip + ArmorCount) return (id - Equip) * 6;
            return id >= Equip && id < Equip + EquipCount || AccIndex(id) >= 0 ? 11 : -1;
        }

        private void DrawHint(int id, float x, float y, float s, bool empty, float fade = 1f)
        {
            int f = HintFrame(id);
            if (f < 0) return;
            if (!_hint.TryGetValue(id, out FSprite hint)) _hint[id] = hint = Ui.Sprite(_icons);
            if (!empty) { hint.isVisible = false; return; }
            const string tex = "Images/Extra_54";
            Vector2 full = Textures.Size(tex);
            int fw = (int)full.x / 3, fh = (int)full.y / 7, w = fw - 2, h = fh - 2;
            Ui.Stretch(hint, Textures.Part(tex, f % 3 * fw, f / 3 * fh, w, h), x + SlotPx * s / 2f - w * s / 2f, y + SlotPx * s / 2f - h * s / 2f, w * s, h * s, new Color(1f, 1f, 1f, 0.35f * fade));
        }

        private void DrawDefense(bool show, Vector2 m)
        {
            _defenseHover = false;
            if (!show) { _defenseIcon.isVisible = _defenseGlow.isVisible = false; _defenseText.Hide(); return; }
            float sx = Ui.W - 64f - 28f, sy = EquipRowY(_defenseRow), scale = InvScale;
            const string tex = "Images/Extra_58";
            Vector2 full = Textures.Size(tex);
            int fw = (int)full.x / 3, fh = (int)full.y / 2;
            float cx = sx - 10 - 47 - 47 - 14, cy = sy + 52f * InvScale * 0.5f;
            Progression.Difficulty diff = Progression.WorldOptions.Of(_player.room?.game).Difficulty;
            int frame = (int)diff, def = PlayerSys.PlayerStats.Of(_player).Defense;
            Ui.Stretch(_defenseIcon, Textures.Part(tex, frame * fw, 0, fw, fh), cx - fw * scale / 2f, cy - fh * scale / 2f, fw * scale, fh * scale, Color.white);
            if (frame == 0 || def == 0) _defenseGlow.isVisible = false;
            else
            {
                float t = Time.time;
                Color glow = diff == Progression.Difficulty.Master
                    ? new Color(1f, (Mathf.Sin(t % 6f / 6f * Mathf.PI * 2f) * 0.5f + 0.5f) * 120f / 255f, 0f)
                    : Color.HSVToRGB(t / 3.65f % 1f, 1f, 1f);
                glow.a = Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(Mathf.Sin(t % 3f / 3f * Mathf.PI * 2f)));
                Ui.Stretch(_defenseGlow, Textures.Part(tex, frame * fw, fh, fw, fh), cx - fw * scale / 2f, cy - fh * scale / 2f, fw * scale, fh * scale, glow);
            }
            string v = def.ToString();
            Vector2 size = _defenseText.Measure(v, scale);
            _defenseText.Show(v, cx - size.x / 2f, cy - size.y / 2f + 2f * scale, scale, Color.white);
            _defenseHover = Ui.In(m, cx - fw / 2f, cy - fh / 2f, fw, fh);
        }

        private System.Collections.Generic.List<TipLine> DefenseTooltip()
        {
            int def = PlayerSys.PlayerStats.Of(_player).Defense;
            float factor = Progression.WorldOptions.Scale("defense", 0.5f, _player.room?.game);
            var lines = new System.Collections.Generic.List<TipLine>
            {
                new TipLine(def + " " + UiStrings.Defense),
                new TipLine(VanillaDataSys.TerraLang.Get("UI.DefenseDamageReduction").Replace("{0}", Mathf.CeilToInt(def * factor).ToString())),
            };
            Progression.Difficulty diff = Progression.WorldOptions.Of(_player.room?.game).Difficulty;
            if (diff != Progression.Difficulty.Classic) lines.Add(new TipLine(VanillaDataSys.TerraLang.Get(diff == Progression.Difficulty.Master ? "UI.Master" : "UI.Expert")));
            return lines;
        }

        private void DrawTooltip(Vector2 m, ItemStack item, string nameOverride, bool holding, bool worn)
        {
            Color name = UiStrings.RareColor(item.Def?.Rare ?? 0);
            DrawLines(m, ItemTooltip.Lines(item, nameOverride, _player, worn, ShopOpen?.Invoke() ?? false), name, holding, true);
        }

        private void DrawLines(Vector2 m, System.Collections.Generic.List<TipLine> lines, Color first, bool holding, bool item)
        {
            int n = Mathf.Min(lines.Count, TipLines);
            float w = 0f, h = 0f;
            var heights = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 size = _tip[i].Measure(lines[i].Text, 1f);
                w = Mathf.Max(w, size.x);
                heights[i] = size.y;
                h += size.y;
            }
            float x = m.x + 10f + 6f + 6f + (item ? 6f + 8f : 0f) + (holding ? 34f : 0f), y = m.y + 10f + 6f + 6f + (item ? 6f + 2f : 0f);
            float margin = item ? 18f : 40f;
            if (x + w + margin > Ui.W) x = (int)(Ui.W - w - margin);
            if (y + h + margin > Ui.H) y = (int)(Ui.H - h - margin);
            if (item) _tipBox.Draw(x - 14f, y - 9f, (int)w + 28f, (int)h + 9f + 4f, Ui.Pm(23f * 0.925f, 25f * 0.925f, 81f * 0.925f, 255f * 0.925f));
            else _tipBox.Hide();
            float pulse = _mouseText / 255f;
            Color white = Ui.Pm(_mouseText, _mouseText, _mouseText, _mouseText);
            for (int i = 0; i < TipLines; i++)
            {
                if (i >= n) { _tip[i].Hide(); continue; }
                Color c = i == 0 ? first : lines[i].Color ?? white;
                if (i == 0 || lines[i].Color.HasValue) c.a *= pulse;
                _tip[i].Show(lines[i].Text, x, y, 1f, c);
                y += heights[i];
            }
        }

        private void HideTooltip()
        {
            _tipBox.Hide();
            foreach (TextView t in _tip) t.Hide();
        }

        private void SetOsCursor(bool visible)
        {
            if (visible) visible = !hud.rainWorld.options.fullScreen;
            if (_osCursor == visible) return;
            _osCursor = visible;
            Cursor.visible = visible;
        }
    }
}
