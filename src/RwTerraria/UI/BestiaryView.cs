using System.Collections.Generic;
using System.IO;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;
using Entry = RwTerraria.Creatures.Bestiary.Entry;

namespace RwTerraria.UI
{
    // 图鉴：物品栏旁的图鉴按钮打开，物品栏键或“返回”关闭并回到物品栏。
    // 怪的图：泰拉怪播放帧图；雨世界生物有 base/monsters/<怪 id>/bestiary.png 帧条（横排 StripFrames 帧，AutoTest.BestiaryRecorder 录制）时播放，否则用雨世界生物图标。
    internal sealed class BestiaryView : HUD.HudPart
    {
        internal const int StripFrames = 24;
        private const float Slot = 72f, InfoW = 230f, PortraitW = 193f, PortraitH = 112f;
        private static readonly Color Border = new Color32(89, 116, 213, 255);
        private static readonly Color InfoBack = new Color32(73, 94, 171, 255);
        private static readonly Color LineBack = new Color(63f / 255f * 0.7f, 82f / 255f * 0.7f, 151f / 255f * 0.7f, 0.7f);
        private static readonly Color StatBack = new Color32(43, 56, 101, 255);
        private static readonly Color Gold = new Color(1f, 231f / 255f, 69f / 255f);
        private static readonly HashSet<TerraAction> Block = new HashSet<TerraAction>
        {
            TerraAction.Left, TerraAction.Right, TerraAction.Up, TerraAction.Down, TerraAction.Jump, TerraAction.UseItem, TerraAction.Interact,
            TerraAction.Grapple, TerraAction.SmartCursor, TerraAction.SmartSelect, TerraAction.Map,
        };
        private static readonly Dictionary<string, FAtlasElement> Backgrounds = new Dictionary<string, FAtlasElement>();

        internal static BestiaryView Current { get; private set; }
        internal static bool IsOpen => Current != null && Current._open;

        private readonly Player _player;
        private readonly FContainer _root = new FContainer();
        private readonly UiPool _ui;
        private readonly PanelView _panel;
        private bool _open, _click, _buttonHover;
        private string _lastHover;
        private int _page, _scroll;
        private Entry _selected;
        private float _time;

        internal BestiaryView(HUD.HUD hud, Player player) : base(hud)
        {
            _player = player;
            Current = this;
            _panel = new PanelView(_root);
            _ui = new UiPool(_root);
            TerraHud.Captures.Add(Capturing);
        }

        private bool Capturing() => _open || _buttonHover;

        private static bool ButtonShown(Player p) =>
            PlayerInventory.For(p).Open && !p.dead && !FullMap.IsOpen && p.room != null && !p.room.game.GamePaused;

        private static Rect ButtonRect => new Rect(498f, 278f + ((TerraHud.ShopOpen?.Invoke() ?? false) ? 168f : 0f), 30f, 30f);

        internal static void Tick(Player p)
        {
            BestiaryView v = Current;
            if (v == null || v._player != p) return;
            if (!v._open)
            {
                if (v._buttonHover && ButtonShown(p) && TerraInput.Pressed(TerraAction.UseItem))
                {
                    TerraInput.Consume(TerraAction.UseItem);
                    v.Show(true);
                }
                return;
            }
            if (p.dead) { v.Show(false); return; }
            if (TerraInput.PressedRaw(TerraAction.Inventory)) { FullMap.ClosedByInventoryTick = TerraInput.Ticks; v.Show(false); return; }
            if (TerraInput.PressedRaw(TerraAction.UseItem)) v._click = true;
        }

        private void Show(bool on)
        {
            if (on == _open) return;
            _open = on;
            TerraInput.Blocked = on ? Block : null;
            if (on) TerraHud.Current?.CloseInventory(true);
            else TerraHud.Current?.OpenInventory(true);
            _click = false;
            _buttonHover = false;
            _lastHover = null;
            Audio.TerraSound.PlayUi(on ? Audio.TerraSoundID.MenuTick : Audio.TerraSoundID.MenuClose);
            AutoTest.Runner.Trace("bestiary " + (on ? "open" : "closed"));
        }


