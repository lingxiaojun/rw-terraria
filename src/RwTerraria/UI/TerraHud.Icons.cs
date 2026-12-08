using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.UI
{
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
            _infoStale = true;
            TerraSettings.Save();
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }

        private FSprite _sortIcon;
        private bool _sortHover;

        private bool SortShown => Chests.Open == null && !(ShopOpen?.Invoke() ?? false);

        private static bool SortHit(Vector2 m) => Ui.In(m, 534f, 244f, 30f, 30f);

        private string DrawSortButton(bool show, Vector2 m)
        {
            if (_sortIcon == null) _sortIcon = Ui.Sprite(_icons);
            bool hover = show && SortHit(m);
            if (hover && !_sortHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _sortHover = hover;
            _sortIcon.isVisible = show;
            if (show) Ui.Put(_sortIcon, hover ? "Images/UI/Sort_1" : "Images/UI/Sort_0", 534f, 244f, 1f, Color.white);
            return hover ? VanillaDataSys.TerraLang.Get("GameUI.SortInventory") : null;
        }

        private void SortClicked()
        {
            ItemSorting.SortInventory(_player);
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }

        private FSprite _stackIcon;
        private bool _stackHover;

        private static bool StackHit(Vector2 m)
        {
            Vector2 size = Textures.Size("Images/UI/ChestStack_0");
            return Ui.In(m, 498f, 244f, size.x, size.y);
        }

        private string DrawStackButton(bool show, Vector2 m)
        {
            if (_stackIcon == null) _stackIcon = Ui.Sprite(_icons);
            bool hover = show && StackHit(m);
            if (hover && !_stackHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _stackHover = hover;
            _stackIcon.isVisible = show;
            if (show) Ui.Put(_stackIcon, "Images/UI/ChestStack_" + ((hover ? 1 : 0) + (TerraSettings.SmartStack ? 2 : 0)), 498f, 244f, 1f, Color.white);
            return hover ? VanillaDataSys.TerraLang.Get(TerraSettings.SmartStack ? "GameUI.SmartStackToNearby" : "GameUI.QuickStackToNearby") : null;
        }

        private void StackClicked()
        {
            Chests.StackToNearby(_player, TerraSettings.SmartStack);
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }

        private void StackModeClicked()
        {
            TerraSettings.SmartStack = !TerraSettings.SmartStack;
            TerraSettings.Save();
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuOpen);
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
            if (hover) Ui.Put(_miscHover, "Images/UI/DisplaySlots_6", p.x - 2f * 0.9f, p.y - 2f * 0.9f, 0.9f, new Color(1f, 231f / 255f, 69f / 255f));
            else _miscHover.isVisible = false;
            return hover;
        }

        // 0、1 为宠物与光宠栏，其后为各饰品栏
        private readonly FSprite[] _ticks = new FSprite[2 + PlayerInventory.AccessorySlots];

        private static Color SortGlow(Vector2 glow, bool chest)
        {
            Color from = chest ? new Color32(104, 52, 52, 255) : new Color32(63, 65, 151, 255), to = Color.HSVToRGB(glow.x, 1f, 1f);
            float t = glow.y / ItemSorting.GlowFrames, a = 220f;
            Color c = Color.Lerp(from, to, t * t / 2f);
            return Ui.Pm(c.r * a, c.g * a, c.b * a, a);
        }

        private bool TickHidden(int k) => k < 2 ? Inv.HideMisc[k] : Inv.HideAccessory[k - 2];

        private void Toggle(int k)
        {
            if (k < 2) Projectiles.Pets.ToggleSlot(_player, k);
            else Inv.HideAccessory[k - 2] = !Inv.HideAccessory[k - 2];
        }

        private int TickHover(Vector2 m)
        {
            if (!Inv.Open || Inv.Mouse != null) return -1;
            for (int k = 0; k < _ticks.Length; k++)
                if (TickRect(k, out float x, out float y, out Vector2 size) && Ui.In(m, x, y, size.x, size.y)) return k;
            return -1;
        }

        private bool TickRect(int k, out float x, out float y, out Vector2 size)
        {
            size = Textures.Size("Images/Inventory_Tick_On");
            bool shown = SlotRect(k < 2 ? InventorySlots.MiscId(k) : InventorySlots.AccId(k - 2), out x, out y, out _);
            x += 34f;
            y -= 2f;
            return shown;
        }

        private string DrawTicks(bool show, Vector2 m)
        {
            int hover = show ? TickHover(m) : -1;
            for (int k = 0; k < _ticks.Length; k++)
            {
                if (_ticks[k] == null) _ticks[k] = Ui.Sprite(_text);
                if (!show || Inv.Mouse != null || !TickRect(k, out float x, out float y, out _)) { _ticks[k].isVisible = false; continue; }
                Ui.Put(_ticks[k], TickHidden(k) ? "Images/Inventory_Tick_Off" : "Images/Inventory_Tick_On", x, y, 1f, new Color(1f, 1f, 1f, 0.7f));
            }
            return hover >= 0 ? VanillaDataSys.TerraLang.Interface(TickHidden(hover) ? 60 : 59) : null;
        }

        private static readonly int[] MiscHintFrame = { 10, 17, 7, 13, 4 };
        private static readonly int[] MiscTip = { 92, 94, 93, 91, 90 };

        private static string EmptyTip(int id)
        {
            int misc = InventorySlots.MiscIndex(id), v = InventorySlots.VanityIndex(id);
            if (misc >= 0) return VanillaDataSys.TerraLang.Interface(MiscTip[misc]);
            if (id == Trash) return VanillaDataSys.TerraLang.Interface(3);
            if (id >= Equip && id < Equip + ArmorCount) return VanillaDataSys.TerraLang.Interface(12 + id - Equip);
            if (v >= 0 && v < ArmorCount) return VanillaDataSys.TerraLang.Interface(12 + v);
            if (v >= 0) return VanillaDataSys.TerraLang.Interface(11) + " " + VanillaDataSys.TerraLang.Interface(9);
            return AccIndex(id) >= 0 ? VanillaDataSys.TerraLang.Interface(9) : null;
        }

        // 格号 → 已过的 60Hz 帧。
        private static readonly System.Collections.Generic.Dictionary<int, int> Pulses = new System.Collections.Generic.Dictionary<int, int>();
        private readonly System.Collections.Generic.Dictionary<int, FSprite> _pulse = new System.Collections.Generic.Dictionary<int, FSprite>();
        private const int PulseFrames = 40;

        internal static void PulseSlot(int slot) => Pulses[slot] = 0;

        private static void StepPulses()
        {
            foreach (int k in new System.Collections.Generic.List<int>(Pulses.Keys))
                if (++Pulses[k] >= PulseFrames) Pulses.Remove(k);
        }

        private void DrawPulse(int id, float x, float y, float s, ItemStack item)
        {
            if (item == null) Pulses.Remove(id);
            bool on = Pulses.TryGetValue(id, out int t);
            if (on && !_pulse.ContainsKey(id)) _pulse[id] = Ui.Sprite(_back);
            if (!_pulse.TryGetValue(id, out FSprite sp)) return;
            sp.isVisible = on;
            if (!on) return;
            float k = (float)t / PulseFrames, f = (0.5f + 0.2f * -Mathf.Cos(k * Mathf.PI + Mathf.PI)) * (1f - k * k * k * k);
            Ui.Put(sp, "Images/Inventory_Back21", x, y, s, Ui.Pm(250f * f, 40f * f, 40f * f, 255f * f));
        }

        private float DrawFit(int id, float x, float y, float s, ItemStack item, ItemStack held, Color glow)
        {
            bool fits = held == null || !InventorySlots.IsEquip(id) || InventorySlots.LockedAccessory(_player, id) < 0 && (InventorySlots.Movement(Inv, id, held) >= 0 || item?.Type == held.Type);
            bool wear = id >= Equip && id < Equip + EquipCount, vanity = InventorySlots.VanityIndex(id) >= 0;
            bool kind = !(wear || vanity) || vanity == (held?.Def?.Vanity ?? false);
            bool show = held != null && InventorySlots.IsEquip(id) && fits && kind && item?.Type != held.Type;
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
            int v = InventorySlots.VanityIndex(id);
            if (v >= 0) return v < ArmorCount ? v * 6 + 3 : 2;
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
            _defenseHover = _echoHover = false;
            if (!show) { _defenseIcon.isVisible = _defenseGlow.isVisible = _echoIcon.isVisible = false; _defenseText.Hide(); _echoText.Hide(); return; }
            float sx = Ui.W - 64f - 28f, sy = EquipRowY(_defenseRow), scale = InvScale;
            const string tex = "Images/Extra_58";
            Vector2 full = Textures.Size(tex);
            int fw = (int)full.x / 3, fh = (int)full.y / 2;
            float cx = sx - 10 - 47 - 47 - 14, cy = sy + 52f * 0.5f;
            Progression.Difficulty diff = Progression.WorldOptions.Of(_player.room?.game);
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
            DrawEchoes(cx, cy - fh * scale / 2f - 22f * scale, scale, m);
        }

        private void DrawEchoes(float cx, float cy, float scale, Vector2 m)
        {
            const string tex = "items/sprites/echo_count.png";
            int seen = PlayerSys.EchoPowers.Seen();
            _echoIcon.isVisible = seen > 0;
            if (seen == 0) { _echoText.Hide(); return; }
            Vector2 size = Textures.Size(tex) * scale;
            Ui.Put(_echoIcon, tex, cx - size.x / 2f, cy - size.y / 2f, scale, Color.white);
            string v = seen.ToString();
            Vector2 ts = _echoText.Measure(v, scale);
            _echoText.Show(v, cx - ts.x / 2f, cy - ts.y / 2f + 2f * scale, scale, Color.white);
            _echoHover = Ui.In(m, cx - size.x / 2f, cy - size.y / 2f, size.x, size.y);
        }

        private System.Collections.Generic.List<TipLine> EchoTooltip()
        {
            int seen = PlayerSys.EchoPowers.Seen();
            var lines = new System.Collections.Generic.List<TipLine> { new TipLine(Lang.Get("echo.seen", "n", seen)) };
            void Line(string power, int needs, TerraAction? action = null)
            {
                if (seen >= PlayerSys.EchoPowers.Needs(power + "Echoes", needs))
                    lines.Add(new TipLine(Lang.Get("echo." + power, "key", action.HasValue ? PauseMenuView.KeysName(TerraInput.Bindings[action.Value]) : "")));
            }
            Line("blink", 1, TerraAction.EchoBlink);
            Line("stance", 2, TerraAction.EchoStance);
            Line("offer", 3);
            Line("still", 4, TerraAction.EchoStill);
            Line("revive", 5);
            Line("ascend", 6);
            return lines;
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
            Progression.Difficulty diff = Progression.WorldOptions.Of(_player.room?.game);
            if (diff != Progression.Difficulty.Classic) lines.Add(new TipLine(VanillaDataSys.TerraLang.Get(diff == Progression.Difficulty.Master ? "UI.Master" : "UI.Expert")));
            return lines;
        }

        private void DrawTooltip(Vector2 m, ItemStack item, string nameOverride, bool holding, bool worn, bool social = false, string extra = null)
        {
            Color name = UiStrings.RareColor(item.Def?.ShownRare ?? 0);
            var lines = ItemTooltip.Lines(item, nameOverride, _player, worn, ShopOpen?.Invoke() ?? false, social);
            if (extra != null) lines.Add(new TipLine(extra, new Color32(255, 140, 160, 255)));
            DrawLines(m, lines, name, holding, true);
        }

        private static System.Collections.Generic.List<TipLine> SplitTip(string text)
        {
            var l = new System.Collections.Generic.List<TipLine>();
            foreach (string line in text.Split('\n')) l.Add(new TipLine(line));
            return l;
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

        private bool _lockHover;

        private static string LockTex(bool locked) => locked ? "Images/Lock_0" : "Images/Lock_1";

        private const string ReplaceTex = "Images/UI/BlockReplace_0";
        private bool _replaceHover;

        private bool ReplaceHovered(Vector2 m)
        {
            if (!Inv.Open) return false;
            Vector2 size = Textures.Size(ReplaceTex);
            return m.x > 0f && m.x < (int)size.x / 3 * 0.9f && m.y > 44f && m.y < 44f + size.y * 0.9f;
        }

        private string DrawBlockReplace(bool show, Vector2 m)
        {
            bool hover = show && ReplaceHovered(m);
            if (hover && !_replaceHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _replaceHover = hover;
            if (!show) { _replaceIcon.isVisible = _replaceGlow.isVisible = false; return null; }
            Vector2 size = Textures.Size(ReplaceTex);
            int w = (int)size.x / 3, h = (int)size.y;
            bool on = !Inv.BlockReplaceOff;
            Ui.Stretch(_replaceIcon, Textures.Part(ReplaceTex, on ? 0 : w, 0, w, h), 0f, 44f, w * 0.9f, h * 0.9f, Color.white);
            if (hover) Ui.Stretch(_replaceGlow, Textures.Part(ReplaceTex, 2 * w, 0, w, h), 0f, 44f, w * 0.9f, h * 0.9f, new Color(1f, 231f / 255f, 69f / 255f));
            else _replaceGlow.isVisible = false;
            return hover ? VanillaDataSys.TerraLang.Get(on ? "GameUI.BlockReplacerOn" : "GameUI.BlockReplacerOff") : null;
        }

        private bool LockHovered(Vector2 m)
        {
            if (!Inv.Open) return false;
            Vector2 size = Textures.Size(LockTex(Inv.HotbarLocked));
            return m.x > 0f && m.x < (int)size.x / 2 * 0.9f && m.y > 21f && m.y < 21f + size.y * 0.9f;
        }

        private string DrawHotbarLock(bool show, Vector2 m)
        {
            bool hover = show && LockHovered(m);
            if (hover && !_lockHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _lockHover = hover;
            if (!show) { _lockIcon.isVisible = _lockGlow.isVisible = false; return null; }
            string tex = LockTex(Inv.HotbarLocked);
            Vector2 size = Textures.Size(tex);
            int w = (int)size.x / 2, h = (int)size.y;
            Ui.Stretch(_lockIcon, Textures.Part(tex, 0, 0, w, h), 0f, 21f, w * 0.9f, h * 0.9f, Color.white);
            if (hover) Ui.Stretch(_lockGlow, Textures.Part(tex, w, 0, w, h), 0f, 21f, w * 0.9f, h * 0.9f, new Color(1f, 231f / 255f, 69f / 255f));
            else _lockGlow.isVisible = false;
            return hover ? VanillaDataSys.TerraLang.Interface(Inv.HotbarLocked ? 6 : 5) : null;
        }

        private void DrawOverrideSlot(bool show)
        {
            PlayerInventory inv = Inv;
            ItemStack item = inv.Slots[inv.Selected];
            bool extra = show && inv.Mouse == null && item != null && (inv.Selected >= 10 || ItemUser.For(_player).SelectOverridden);
            if (!extra) { _overrideSlot.Hide(); _cd[10].isVisible = false; }
            else
            {
                HotbarRect(9, out float x9, out _, out float s9);
                float x = x9 + (int)(SlotPx * s9) + 4, fade = Ui.PipeFade(x, 20f, SlotPx, SlotPx), a = 225f * fade;
                _overrideSlot.Draw(x, 20f, 1f, "Images/Inventory_Back14", new Color(1f, 1f, 1f, fade), item, a / 255f, HotbarAmmo(inv, item));
                string n = inv.Selected == 9 ? "0" : (inv.Selected + 1).ToString();
                _overrideSlot.Number(n, x + 8f, 24f, 1f, Ui.Pm(255f, 255f, 255f, a));
                DrawPotionCd(_cd[10], x, 20f, 1f, item, a);
            }
            if (!show)
                for (int i = 0; i < 10; i++) _cd[i].isVisible = false;
        }

        private void DrawPotionCd(FSprite cd, float x, float y, float s, ItemStack item, float a)
        {
            float k = item?.Def?.Potion == true ? PlayerSys.PlayerBuffs.For(_player).PotionDelay / Consumables.PotionDelayTime : 0f;
            if (k <= 0f) { cd.isVisible = false; return; }
            Vector2 size = Textures.Size("Images/Cd");
            Ui.Put(cd, "Images/Cd", x + SlotPx * s / 2f - size.x * s / 2f, y + SlotPx * s / 2f - size.y * s / 2f, s, Ui.Pm(255f * k, 255f * k, 255f * k, a * k));
        }
    }
}
