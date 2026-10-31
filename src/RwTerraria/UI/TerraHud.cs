using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 数据只读写 PlayerInventory；动画按泰拉 60Hz 帧推进。
    internal sealed partial class TerraHud : HUD.HudPart
    {
        private const int Trash = InventorySlots.Trash, Equip = InventorySlots.Equip, EquipCount = InventorySlots.EquipCount, ArmorCount = InventorySlots.ArmorCount, HookId = InventorySlots.Hook, MaxSlot = InventorySlots.MaxSlot;
        private const float InvScale = 0.85f, SmallScale = 0.6f, SlotPx = 52f;

        private readonly Player _player;
        private readonly FContainer[] _hiddenByMenu;

        internal Player Player => _player;
        private readonly FContainer _root, _mapUnder, _mapOver, _back, _icons, _text, _front, _tipLayer, _menuLayer, _cursorLayer;
        internal readonly FContainer Modal;
        /// <summary>
        /// 供其它 HudPart 挂载（见 Attach），对应泰拉界面层顺序：World 在小地图之下（房屋旗帜与格子）；Under 在小地图之上、物品栏之下（NPC 对话、商店）；
        /// Panels 在物品栏之上、物品提示之下（图鉴按钮）；Overlay 在物品提示之上（聊天、死亡文字）；Modal 盖住以上（全屏地图、图鉴）；Mouse 在光标之上（拿着的物品、NPC 头像）。
        /// </summary>
        internal readonly FContainer World, Under, Panels, Overlay, Mouse;
        private readonly SlotView[] _slots = new SlotView[MaxSlot + 1];
        private readonly SlotView _mouseItem;
        private readonly FSprite _trashIcon;
        private readonly PanelView _tipBox;
        private const int TipLines = 24;
        private readonly TextView _hotbarName, _title, _coinsLabel, _ammoLabel;
        private readonly TextView[] _tip = new TextView[TipLines];
        private readonly FSprite _defenseIcon, _defenseGlow, _miscIcon, _miscHover;
        private readonly System.Collections.Generic.Dictionary<int, FSprite> _hint = new System.Collections.Generic.Dictionary<int, FSprite>(), _glow = new System.Collections.Generic.Dictionary<int, FSprite>();
        private readonly TextView _defenseText;
        private readonly ManaDisplay _mana;
        private readonly CraftingPanel _craft;
        private float _craftAcc;
        private readonly MinimapView _minimap;
        private readonly InfoView _info;
        private readonly FSprite[] _mapIcons = new FSprite[4];
        private int _mapIconHover = -1;

        internal static TerraHud Current;

        /// <summary>房屋页占用装备栏位置：装备栏与防御不画、不响应。</summary>
        internal static bool EquipHidden;
        internal static bool MiscPage;

        private bool ShowMisc
        {
            get
            {
                VanillaDataSys.ItemDef d = Inv.Mouse?.Def;
                if (PlayerInventory.MiscSlotFor(d) >= 0) return true;
                if (d != null && (d.HeadSlot > -1 || d.BodySlot > -1 || d.LegSlot > -1 || d.Accessory)) return false;
                return MiscPage;
            }
        }
        /// <summary>向导制作栏或重铸栏开着：合成栏不画、不响应。</summary>
        internal static bool CraftHidden;
        internal static System.Func<bool> ShopOpen;
        /// <summary>其它界面的提示，自己没有提示时画它；首行用 ExternalTipColor，物品提示（ExternalTipItem）带底框。</summary>
        internal static System.Collections.Generic.List<TipLine> ExternalTip;
        internal static bool ExternalTipItem;
        /// <summary>其它界面各自是否占着鼠标；本界面重算 UiCapturesMouse 时并入（HudPart.Update 逆序执行，直接写会被这里覆盖）。</summary>
        internal static readonly System.Collections.Generic.List<System.Func<bool>> Captures = new System.Collections.Generic.List<System.Func<bool>>();

        private static bool OthersCapture()
        {
            foreach (System.Func<bool> f in Captures) if (f()) return true;
            return false;
        }
        internal static Color ExternalTipColor = Color.white;
        private readonly LifeDisplay _life;
        private readonly BossBar _bossBar;
        private readonly BuffDisplay _buffs;
        private readonly TerraCursor _cursor;
        private readonly PauseMenuView _menu;
        private readonly float[] _hotbarScale = new float[10];

        private float _frameAcc, _wheel;
        private int _mouseText = 255, _mouseTextDir = -1;
        private int _lastTicks = -1;
        private bool? _osCursor;

        private PlayerInventory Inv => PlayerInventory.For(_player);

        internal TerraHud(HUD.HUD hud, FContainer container, Player player) : base(hud)
        {
            _player = player;
            _root = new FContainer();
            container.AddChild(_root);
            World = Layer(); _mapUnder = Layer(); _mapOver = Layer(); Under = Layer();
            _back = Layer(); _icons = Layer(); _text = Layer(); _front = Layer(); Panels = Layer();
            _tipLayer = Layer(); Overlay = Layer(); Modal = Layer(); _menuLayer = Layer(); _cursorLayer = Layer(); Mouse = Layer();
            for (int i = 0; i < _slots.Length; i++)
                if (i < Equip ? i <= Trash : true) _slots[i] = new SlotView(_back, _icons, _text);
            _trashIcon = Ui.Sprite(_icons);
            _hiddenByMenu = new[] { Under, _back, _icons, _text, _front, Panels, _tipLayer, Overlay, Modal, Mouse };
            _mouseItem = new SlotView(Mouse, Mouse, Mouse);
            _tipBox = new PanelView(_tipLayer);
            for (int i = 0; i < TipLines; i++) _tip[i] = new TextView(_tipLayer, TerraFontId.MouseText);
            _craft = new CraftingPanel(_back, _icons, _text);
            Current = this;
            _hotbarName = new TextView(_text, TerraFontId.MouseText);
            _title = new TextView(_text, TerraFontId.MouseText);
            _coinsLabel = new TextView(_text, TerraFontId.MouseText);
            _ammoLabel = new TextView(_text, TerraFontId.MouseText);
            _life = new LifeDisplay(_back, _front, _text);
            _mana = new ManaDisplay(_back, _front);
            _defenseIcon = Ui.Sprite(_icons);
            _defenseGlow = Ui.Sprite(_icons);
            _miscIcon = Ui.Sprite(_icons);
            _miscHover = Ui.Sprite(_back);
            _defenseText = new TextView(_text, TerraFontId.MouseText);
            _bossBar = new BossBar(_back, _front);
            _buffs = new BuffDisplay(_icons, _text);
            _cursor = new TerraCursor(_cursorLayer);
            _menu = new PauseMenuView(_menuLayer);
            _minimap = new MinimapView(_mapUnder, _mapOver);
            _info = new InfoView(_icons, _text);
            for (int i = 0; i < 4; i++) _mapIcons[i] = Ui.Sprite(_icons);
            for (int i = 0; i < 10; i++) _hotbarScale[i] = i == Inv.Selected ? 1f : 0.75f;
        }

        private FContainer Layer()
        {
            var c = new FContainer();
            _root.AddChild(c);
            return c;
        }

        /// <summary>把 node 挂到当前界面的某层，界面重建后自动改挂；没有界面时摘下。每帧在 Draw 里调。</summary>
        internal static void Attach(FNode node, System.Func<TerraHud, FContainer> layer)
        {
            FContainer c = Current == null ? null : layer(Current);
            if (node.container == c) return;
            if (c == null) node.RemoveFromContainer();
            else c.AddChild(node);
        }

        private bool Paused => _player.room?.game.GamePaused ?? true;

        internal float CursorScale => _cursor.Scale;

        internal void CloseInventory(bool quiet = false)
        {
            if (Inv.Open) ToggleInventory(quiet);
        }

        internal void OpenInventory(bool quiet = false)
        {
            if (!Inv.Open) ToggleInventory(quiet);
        }

        internal static bool ModalOpen => FullMap.IsOpen || BestiaryView.IsOpen;

        private void ToggleInventory(bool quiet = false)
        {
            PlayerInventory inv = Inv;
            inv.Open = !inv.Open;
            if (!quiet) Audio.TerraSound.PlayUi(inv.Open ? Audio.TerraSoundID.MenuOpen : Audio.TerraSoundID.MenuClose);
            InventorySlots.ReturnMouse(_player);
        }

        private TextView _settingsText;
        private float _settingsScale = 0.8f;
        private bool _settingsHover, _settingsPushed;

        private bool SettingsShown => (Inv.Open || _player.dead) && !ModalOpen;

        private Vector2 SettingsCenter => new Vector2(Ui.W - 110f + (_player.dead ? 40f : _settingsPushed ? -140f : 0f), Ui.H - 20f);

        private bool SettingsHit(Vector2 m)
        {
            string label = TerraLang.Interface(62);
            Vector2 size = TerraText.Measure(label, TerraFontId.DeathText, 1f), c = SettingsCenter;
            return m.x > c.x - size.x / 2f && m.x < c.x + size.x / 2f && m.y > c.y - size.y / 2f && m.y < c.y + size.y / 2f - 10f;
        }

        private bool SettingsInput()
        {
            bool hover = SettingsShown && SettingsHit(MouseT());
            if (hover && !_settingsHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _settingsHover = hover;
            if (!hover || !TerraInput.PressedRaw(TerraAction.UseItem)) return false;
            _settingsHover = false;
            _settingsScale = 0.8f;
            PauseMenu.OpenFromInventory(_player.abstractCreature.world.game);
            return true;
        }

        private void EquipLayout(bool minimap, int style)
        {
            bool heart = PlayerSys.PlayerStats.AccessorySlotUsable(_player, PlayerSys.PlayerStats.AccessoryBase);
            int extra = (heart ? 1 : 0) + (PlayerSys.PlayerStats.AccessorySlotUsable(_player, PlayerSys.PlayerStats.AccessoryBase + 1) ? 1 : 0);
            Ui.MH = Mathf.Min(minimap ? 256f : 0f, Ui.H - (heart ? 610f : 600f));
            int rows = EquipCount + extra, push = (int)(56f * InvScale * extra);
            Ui.EquipCrowded = Ui.H < 950f && rows >= 10;
            Ui.EquipTop = 174f + Ui.MH - (Ui.EquipCrowded ? (int)(56f * InvScale * (rows - 9)) : 0);
            _settingsPushed = extra >= 1 && (Ui.H < 620 + push || Ui.H < 870 + push && style == 1);
            _defenseRow = rows - 1 - (_settingsPushed ? 1 : 0);
            int map = style == 1 ? 260 : 0;
            _buffs.Layout(Inv.Open, 3 + (Ui.H > 630 + map ? 1 : 0) + (Ui.H > 680 + map ? 1 : 0) + (Ui.H > 730 + map ? 1 : 0));
        }

        private bool BuffsShown(PlayerInventory inv) => !inv.Open || ShowMisc && !EquipHidden;

        private static void FitLabel(TextView t, string label, string english, float x, Color color)
        {
            Vector2 en = TerraText.Measure(english, TerraFontId.MouseText, 1f);
            float k = en.x / TerraText.Measure(label, TerraFontId.MouseText, 1f).x;
            t.Show(label, x, 84f + (en.y - en.y * k) / 2f, 0.75f * k, color);
        }

        private string HotbarAmmo(PlayerInventory inv, ItemStack item)
        {
            string loaded = Projectiles.Blowgun.Label(_player, item);
            ItemDef d = item?.Def;
            if (loaded != null || d == null || d.UseAmmo <= 0 && d.FishingPole <= 0 && d.TileWand < 0) return loaded;
            int n = 0;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                ItemStack o = inv.Slots[i];
                if (o?.Def == null) continue;
                if (d.TileWand >= 0 ? o.Type == d.TileWand : d.FishingPole > 0 ? o.Def.Bait > 0 : o.Def.Ammo == d.UseAmmo) n += o.Stack;
            }
            return n.ToString();
        }

        private void DrawSettingsButton(bool show)
        {
            if (_settingsText == null) _settingsText = new TextView(_text, TerraFontId.DeathText);
            if (!show) { _settingsText.Hide(); return; }
            string label = TerraLang.Interface(62);
            float fit = TerraText.Measure("Settings", TerraFontId.MouseText, 1f).x / TerraText.Measure(label, TerraFontId.MouseText, 1f).x;
            float s = (_settingsScale - 0.2f) * fit;
            Vector2 size = _settingsText.Measure(label, s), c = SettingsCenter;
            _settingsText.Show(label, c.x - size.x / 2f, c.y - size.y / 2f, s, Color.white);
        }

        /// <summary>每 60Hz 帧在物品栏输入之后调用（商店按住连买）；first 为本 tick 第一帧。</summary>
        internal static event System.Action<Vector2, bool> SlotFrame;

        public override void Update()
        {
            if (Paused || TerraInput.Ticks == _lastTicks) return;
            _lastTicks = TerraInput.Ticks;
            PlayerInventory inv = Inv;
            if (_player.dead) inv.Open = false;
            if (SettingsInput()) return;
            if (_player.dead) return;
            if (ModalOpen) { TerraInput.UiCapturesMouse = true; return; }

            // 先关地图（FullMap 自己处理）与 NPC 对话，再开关物品栏
            if (TerraInput.Pressed(TerraAction.Inventory) && FullMap.ClosedByInventoryTick != TerraInput.Ticks)
            {
                if (UI.NpcUi.Talk != null && UI.NpcUi.Mode == UI.TalkMode.Chat) UI.NpcUi.Close(_player, true);
                else ToggleInventory();
            }
            InventorySlots.ReturnMouse(_player);
            if (TerraInput.Pressed(TerraAction.MapStyle)) CycleMapStyle();
            if (inv.Open && TerraInput.Pressed(TerraAction.UseItem))
            {
                if (_info.HoverToggle >= 0) ToggleInfo(_info.HoverToggle);
                else if (_mapIconHover >= 0) MapIconClicked(_mapIconHover);
            }
            for (int i = 0; i < 10; i++)
                if (TerraInput.Pressed(TerraAction.Hotbar1 + i)) Select(i);
            int notches = (int)_wheel;
            _wheel -= notches;
            if (notches != 0 && !inv.Open) Select(((inv.Selected - notches) % 10 + 10) % 10);

            Vector2 m = MouseT();
            if (!inv.Open) MiscPage = false;
            if (inv.Open && TerraInput.Pressed(TerraAction.UseItem) && inv.Mouse == null && Ui.In(m, MiscIconPos.x, MiscIconPos.y, 40f, 40f))
            {
                MiscPage = !MiscPage;
                if (MiscPage) UI.NpcUi.HousingPage = false;
                UI.NpcUi.MouseNpc = null;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuOpen);
                return;
            }
            int hover = OthersCapture() ? -1 : HoverSlot(m);
            int buff = BuffsShown(inv) ? _buffs.Hover(PlayerSys.PlayerBuffs.For(_player), m) : -1;
            if (buff > 0 && TerraInput.Pressed(TerraAction.Interact) && PlayerSys.PlayerBuffs.For(_player).TryRemove(buff)) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _alt = inv.Open && hover >= 0 ? InventorySlots.AltAction(inv, hover) : InventorySlots.Alt.None;
            _craft.Guide = UI.NpcUi.Talk != null && UI.NpcUi.Mode == UI.TalkMode.Craft ? UI.NpcUi.GuideItem : null;
            if (inv.Open && OthersCapture()) _craft.Refresh(inv, RwTerraria.Items.Stations.Env(_player));
            else if (inv.Open)
            {
                bool left = TerraInput.IsHeld(TerraAction.UseItem), right = TerraInput.IsHeld(TerraAction.Interact);
                bool first = true;
                for (_craftAcc += TerraScale.FramesPerTick; _craftAcc >= 1f; _craftAcc -= 1f)
                {
                    bool lc = first && TerraInput.Pressed(TerraAction.UseItem), rc = first && TerraInput.Pressed(TerraAction.Interact);
                    StackSplit.Step(left || lc, right || rc);
                    if (!CraftHidden)
                        _craft.Frame(inv, RwTerraria.Items.Stations.Env(_player), m, first ? notches : 0, left || lc, right || rc, lc, rc, TerraInput.HeldRaw(TerraAction.QuickMove));
                    if (hover >= 0) SlotInput(hover, lc, rc, right || rc);
                    SlotFrame?.Invoke(m, first);
                    first = false;
                }
            }
            TerraInput.UiCapturesMouse = OverUi(m, hover) || (inv.Open && !CraftHidden && _craft.Hovering) || buff > 0 || OthersCapture();
            if (hover >= 0 && !inv.Open && TerraInput.IsHeld(TerraAction.UseItem)) Select(hover);
        }

        private void Select(int i)
        {
            if (Inv.Selected == i) return;
            Inv.Selected = i;
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }

        private InventorySlots.Alt _alt = InventorySlots.Alt.None;

        public override void Draw(float timeStacker)
        {
            Vector2 screen = hud.rainWorld.options.ScreenSize;
            Ui.W = screen.x;
            Ui.H = screen.y;
            // 雨世界 HudPart 与之后挂到同一容器的东西都在本界面之下，光标始终最上
            FContainer parent = _root.container;
            if (parent != null && parent.GetChildAt(parent.GetChildCount() - 1) != _root) _root.MoveToFront();
            bool paused = Paused, menu = PauseMenu.Visible && PauseMenu.Game == _player.room?.game;
            foreach (FContainer c in _hiddenByMenu) c.isVisible = !menu;
            SetOsCursor(paused && !menu);
            if (!paused && !ModalOpen && !_player.dead && !_player.inShortcut && !OthersCapture()) _wheel += Input.mouseScrollDelta.y;
            bool noMap = _player.room?.world.singleRoomWorld ?? false;
            int style = noMap ? 0 : TerraSettings.MapStyle;
            bool minimap = style == 1 && !_player.dead;
            EquipLayout(minimap, style);

            _frameAcc += Mathf.Min(Time.deltaTime, 0.1f) * 60f;
            int frames = 0;
            for (; _frameAcc >= 1f; _frameAcc -= 1f, frames++)
            {
                StepFrame();
                if (!paused && !ModalOpen) _minimap.Frame(style, MouseT(), TerraInput.HeldRaw(TerraAction.UseItem), () => Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick), _player);
            }

            PlayerInventory inv = Inv;
            Vector2 m = MouseT();
            int hover = paused ? -1 : HoverSlot(m);
            if (!paused) TerraInput.UiCapturesMouse = OverUi(m, hover) || (inv.Open && !CraftHidden && _craft.Hovering) || OthersCapture()
                || (BuffsShown(inv) && _buffs.Hover(PlayerSys.PlayerBuffs.For(_player), m) > 0);
            Color text = Ui.Pm(_mouseText, _mouseText, _mouseText, _mouseText);
            Color invBack = Ui.Pm(220f, 220f, 220f, 220f);

            if (!inv.Open)
            {
                ItemStack sel = inv.Slots[inv.Selected];
                string name = sel == null ? UiStrings.ItemNone : UiStrings.Name(sel);
                _hotbarName.Show(name, 236f - _hotbarName.Measure(name, 1f).x / 2f, 0f, 1f, text);
                _title.Hide(); _coinsLabel.Hide(); _ammoLabel.Hide();
                _trashIcon.isVisible = false;
                foreach (FSprite hint in _hint.Values) hint.isVisible = false;
                foreach (FSprite g in _glow.Values) g.isVisible = false;
                for (int i = 0; i < _slots.Length; i++)
                {
                    SlotView v = _slots[i];
                    if (v == null) continue;
                    if (i >= 10) { v.Hide(); continue; }
                    HotbarRect(i, out float x, out float y, out float s);
                    int a = (int)(75f + 150f * s);
                    bool selected = i == inv.Selected;
                    v.Draw(x, y, s, selected ? "Images/Inventory_Back14" : "Images/Inventory_Back", selected ? Color.white : Ui.Pm(200f, 200f, 200f, 200f), inv.Slots[i], a / 255f, HotbarAmmo(inv, inv.Slots[i]));
                    v.Number(inv.Slots[i] == null ? null : i == 9 ? "0" : (i + 1).ToString(), x + 8f * s, y + 4f * s, s, Ui.Pm(255f, 255f, 255f, a));
                }
            }
            else
            {
                _hotbarName.Hide();
                _title.Show(UiStrings.Inventory, 40f, 0f, 1f, text);
                FitLabel(_coinsLabel, UiStrings.Coins, "Coins", 496f, text);
                FitLabel(_ammoLabel, UiStrings.Ammo, "Ammo", 532f, text);
                Color equipBack = Ui.Pm(50f * 220f / 255f, 106f * 220f / 255f, 64f * 220f / 255f, 220f);
                for (int id = 0; id < _slots.Length; id++)
                {
                    SlotView v = _slots[id];
                    if (v == null) continue;
                    int misc = InventorySlots.MiscIndex(id);
                    if (!SlotRect(id, out float x, out float y, out float s)) { v.Hide(); DrawHint(id, 0f, 0f, 0f, false); DrawFit(id, 0f, 0f, 0f, null, null, default); continue; }
                    ItemStack item = Get(id);
                    bool fav = item != null && item.Favorited;
                    string bg = fav ? "Images/Inventory_Back10" : id < 10 ? "Images/Inventory_Back9" : id == Trash ? "Images/Inventory_Back7" : misc >= 0 ? "Images/Inventory_Back3" : id >= Equip ? "Images/Inventory_Back13" : "Images/Inventory_Back";
                    Color back = fav || misc >= 0 ? invBack : id >= Equip ? equipBack : invBack;
                    float fade = DrawFit(id, x, y, s, item, inv.Mouse, misc >= 0 ? Ui.Pm(100f, 212f, 92f, 255f) : Ui.Pm(100f * 220f / 255f, 212f * 220f / 255f, 128f * 220f / 255f, 255f));
                    back.a *= fade;
                    v.Draw(x, y, s, bg, back, item, fade, Projectiles.Blowgun.Label(_player, item));
                    DrawHint(id, x, y, s, item == null, fade);
                    if (id < 10)
                    {
                        bool selected = id == inv.Selected;
                        v.Number(id == 9 ? "0" : (id + 1).ToString(), x + 6f * s, y + (selected ? 2f : 4f) * s, s, selected ? Ui.Pm(200f, 200f, 200f, 200f) : invBack);
                    }
                    else v.Number(null, 0f, 0f, 1f, text);
                    if (id == Trash)
                    {
                        if (item != null) _trashIcon.isVisible = false;
                        else
                        {
                            Vector2 ts = Textures.Size("Images/Trash");
                            Ui.Put(_trashIcon, "Images/Trash", x + (SlotPx * s - ts.x * s) / 2f, y + (SlotPx * s - ts.y * s) / 2f, s, Ui.Pm(100f, 100f, 100f, 100f));
                        }
                    }
                }
            }

            _craft.Draw(_mouseText, inv.Open && !paused && !CraftHidden);
            bool miscTip = DrawMiscIcon(inv.Open && !paused, m);

            string mapTip = null, infoTip = null;
            if (ModalOpen || _player.room == null) { _minimap.Hide(); _info.Hide(); }
            else if (UI.NpcUi.Talk != null && UI.NpcUi.Mode == UI.TalkMode.Chat) { mapTip = _minimap.Draw(_player, RegionMap.For(hud), style, m); _info.Hide(); }
            else
            {
                mapTip = _minimap.Draw(_player, RegionMap.For(hud), style, m);
                var lines = new System.Collections.Generic.List<InfoLine>();
                if (!inv.Open) lines.Add(InfoDisplays.KarmaLine(_player));
                lines.AddRange(InfoDisplays.Lines(_player, inv.Open));
                infoTip = _info.Draw(lines, inv.Open, minimap, m, _mouseText, () => Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick));
            }
            string styleTip = DrawMapIcons(inv.Open && !paused && !ModalOpen && !noMap, m, style);

            PlayerHealth h = PlayerHealth.For(_player);
            _life.Draw(h, _cursor.Scale, text, HeadTop(timeStacker), inv.Open);
            _mana.Draw(PlayerMana.For(_player), _cursor.Scale);
            int hoverBuff = _buffs.Draw(PlayerBuffs.For(_player), BuffsShown(inv) && !paused, m, frames);
            DrawDefense(inv.Open && !paused && !EquipHidden && !ShowMisc, m);
            _bossBar.Draw(Bosses.BossDirector.Showing);

            if (inv.Mouse != null && !paused && !ModalOpen) _mouseItem.Draw(m.x, m.y, _cursor.Scale, null, Color.white, inv.Mouse, 1f);
            else _mouseItem.Hide();

            ItemStack hovered = hover >= 0 && !paused ? Get(hover) : null;
            if (UI.NpcUi.MouseNpc != null) HideTooltip();
            else if (hovered != null && !inv.Open)
                DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(UiStrings.Name(hovered) + (hovered.Stack > 1 ? " (" + hovered.Stack + ")" : "")) }, UiStrings.RareColor(hovered.Def?.Rare ?? 0), false, false);
            else if (hovered != null) DrawTooltip(m, hovered, null, inv.Mouse != null, hover >= Equip && hover < Equip + ArmorCount);
            else if (InventorySlots.MiscIndex(hover) >= 0 && inv.Open && !paused) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(VanillaDataSys.TerraLang.Interface(MiscTip[InventorySlots.MiscIndex(hover)])) }, Color.white, inv.Mouse != null, false);
            else if (miscTip) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(VanillaDataSys.TerraLang.Interface(79)) }, Color.white, inv.Mouse != null, false);
            else if (inv.Open && !paused && !CraftHidden && _craft.HoverItem != null) DrawTooltip(m, _craft.HoverItem, _craft.HoverName, inv.Mouse != null, false);
            else if (hoverBuff > 0) DrawLines(m, BuffDisplay.Tooltip(hoverBuff), Color.white, inv.Mouse != null, false);
            else if (_defenseHover) DrawLines(m, DefenseTooltip(), Color.white, inv.Mouse != null, false);
            else if ((infoTip ?? styleTip ?? mapTip) != null && !paused) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(infoTip ?? styleTip ?? mapTip) }, Color.white, inv.Mouse != null, false);
            else if (ExternalTip != null && !paused) DrawLines(m, ExternalTip, ExternalTipColor, inv.Mouse != null, ExternalTipItem);
            else HideTooltip();

            DrawSettingsButton(!paused && SettingsShown);
            if (menu) _menu.Draw(m);
            else _menu.Hide();
            InventorySlots.Alt alt = inv.Open && !paused && hover >= 0 ? InventorySlots.AltAction(inv, hover) : InventorySlots.Alt.None;
            _cursor.Draw(m, !paused || menu, Items.SmartCursor.On && !menu, menu ? -1 : (int)alt);
        }

        private void StepFrame()
        {
            _cursor.Step();
            _settingsScale = _settingsHover ? Mathf.Min(0.96f, _settingsScale + 0.02f) : Mathf.Max(0.8f, _settingsScale - 0.02f);
            _mouseText += _mouseTextDir;
            if (_mouseText >= 255) _mouseTextDir = -1;
            if (_mouseText <= 190) _mouseTextDir = 1;
            for (int i = 0; i < 10; i++)
            {
                if (i == Inv.Selected) { if (_hotbarScale[i] < 1f) _hotbarScale[i] = Mathf.Min(1f, _hotbarScale[i] + 0.05f); }
                else if (_hotbarScale[i] > 0.75f) _hotbarScale[i] = Mathf.Max(0.75f, _hotbarScale[i] - 0.05f);
            }
        }

        private Vector2? HeadTop(float timeStacker)
        {
            RoomCamera cam = _player.room?.game.cameras[0];
            if (cam == null || _player.room != cam.room || _player.inShortcut) return null;
            TerraPlayerState st = TerraPlayerState.For(_player);
            Vector2 feet = Vector2.Lerp(st.LastFeet, st.Feet, timeStacker);
            Vector2 f = TerraScale.RoomToScreen(cam, feet + new Vector2(0f, st.BodyH), timeStacker);
            return new Vector2(f.x, Ui.H - f.y);
        }

        private bool _defenseHover;
        private int _defenseRow;

        public override void ClearSprites()
        {
            TerraInput.UiCapturesMouse = false;
            if (Current == this) Current = null;
            Cursor.visible = !hud.rainWorld.options.fullScreen;
            _root.RemoveFromContainer();
        }
    }
}