        public override void Draw(float timeStacker)
        {
            TerraHud.Attach(_root, h => _open ? h.Modal : h.Panels);
            Vector2 mouse = TerraInput.MouseScreen;
            var m = new Vector2(mouse.x, Ui.H - mouse.y);
            _ui.Begin();
            if (_open && _player.room != null)
            {
                DrawBook(m);
                string h = _open ? _ui.Hover : null;
                if (h != _lastHover && h != null && h != "bar") Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                _lastHover = h;
            }
            else
            {
                bool was = _buttonHover;
                _buttonHover = ButtonShown(_player) && ButtonRect.Contains(m);
                if (_buttonHover && !was) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                if (ButtonShown(_player)) DrawButton();
            }
            _ui.End();
        }

        private void DrawButton()
        {
            const string tex = "Images/UI/Bestiary";
            Vector2 size = Textures.Size(tex);
            int fw = (int)size.x / 2;
            Rect r = ButtonRect;
            FSprite s = _ui.Sprite("button");
            FAtlasElement e = Textures.Part(tex, _buttonHover ? fw : 0, 0, fw - 2, (int)size.y - 2);
            Ui.Stretch(s, e, Mathf.Round(r.center.x - (fw - 2) / 2f), Mathf.Round(r.center.y - (size.y - 2f) / 2f), fw - 2, size.y - 2f, Color.white);
        }

        private void DrawBook(Vector2 m)
        {
            TerraInput.UiCapturesMouse = true;
            bool paused = _player.room.game.GamePaused;
            bool click = _click && !paused;
            _click = false;
            _time += Time.deltaTime;
            string tip = null;
            Color tipColor = Color.white;

            float ow = Mathf.Clamp(Ui.W * 0.875f, 700f, 900f), ox = (Ui.W - ow) / 2f, oy = 180f, oh = Ui.H - 220f;
            float ph = oh - 90f;
            _panel.Draw(ox, oy, ow, ph, PanelView.DefaultColor);
            float x0 = ox + 12f, y0 = oy + 8f, iw = ow - 24f, ih = ph - 16f;

            List<Entry> all = Bestiary.All;
            int unlocked = 0;
            foreach (Entry e in all) if (Bestiary.Unlocked(e)) unlocked++;

            float gx = x0, gy = y0 + 30f, gw = iw - InfoW - 12f, gh = ih - 30f - 26f;
            int cols = Mathf.Max(1, (int)(gw / Slot)), rows = Mathf.Max(1, (int)(gh / Slot)), per = cols * rows;
            int pages = Mathf.Max(1, (all.Count + per - 1) / per);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            for (int i = 0; i < per; i++)
            {
                int k = _page * per + i;
                if (k >= all.Count) break;
                float cx = gx + (i % cols + 0.5f) * gw / cols, cy = gy + (i / cols + 0.5f) * gh / rows;
                var r = new Rect(cx - Slot / 2f, cy - Slot / 2f, Slot, Slot);
                _ui.Hit("e" + i, r, m);
                bool hover = _ui.Hover == "e" + i;
                DrawSlot(i, all[k], r, hover);
                if (hover)
                {
                    tip = Bestiary.Unlocked(all[k]) ? all[k].Name : "???";
                    if (click && _selected != all[k]) { _selected = all[k]; _scroll = 0; }
                }
            }

            float bx = x0;
            if (TopButton("prev", "Images/UI/Bestiary/Button_Back", ref bx, y0, m) && click && _page > 0) _page--;
            if (TopButton("next", "Images/UI/Bestiary/Button_Forward", ref bx, y0, m) && click && _page < pages - 1) _page++;
            var range = new Rect(bx + 2f, y0, 135f, 24f);
            _ui.Boxes("range", 2)[0].Draw("Images/UI/PanelBackground", 12, range.x, range.y, range.width, range.height, LineBack);
            _ui.Boxes("range", 2)[1].Draw("Images/UI/PanelBorder", 12, range.x, range.y, range.width, range.height, Color.black);
            int first = all.Count == 0 ? 0 : _page * per + 1, last = Mathf.Min(all.Count, (_page + 1) * per);
            Text("range", $"{first}-{last} ({all.Count})", range.center.x, range.center.y + 2f, 0.5f, 0.5f, 0.8f, Color.white);

            float pct = all.Count == 0 ? 0f : (float)unlocked / all.Count;
            var bar = new Rect(x0, y0 + ih - 15f, iw, 15f);
            Fill("barEmpty", bar.x, bar.y, bar.width, bar.height, new Color32(35, 43, 81, 255));
            Fill("barFull", bar.x, bar.y, bar.width * pct, bar.height, new Color32(51, 137, 255, 255));
            _ui.Hit("bar", bar, m);
            if (_ui.Hover == "bar") tip = TerraLang.Get("BestiaryInfo.PercentCollected").Replace("{Percent}", Percent(pct, 2));

            var info = new Rect(x0 + iw - InfoW, gy - 6f, InfoW, ih - 30f - 26f + 12f);
            InfoPage(info, m, ref tip, ref tipColor);

            var back = new Rect(ox + ow / 4f + 5f, oy + oh - 75f, ow / 2f - 10f, 50f);
            _ui.Hit("back", back, m);
            bool bh = _ui.Hover == "back";
            SlicedView[] bb = _ui.Boxes("back", 2);
            bb[0].Draw("Images/UI/PanelBackground", 12, back.x, back.y, back.width, back.height, bh ? new Color32(73, 94, 171, 255) : (Color)new Color32(63, 82, 151, 178));
            bb[1].Draw("Images/UI/PanelBorder", 12, back.x, back.y, back.width, back.height, bh ? Gold : Color.black);
            _ui.Text("backText", TerraLang.Get("UI.Back"), TerraFontId.DeathText, back.center.x, back.center.y + 4f, 0.5f, 0.5f, 0.7f, Color.white);
            if (bh && click) { Show(false); return; }

            DrawTip(m, tip, tipColor);
        }

        private bool TopButton(string id, string tex, ref float x, float y, Vector2 m)
        {
            Vector2 size = Textures.Size(tex);
            var r = new Rect(x, y, size.x, size.y);
            _ui.Hit(id, r, m);
            bool hover = _ui.Hover == id;
            Ui.Put(_ui.Sprite(id), tex, r.x, r.y, 1f, Color.white);
            if (hover) Ui.Put(_ui.Sprite(id + "Border"), "Images/UI/Bestiary/Button_Border", r.x, r.y, 1f, Color.white);
            x += size.x + 1f;
            return hover;
        }

        private void DrawSlot(int i, Entry e, Rect r, bool hover)
        {
            string id = "s" + i;
            Center(id + "Back", "Images/UI/Bestiary/Slot_Back", r.center, Color.white);
            var box = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
            if (Bestiary.Unlocked(e)) Creature(id + "Icon", e, box, hover, false);
            else Center(id + "Lock", "Images/UI/Bestiary/Icon_Locked", r.center, new Color(1f, 1f, 1f, 0.15f));
            Text(id + "No", e.No.ToString(), r.x + 10f, r.y + 10f, 0f, 0f, 0.9f, Color.white);
            if (!hover) Center(id + "Overlay", "Images/UI/Bestiary/Slot_Overlay", r.center, new Color(1f, 1f, 1f, 0.6f));
            Center(id + "Front", "Images/UI/Bestiary/Slot_Front", r.center, Color.white);
            if (hover) Center(id + "Glow", "Images/UI/Bestiary/Slot_Selection", r.center, Color.white);
        }


        private void InfoPage(Rect r, Vector2 m, ref string tip, ref Color tipColor)
        {
            SlicedView[] b = _ui.Boxes("info", 2);
            b[0].Draw("Images/UI/PanelBackground", 12, r.x, r.y, r.width, r.height, InfoBack);
            b[1].Draw("Images/UI/PanelBorder", 12, r.x, r.y, r.width, r.height, Border);
            if (_selected == null) return;
            Entry e = _selected;
            bool known = Bestiary.Unlocked(e);
            MonsterDef def = MonsterDefs.Get(e.Monster, e.Region, e.Stage > 0 ? e.Stage : 0);
            RainWorldGame game = _player.room.game;
            bool expert = Progression.WorldOptions.Of(game).Difficulty != Progression.Difficulty.Classic;

            if (r.Contains(m)) _scroll -= Mathf.RoundToInt(Input.mouseScrollDelta.y * 20f);
            float top = r.y + 12f, bottom = r.yMax - 8f, x = r.x + 12f, w = r.width - 24f;
            float y = top - _scroll;

            if (Visible(y, 24f, top, bottom)) Text("name", known ? e.Name : "???", x + w / 2f, y + 14f, 0.5f, 0.5f, 1f, Color.white);
            y += 28f;
            var pr = new Rect(r.center.x - PortraitW / 2f, y, PortraitW, PortraitH);
            if (Visible(y, PortraitH, top, bottom)) Portrait(e, pr, known);
            y += PortraitH + 6f;
            if (known && def != null)
            {
                y = Separator("sep1", x, y, w, top, bottom);
                y = Stats(def, e, x, y, w, top, bottom, game);
                string flavor = e.Flavor;
                if (flavor != null)
                {
                    y = Separator("sep2", x, y, w, top, bottom);
                    y = Flavor(flavor, x, y, w, top, bottom);
                }
                List<KeyValuePair<int, string>> drops = Drops(def, expert);
                if (drops.Count > 0) y = Separator("sep3", x, y, w, top, bottom);
                for (int i = 0; i < drops.Count; i++, y += 36f)
                {
                    if (!Visible(y, 32f, top, bottom)) continue;
                    var line = new Rect(x - 2f, y, w + 4f, 32f);
                    _ui.Hit("d" + i, line, m);
                    SlicedView[] lb = _ui.Boxes("d" + i, 2);
                    lb[0].Draw("Images/UI/PanelBackground", 12, line.x, line.y, line.width, line.height, LineBack);
                    lb[1].Draw("Images/UI/PanelBorder", 12, line.x, line.y, line.width, line.height, Border);
                    ItemIcon("di" + i, drops[i].Key, new Vector2(line.x + 24f, line.center.y));
                    Text("dt" + i, drops[i].Value, line.xMax - 10f, line.center.y + 2f, 1f, 0.5f, 0.85f, Color.white);
                    if (_ui.Hover == "d" + i)
                    {
                        ItemDef d = ItemDef.Get(drops[i].Key);
                        tip = UiStrings.Name(new ItemStack(drops[i].Key));
                        tipColor = d != null ? UiStrings.RareColor(d.Rare) : Color.white;
                    }
                }
            }
            float content = y + _scroll - top;
            _scroll = Mathf.Clamp(_scroll, 0, Mathf.Max(0, Mathf.RoundToInt(content - (bottom - top))));
        }

        private static bool Visible(float y, float h, float top, float bottom) => y >= top - 1f && y + h <= bottom + 1f;

        private float Separator(string id, float x, float y, float w, float top, float bottom)
        {
            if (Visible(y, 2f, top, bottom)) Fill(id, x, y + 2f, w, 2f, new Color(Border.r, Border.g, Border.b, 0.9f));
            return y + 8f;
        }

        private float Stats(MonsterDef def, Entry e, float x, float y, float w, float top, float bottom, RainWorldGame game)
        {
            if (!Visible(y, 109f, top, bottom)) return y + 113f;
            bool boss = false;
            foreach (Bosses.BossDef bd in Bosses.BossDirector.Defs) if (bd.Monster == e.Monster) boss = true;
            int life = Mathf.Max(1, Mathf.RoundToInt(def.Stats.Life * MonsterDefs.DifficultyScale(def, "life", boss, game)));
            int dmg = 0;
            foreach (int v in def.Damage.Values) dmg = Mathf.Max(dmg, v);
            dmg = Mathf.RoundToInt(dmg * MonsterDefs.DifficultyScale(def, "damage", boss, game));
            float kb = def.Stats.KnockBackResist;
            string kbText = TerraLang.Get(kb > 0.8f ? "BestiaryInfo.KnockbackHigh" : kb > 0.4f ? "BestiaryInfo.KnockbackMedium" : kb > 0f ? "BestiaryInfo.KnockbackLow" : "BestiaryInfo.KnockbackNone");
            Stat("hp", "Images/UI/Bestiary/Stat_HP", x + 3f, y, life.ToString(), 1f);
            Stat("kb", "Images/UI/Bestiary/Stat_Knockback", x + 102f, y, kbText, 1f);
            Stat("atk", "Images/UI/Bestiary/Stat_Attack", x + 3f, y + 35f, dmg.ToString(), 1f);
            Stat("def", "Images/UI/Bestiary/Stat_Defense", x + 102f, y + 35f, def.Stats.Defense.ToString(), 1f);
            int value = def.Drops?.Value ?? 0;
            if (value > 0)
            {
                Fill("coinSep", x, y + 70f, w, 2f, new Color(Border.r, Border.g, Border.b, 0.9f));
                int[] parts = { value / 1000000, value % 1000000 / 10000, value % 10000 / 100, value % 100 };
                bool[] has = { value >= 1000000, value >= 10000, value >= 100, value >= 1 };
                string[] tex = { "Platinum", "Gold", "Silver", "Copper" };
                float[] left = { 3f, 52f, 101f, 150f };
                for (int i = 0; i < 4; i++)
                    if (has[i]) Stat("coin" + i, "Images/UI/Bestiary/Stat_" + tex[i], x + left[i], y + 78f, parts[i].ToString(), 0.85f);
            }
            return y + 113f;
        }

        private void Stat(string id, string tex, float x, float y, string value, float scale)
        {
            Vector2 size = Textures.Size(tex);
            Ui.Put(_ui.Sprite(id), tex, x, y, 1f, Color.white);
            Text(id + "T", value, x + size.x - 10f, y + size.y / 2f + 2f, 1f, 0.5f, scale, Color.white);
        }

        private float Flavor(string text, float x, float y, float w, float top, float bottom)
        {
            List<string> lines = Wrap(text, w - 12f, 0.8f);
            float h = lines.Count * 20f + 12f;
            if (!Visible(y, h, top, bottom)) return y + h + 4f;
            _ui.Boxes("flavor", 1)[0].Draw("Images/UI/Bestiary/Stat_Panel", 12, x, y, w, h, StatBack);
            for (int i = 0; i < lines.Count; i++) Text("fl" + i, lines[i], x + 6f, y + 6f + i * 20f, 0f, 0f, 0.8f, Color.white);
            return y + h + 4f;
        }

        // 每件一行，“(数量) 概率”；概率按世界难度，宝藏袋难度下只列袋
        private static List<KeyValuePair<int, string>> Drops(MonsterDef def, bool expert)
        {
            var list = new List<KeyValuePair<int, string>>();
            DropEntry d = def.Drops;
            if (d == null) return list;
            if (expert && d.Bag > 0) { list.Add(new KeyValuePair<int, string>(d.Bag, "100%")); return list; }
            foreach (DropRule r in d.Rules)
            {
                float chance = expert ? r.ExpertChance : r.Chance;
                string stack = r.Min != r.Max ? $"({r.Min}-{r.Max}) " : r.Min > 1 ? $"({r.Min}) " : "";
                if (r.OneOf != null)
                {
                    int pick = expert ? r.ExpertPick : r.Pick;
                    foreach (int item in r.OneOf) list.Add(new KeyValuePair<int, string>(item, stack + Percent(chance * Mathf.Min(pick, r.OneOf.Length) / r.OneOf.Length, chance < 0.001f ? 4 : 2)));
                }
                else if (r.Item > 0)
                {
                    float c = r.Alt > 0 ? chance / 2f : chance;
                    list.Add(new KeyValuePair<int, string>(r.Item, stack + Percent(c, c < 0.001f ? 4 : 2)));
                    if (r.Alt > 0) list.Add(new KeyValuePair<int, string>(r.Alt, stack + Percent(c, c < 0.001f ? 4 : 2)));
                }
            }
            return list;
        }

        private static string Percent(float p, int digits)
        {
            string s = (p * 100f).ToString("F" + digits, System.Globalization.CultureInfo.InvariantCulture);
            if (s.Contains(".")) s = s.TrimEnd('0').TrimEnd('.');
            return s + "%";
        }


        private void Portrait(Entry e, Rect r, bool known)
        {
            FAtlasElement bg = Background(e.Region);
            if (bg != null) Ui.Stretch(_ui.Sprite("pBg"), bg, r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f, known ? Color.white : new Color(0.25f, 0.25f, 0.3f));
            else Fill("pBg", r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f, new Color(0.1f, 0.12f, 0.2f));
            var box = new Rect(r.x + 8f, r.y + 8f, r.width - 16f, r.height - 16f);
            if (known) Creature("pIcon", e, box, true, true);
            else Center("pLock", "Images/UI/Bestiary/Icon_Locked", r.center, new Color(1f, 1f, 1f, 0.15f));
            Center("pFront", "Images/UI/Bestiary/Portrait_Front", r.center, Color.white);
        }

        private static FAtlasElement Background(string region)
        {
            if (string.IsNullOrEmpty(region)) return null;
            if (Backgrounds.TryGetValue(region, out FAtlasElement e)) return e;
            string dir = "Scenes" + Path.DirectorySeparatorChar + "Landscape - " + region + Path.DirectorySeparatorChar;
            string path = AssetManager.ResolveFilePath(dir + "Landscape - " + region + " - Flat.png");
            if (File.Exists(path))
            {
                var tex = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                tex.LoadImage(File.ReadAllBytes(path));
                e = Futile.atlasManager.LoadAtlasFromTexture("rwterraria_bestiary_bg_" + region, tex, false).elements[0];
            }
            return Backgrounds[region] = e;
        }

        // animate 为假时停在第 0 帧；portrait 时可放大到 2 倍
        private void Creature(string id, Entry e, Rect box, bool animate, bool portrait)
        {
            MonsterBody body = MonsterDefs.Get(e.Monster, e.Region, e.Stage > 0 ? e.Stage : 0)?.Body;
            FSprite main = _ui.Sprite(id), tint = _ui.Sprite(id + "Tint");
            tint.isVisible = false;
            using (MonsterSprites.Use(e.Monster))
            {
                if (body?.Terra != null) { TerraFrames(main, tint, body.Terra, box, animate, portrait); return; }
                if (Strip(main, e.Monster, box, animate)) return;
                CreatureIcon.Symbol(main, e.Monster, body, box, portrait ? 2f : 1.5f);
            }
        }

        private void TerraFrames(FSprite main, FSprite tint, TerraSpec s, Rect box, bool animate, bool portrait) =>
            CreatureIcon.Terra(main, tint, s, box, animate ? (int)(_time * 8f) % s.Frames : 0, (portrait ? 2f : 1f) * s.Scale);

        private static readonly Dictionary<string, FAtlasElement> Strips = new Dictionary<string, FAtlasElement>();

        internal static void Forget(string monster)
        {
            if (Strips.TryGetValue(monster, out FAtlasElement e) && e != null) Futile.atlasManager.UnloadAtlas(e.atlas.name);
            Strips.Remove(monster);
        }

        private bool Strip(FSprite s, string monster, Rect box, bool animate)
        {
            if (!Strips.TryGetValue(monster, out FAtlasElement whole))
            {
                string path = ContentDb.PathOf(Bestiary.StripPath(monster));
                if (File.Exists(path))
                {
                    var tex = new Texture2D(1, 1, TextureFormat.ARGB32, false) { filterMode = FilterMode.Point };
                    tex.LoadImage(File.ReadAllBytes(path));
                    whole = Futile.atlasManager.LoadAtlasFromTexture("rwterraria_bestiary_strip_" + monster, tex, false).elements[0];
                }
                Strips[monster] = whole;
            }
            if (whole == null) return false;
            Vector2 size = whole.atlas.textureSize;
            int fw = Mathf.Max(1, (int)size.x / StripFrames), fh = (int)size.y;
            int f = animate ? (int)(_time * 20f) % StripFrames : 0;
            FAtlasElement el = whole.atlas.CreateUnnamedElement(f * fw, 0, fw, fh);
            CreatureIcon.Fit(s, el, new Vector2(fw, fh), box, 1f, Color.white);
            return true;
        }


        private void ItemIcon(string id, int type, Vector2 center)
        {
            ItemDef d = ItemDef.Get(type);
            string tex = d?.Texture ?? "Images/Item_" + type;
            Vector2 size = Textures.Size(tex);
            float s = Mathf.Max(size.x, size.y) > 32f ? 32f / Mathf.Max(size.x, size.y) : 1f;
            Ui.Put(_ui.Sprite(id), tex, center.x - size.x * s / 2f, center.y - size.y * s / 2f, s, Color.white);
        }

        private void Center(string id, string tex, Vector2 c, Color color)
        {
            Vector2 size = Textures.Size(tex);
            Ui.Put(_ui.Sprite(id), tex, c.x - size.x / 2f, c.y - size.y / 2f, 1f, color);
        }

        private void Fill(string id, float x, float y, float w, float h, Color c) =>
            Ui.Stretch(_ui.Sprite(id), Futile.atlasManager.GetElementWithName("pixel"), x, y, Mathf.Max(0f, w), h, c);

        private void Text(string id, string text, float x, float y, float ax, float ay, float scale, Color c) =>
            _ui.Text(id, text, TerraFontId.MouseText, x, y, ax, ay, scale, c);

        private void DrawTip(Vector2 m, string tip, Color color)
        {
            if (tip == null) return;
            Vector2 size = TerraText.Measure(tip, TerraFontId.MouseText, 1f);
            Text("tip", tip, Mathf.Min(m.x + 16f, Ui.W - size.x - 20f), m.y + 16f, 0f, 0f, 1f, color);
        }

        private static List<string> Wrap(string text, float width, float scale)
        {
            var lines = new List<string>();
            foreach (string para in text.Split('\n'))
            {
                string line = "";
                int i = 0;
                while (i < para.Length)
                {
                    int j = i + 1;
                    if (para[i] < 0x2E80 && para[i] != ' ')
                        while (j < para.Length && para[j] != ' ' && para[j] < 0x2E80) j++;
                    string piece = para.Substring(i, j - i);
                    if (line.Length > 0 && TerraText.Measure(line + piece, TerraFontId.MouseText, scale).x > width)
                    {
                        lines.Add(line.TrimEnd());
                        line = piece.TrimStart();
                    }
                    else line += piece;
                    i = j;
                }
                lines.Add(line);
            }
            return lines;
        }

        public override void ClearSprites()
        {
            TerraHud.Captures.Remove(Capturing);
            if (_open) TerraInput.Blocked = null;
            if (Current == this) Current = null;
            _root.RemoveFromContainer();
        }
    }
}
