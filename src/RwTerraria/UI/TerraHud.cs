using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 泰拉物品栏界面：数据只读写 PlayerInventory，动画按 60Hz 帧推进。
    internal sealed partial class TerraHud : HUD.HudPart
    {
        private const int Trash = InventorySlots.Trash, Equip = InventorySlots.Equip, EquipCount = InventorySlots.EquipCount, ArmorCount = InventorySlots.ArmorCount;
        private const float InvScale = 0.85f, SmallScale = 0.6f, SlotPx = 52f;

        private readonly Player _player;
        private readonly FContainer[] _hiddenByMenu;

        internal Player Player => _player;
        private readonly FContainer _root, _mapUnder, _mapOver, _back, _icons, _text, _front, _tipLayer, _menuLayer, _cursorLayer;
        internal readonly FContainer Modal;
        internal readonly FContainer World, Under, Panels, Overlay, Mouse;
        private readonly SlotView[] _slots = new SlotView[InventorySlots.ChestEnd];
        private readonly SlotView _mouseItem;
        private readonly FSprite _cursorIcon;
        private readonly FSprite _trashIcon;
        private readonly PanelView _tipBox;
        private const int TipLines = 24;
        private readonly TextView _hotbarName, _title, _coinsLabel, _ammoLabel;
        private readonly TextView[] _tip = new TextView[TipLines];
        private readonly FSprite _defenseIcon, _defenseGlow, _echoIcon, _miscIcon, _miscHover, _lockIcon, _lockGlow, _replaceIcon, _replaceGlow, _rulerIcon, _rulerGlow;
        private readonly SlotView _overrideSlot;
        private readonly FSprite[] _cd = new FSprite[11];
        private readonly System.Collections.Generic.Dictionary<int, FSprite> _hint = new System.Collections.Generic.Dictionary<int, FSprite>(), _glow = new System.Collections.Generic.Dictionary<int, FSprite>();
        private readonly TextView _defenseText, _echoText;
        private readonly ManaDisplay _mana;
        private readonly CraftingPanel _craft;
        private float _craftAcc;
        private readonly MinimapView _minimap;
        private readonly InfoView _info;
        private const int InfoEvery = 4;
        private readonly System.Collections.Generic.List<InfoLine> _infoLines = new System.Collections.Generic.List<InfoLine>();
        private int _infoAt;
        private bool _infoStale = true, _infoOpen;
        private readonly FSprite[] _mapIcons = new FSprite[4];
        private int _mapIconHover = -1;

        internal static TerraHud Current;

        internal static bool EquipHidden;
        internal static bool CarryingEquip => Current?.Inv.Mouse?.Def is VanillaDataSys.ItemDef d
            && (PlayerInventory.MiscSlotFor(d) >= 0 || d.HeadSlot > -1 || d.BodySlot > -1 || d.LegSlot > -1 || d.Accessory || d.MountType != -1 || Projectiles.GrappleSpec.IsHook(d));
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
        internal static bool CraftHidden;
        internal static System.Func<bool> ShopOpen;
        internal static bool ChestOrShopOpen => ChestShown || (ShopOpen?.Invoke() ?? false) && !CraftingPanel.CoversChest;
        internal static bool ChestShown => Chests.Open != null && !CraftingPanel.CoversChest;
        internal static System.Collections.Generic.List<TipLine> ExternalTip;
        internal static bool ExternalTipItem;
        /// <summary>HudPart.Update 逆序执行，直接写 UiCapturesMouse 会被本界面覆盖，所以在这里并入。</summary>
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

        internal PlayerInventory Inv => PlayerInventory.For(_player);

        internal TerraHud(HUD.HUD hud, FContainer container, Player player) : base(hud)
        {
            _player = player;
            _root = new FContainer();
            container.AddChild(_root);
            World = Layer(); _mapUnder = Layer(); _mapOver = Layer(); Under = Layer();
            _back = Layer(); _icons = Layer(); _text = Layer(); _front = Layer(); Panels = Layer();
            _tipLayer = Layer(); Overlay = Layer(); Modal = Layer(); _menuLayer = Layer(); _cursorLayer = Layer(); Mouse = Layer();
            for (int i = 0; i < _slots.Length; i++)
                if (i <= Trash || i >= Equip && i < InventorySlots.VanityEnd || InventorySlots.ChestIndex(i) >= 0) _slots[i] = new SlotView(_back, _icons, _text);
            _trashIcon = Ui.Sprite(_icons);
            _hiddenByMenu = new[] { World, Under, _back, _icons, _text, _front, Panels, _tipLayer, Overlay, Modal, Mouse };
            _mouseItem = new SlotView(Mouse, Mouse, Mouse);
            _cursorIcon = Ui.Sprite(Mouse);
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
            _echoIcon = Ui.Sprite(_icons);
            _miscIcon = Ui.Sprite(_icons);
            _miscHover = Ui.Sprite(_back);
            _lockIcon = Ui.Sprite(_icons);
            _replaceIcon = Ui.Sprite(_icons);
            _replaceGlow = Ui.Sprite(_icons);
            _rulerIcon = Ui.Sprite(_icons);
            _rulerGlow = Ui.Sprite(_icons);
            _lockGlow = Ui.Sprite(_icons);
            _overrideSlot = new SlotView(_back, _icons, _text);
            for (int i = 0; i < _cd.Length; i++) _cd[i] = Ui.Sprite(_icons);
            _defenseText = new TextView(_text, TerraFontId.MouseText);
            _echoText = new TextView(_text, TerraFontId.MouseText);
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

        internal static void Attach(FNode node, System.Func<TerraHud, FContainer> layer)
        {
            FContainer c = Current == null ? null : layer(Current);
            if (node.container == c) return;
            if (c == null) node.RemoveFromContainer();
            else c.AddChild(node);
        }

        private RainWorldGame Game => _player.abstractCreature.world.game;
        private bool Paused => Game.GamePaused || PauseMenu.Game == Game || _player.room == null;

        internal float CursorScale => _cursor.Scale;

        internal void CloseInventory(bool quiet = false)
        {
            if (Inv.Open) ToggleInventory(quiet);
        }

        internal void OpenInventory(bool quiet = false)
        {
            if (!Inv.Open && !_player.dead) ToggleInventory(quiet);
        }

        internal static bool ModalOpen => FullMap.IsOpen || FancyOpen || Signs.IsOpen;
        internal static bool FancyOpen => BestiaryView.IsOpen || EmotesView.IsOpen;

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
            PauseMenu.OpenFromInventory(Game);
            return true;
        }

        private void EquipLayout(bool minimap, int style)
        {
            int extra = InventorySlots.AccessoryShown(_player, PlayerSys.PlayerStats.AccessoryBase) ? 1 : 0;
            Ui.MH = Mathf.Min(minimap ? 256f : 0f, Ui.H - 600f);
            int rows = ArmorCount + PlayerSys.PlayerStats.AccessoryBase + extra, push = (int)(56f * InvScale * extra);
            Ui.EquipCrowded = Ui.H < 950f && rows >= 10;
            Ui.EquipTop = 174f + Ui.MH - (Ui.EquipCrowded ? (int)(56f * InvScale * (rows - 9)) : 0);
            _settingsPushed = extra >= 1 && (Ui.H < 620 + push || Ui.H < 870 + push && style == 1);
            _defenseRow = rows - 1 - (_settingsPushed ? 1 : 0);
            int map = style == 1 ? 260 : 0;
            _buffs.Layout(Inv.Open, 3 + (Ui.H > 630 + map ? 1 : 0) + (Ui.H > 680 + map ? 1 : 0) + (Ui.H > 730 + map ? 1 : 0));
        }

        private bool BuffsShown(PlayerInventory inv) => !FancyOpen && (!inv.Open || ShowMisc && !EquipHidden);

        private static void FitLabel(TextView t, string label, string english, float x, Color color)
        {
            Vector2 en = TerraText.Measure(english, TerraFontId.MouseText, 1f);
            float k = en.x / TerraText.Measure(label, TerraFontId.MouseText, 1f).x;
            t.Show(label, x, 84f + (en.y - en.y * k) / 2f, 0.75f * k, color);
        }

        private string HotbarAmmo(PlayerInventory inv, ItemStack item)
        {
            ItemDef d = item?.Def;
            if (d == null || d.UseAmmo <= 0 && d.FishingPole <= 0 && d.TileWand < 0) return null;
            int n = 0;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                ItemStack o = inv.Slots[i];
                if (o?.Def == null) continue;
                if (d.TileWand >= 0 ? o.Type == d.TileWand : d.FishingPole > 0 ? o.Def.Bait > 0 : o.Def.Ammo == d.UseAmmo) n += o.Stack;
            }
            return IdStrings.Of("", n);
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

        internal static event System.Action<Vector2, bool> SlotFrame;

        internal static bool HideUI;

        public override void Update()
        {
            if (Paused || TerraInput.Ticks == _lastTicks) return;
            _lastTicks = TerraInput.Ticks;
            PlayerInventory inv = Inv;
            if (_player.dead) inv.Open = false;
            if (_wasOpen && !inv.Open)
            {
                foreach (ItemStack s in inv.Slots) if (s != null) s.New = false;
                CraftingWindow.Close(true);
                CraftingPanel.ClassicFilter = null;
            }
            _wasOpen = inv.Open;
            bool guide = UI.NpcUi.Talk != null && UI.NpcUi.Mode == UI.TalkMode.Craft;
            if (_wasGuide && !guide) CraftingWindow.Close(true);
            _wasGuide = guide;
            if(Signs.IsOpen){Signs.Update(_player);TerraInput.UiCapturesMouse=true;return;}
            if (SettingsInput()) return;
            if (_player.dead) { InventorySlots.ReturnMouse(_player); return; }
            if (ModalOpen) { TerraInput.UiCapturesMouse = true; return; }

            if (TerraInput.Pressed(TerraAction.Inventory) && FullMap.ClosedByInventoryTick != TerraInput.Ticks)
            {
                if (UI.NpcUi.Talk != null && UI.NpcUi.Mode == UI.TalkMode.Chat) UI.NpcUi.Close(_player, true);
                else ToggleInventory();
            }
            InventorySlots.ReturnMouse(_player);
            if (TerraInput.Pressed(TerraAction.MapStyle)) CycleMapStyle();
            if (inv.Open && !HideUI && TerraInput.Pressed(TerraAction.UseItem))
            {
                if (_info.HoverToggle >= 0) ToggleInfo(_info.HoverToggle);
                else if (_mapIconHover >= 0) MapIconClicked(_mapIconHover);
                else if (_sortHover) SortClicked();
                else if (_stackHover) StackClicked();
                else if (_chestButton >= 0) ChestClicked(_chestButton);
            }
            if (inv.Open && !HideUI && TerraInput.Pressed(TerraAction.Interact) && _stackHover) StackModeClicked();
            for (int i = 0; i < 10; i++)
                if (TerraInput.Pressed(TerraAction.Hotbar1 + i)) Select(i);
            int notches = (int)_wheel;
            _wheel -= notches;
            if (notches != 0 && !inv.Open) Select(((ItemUser.For(_player).Hotbar - notches) % 10 + 10) % 10);
            if (HideUI) { TerraInput.UiCapturesMouse = OthersCapture(); return; }

            Vector2 m = MouseT();
            if (!inv.Open) MiscPage = false;
            if (inv.Open && TerraInput.Pressed(TerraAction.UseItem) && ReplaceHovered(m))
            {
                inv.BlockReplaceOff = !inv.BlockReplaceOff;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.Unlock);
                return;
            }
            if (inv.Open && TerraInput.Pressed(TerraAction.UseItem) && RulerToggleHovered(m))
            {
                inv.RulerOn = !inv.RulerOn;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                return;
            }
            if (inv.Open && TerraInput.Pressed(TerraAction.UseItem) && LockHovered(m))
            {
                inv.HotbarLocked = !inv.HotbarLocked;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.Unlock);
                return;
            }
            int tick = TickHover(m);
            if (tick >= 0 && TerraInput.Pressed(TerraAction.UseItem))
            {
                Toggle(tick);
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                return;
            }
            int loadout = LoadoutHover(m);
            if (loadout >= 0 && TerraInput.Pressed(TerraAction.UseItem))
            {
                TrySwitchLoadout(_player, loadout);
                return;
            }
            if (inv.Open && TerraInput.Pressed(TerraAction.UseItem) && inv.Mouse == null && Ui.In(m, MiscIconPos.x, MiscIconPos.y, 40f, 40f))
            {
                MiscPage = !MiscPage;
                if (MiscPage) UI.NpcUi.HousingPage = false;
                UI.NpcUi.MouseNpc = null;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuOpen);
                return;
            }
            int hover = OthersCapture() || tick >= 0 ? -1 : HoverSlot(m);
            int buff = BuffsShown(inv) ? _buffs.Hover(PlayerSys.PlayerBuffs.For(_player), m) : -1;
            if (buff > 0 && TerraInput.Pressed(TerraAction.Interact) && PlayerSys.PlayerBuffs.For(_player).TryRemove(buff))
            {
                Projectiles.Pets.HideSlotOf(inv, buff);
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            }
            _alt = inv.Open && hover >= 0 ? InventorySlots.AltAction(inv, hover) : InventorySlots.Alt.None;
            _craft.Guide = UI.NpcUi.Talk != null && UI.NpcUi.Mode == UI.TalkMode.Craft ? UI.NpcUi.GuideItem : null;
            if (inv.Open)
            {
                // 商店格属于别的界面，但连买的节奏与本界面共用，所以照样逐帧推进
                bool others = OthersCapture();
                if (others) _craft.Refresh(inv, RwTerraria.Items.Stations.Env(_player));
                bool left = TerraInput.IsHeld(TerraAction.UseItem), right = TerraInput.IsHeld(TerraAction.Interact);
                bool first = true;
                for (_craftAcc += TerraScale.FramesPerTick; _craftAcc >= 1f; _craftAcc -= 1f)
                {
                    bool lc = first && TerraInput.Pressed(TerraAction.UseItem), rc = first && TerraInput.Pressed(TerraAction.Interact);
                    StackSplit.Step(left || lc, right || rc);
                    if (CraftHidden || others) _craft.ClearHover();
                    else
                        _craft.Frame(inv, RwTerraria.Items.Stations.Env(_player), m, first ? notches : 0, left || lc, right || rc, lc, rc, TerraInput.HeldRaw(TerraAction.QuickMove));
                    if (hover >= 0)
                    {
                        SlotInput(hover, lc, rc, right || rc);
                        if (lc || rc || right) CoinAnim.Force(hover, Get(hover));
                    }
                    SlotFrame?.Invoke(m, first);
                    first = false;
                }
            }
            TerraInput.UiCapturesMouse = OverUi(m, hover) || (inv.Open && !CraftHidden && _craft.Hovering) || buff > 0 || OthersCapture();
            if (hover >= 0 && !inv.Open && TerraInput.IsHeld(TerraAction.UseItem)) Select(hover);
        }

        private void Select(int i)
        {
            if (ItemUser.For(_player).Select(i)) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
        }

        private InventorySlots.Alt _alt = InventorySlots.Alt.None;
        private bool _wasOpen, _wasGuide;
        internal static float TestWheel;

        internal void CraftWindowOpened()
        {
            Inv.Open = true;
            _craft.Window.OnOpen(_craft);
        }
        internal static int UiFrames;

        public override void Draw(float timeStacker)
        {
            Vector2 screen = hud.rainWorld.options.ScreenSize;
            Ui.W = screen.x;
            Ui.H = screen.y;
            // 后挂进同一容器的东西会盖住本界面，每帧移回最上
            FContainer parent = _root.container;
            if (parent != null && parent.GetChildAt(parent.GetChildCount() - 1) != _root) _root.MoveToFront();
            bool paused = Paused, gamePaused = Game.GamePaused, menu = PauseMenu.Visible && PauseMenu.Game == Game;
            if (Input.GetKeyDown(KeyCode.F11))
            {
                HideUI = !HideUI;
                Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            }
            foreach (FContainer c in _hiddenByMenu) c.isVisible = !menu && !(HideUI && c != Modal);
            _mapUnder.isVisible = _mapOver.isVisible = _cursorLayer.isVisible = !HideUI;
            SetOsCursor(gamePaused && !menu);
            // 测试接管光标时不读真实滚轮，免得录像时桌面上的滚动切走快捷栏
            if (!paused && !ModalOpen && !_player.dead && !_player.inShortcut && !OthersCapture() && TerraInput.MouseScreenOverride == null) _wheel += Input.mouseScrollDelta.y;
            _wheel += TestWheel;
            TestWheel = 0f;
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
            if (!paused && !HideUI) TerraInput.UiCapturesMouse = OverUi(m, hover) || (inv.Open && !CraftHidden && _craft.Hovering) || OthersCapture()
                || (BuffsShown(inv) && _buffs.Hover(PlayerSys.PlayerBuffs.For(_player), m) > 0);
            Color text = Ui.Pm(_mouseText, _mouseText, _mouseText, _mouseText);
            Color invBack = Ui.Pm(220f, 220f, 220f, 220f);
            FindPipes(timeStacker);
            DrawRuler(true);

            if (!inv.Open)
            {
                bool fancy = FancyOpen;
                ItemStack sel = inv.Slots[inv.Selected];
                string name = sel == null ? UiStrings.ItemNone : UiStrings.Name(sel);
                if (fancy) _hotbarName.Hide();
                else _hotbarName.Show(name, 236f - _hotbarName.Measure(name, 1f).x / 2f, 0f, 1f, text);
                _title.Hide(); _coinsLabel.Hide(); _ammoLabel.Hide();
                _trashIcon.isVisible = false;
                foreach (FSprite hint in _hint.Values) hint.isVisible = false;
                foreach (FSprite g in _glow.Values) g.isVisible = false;
                foreach (FSprite g in _pulse.Values) g.isVisible = false;
                for (int i = 0; i < _slots.Length; i++)
                {
                    SlotView v = _slots[i];
                    if (v == null) continue;
                    if (i >= 10 || fancy)
                    {
                        v.Hide();
                        if (i < 10) _cd[i].isVisible = false;
                        continue;
                    }
                    HotbarRect(i, out float x, out float y, out float s);
                    float fade = Ui.PipeFade(x, y, SlotPx * s, SlotPx * s);
                    float a = (int)(75f + 150f * s) * fade;
                    bool selected = i == inv.Selected && !ItemUser.For(_player).SelectOverridden;
                    bool original = ItemUser.For(_player).SelectOverridden && i == ItemUser.For(_player).Hotbar;
                    Color back = selected || original ? Color.white : Ui.Pm(200f, 200f, 200f, 200f);
                    back.a *= fade;
                    v.Draw(x, y, s, selected ? "Images/Inventory_Back14" : original ? "Images/Inventory_Back20" : "Images/Inventory_Back", back, inv.Slots[i], a / 255f, HotbarAmmo(inv, inv.Slots[i]));
                    v.Number(inv.Slots[i] == null ? null : i == 9 ? "0" : IdStrings.Of("", i + 1), x + 8f * s, y + 4f * s, s, Ui.Pm(255f, 255f, 255f, a));
                    DrawPotionCd(_cd[i], x, y, s, inv.Slots[i], a);
                }
            }
            else
            {
                _hotbarName.Hide();
                _title.Show(UiStrings.Inventory, 40f, 0f, 1f, text);
                FitLabel(_coinsLabel, UiStrings.Coins, "Coins", 496f, text);
                FitLabel(_ammoLabel, UiStrings.Ammo, "Ammo", 532f, text);
                Color equipBack = Ui.Pm(50f * 220f / 255f, 106f * 220f / 255f, 64f * 220f / 255f, 220f), wornBack = EquipBack(false), vanityBack = EquipBack(true);
                for (int id = 0; id < _slots.Length; id++)
                {
                    SlotView v = _slots[id];
                    if (v == null) continue;
                    int misc = InventorySlots.MiscIndex(id);
                    if (!SlotRect(id, out float x, out float y, out float s)) { v.Hide(); DrawHint(id, 0f, 0f, 0f, false); DrawFit(id, 0f, 0f, 0f, null, null, default); continue; }
                    ItemStack item = Get(id);
                    bool fav = item != null && item.Favorited;
                    bool chest = InventorySlots.ChestIndex(id) >= 0;
                    string bg = fav ? "Images/Inventory_Back10" : item != null && item.New ? "Images/Inventory_Back15" : id < 10 ? "Images/Inventory_Back9" : id == Trash ? "Images/Inventory_Back7" : misc >= 0 ? "Images/Inventory_Back3" : chest ? "Images/Inventory_Back5" : id >= Equip ? "Images/Inventory_Back13" : "Images/Inventory_Back";
                    Color back = fav || misc >= 0 || chest ? invBack : InventorySlots.IsEquip(id) ? (InventorySlots.VanityIndex(id) >= 0 ? vanityBack : wornBack) : id >= Equip ? equipBack : invBack;
                    if (InventorySlots.LockedAccessory(_player, id) >= 0) back = Ui.Pm(80f, 80f, 80f, 80f);
                    if (!fav && item != null && item.New) { float k = _mouseText / 255f * 0.2f + 0.8f; back = new Color(invBack.r * k, invBack.g * k, invBack.b * k, invBack.a); }
                    if (!fav && item != null && (id < PlayerInventory.TotalSlots || chest) && ItemSorting.Glow.TryGetValue(item, out Vector2 glow)) { bg = "Images/Inventory_Back13"; back = SortGlow(glow, chest); }
                    float fade = DrawFit(id, x, y, s, item, inv.Mouse, misc >= 0 ? Ui.Pm(100f, 212f, 92f, 255f) : Ui.Pm(100f * 220f / 255f, 212f * 220f / 255f, 128f * 220f / 255f, 255f));
                    back.a *= fade;
                    v.Draw(x, y, s, bg, back, item, fade, null, id < PlayerInventory.TotalSlots || chest ? CoinAnim.Of(id, item) : (CoinAnim.State?)null);
                    DrawHint(id, x, y, s, item == null, fade);
                    if (id < PlayerInventory.TotalSlots) DrawPulse(id, x, y, s, item);
                    if (id < 10)
                    {
                        bool selected = id == inv.Selected;
                        v.Number(id == 9 ? "0" : IdStrings.Of("", id + 1), x + 6f * s, y + (selected ? 2f : 4f) * s, s, selected ? Color.white : invBack);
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

            DrawOverrideSlot(!inv.Open);
            string lockTip = DrawHotbarLock(inv.Open && !paused, m), replaceTip = DrawBlockReplace(inv.Open && !paused, m);
            lockTip = lockTip ?? replaceTip ?? DrawRulerToggle(inv.Open && !paused, m);
            _craft.Draw(_mouseText, inv.Open && !paused && !CraftHidden);
            bool miscTip = DrawMiscIcon(inv.Open && !paused, m);
            string loadoutTip = DrawLoadouts(!paused && LoadoutsShown, m);
            string tickTip = DrawTicks(inv.Open && !paused, m);
            string sortTip = DrawSortButton(inv.Open && !paused && SortShown, m), stackTip = DrawStackButton(inv.Open && !paused && SortShown, m);
            DrawChest(inv.Open && !paused && ChestShown, m, frames);

            string mapTip = null, infoTip = null;
            if (FullMap.IsOpen || FancyOpen || _player.room == null) { _minimap.Hide(); _info.Hide(); }
            else if (Signs.IsOpen || UI.NpcUi.Talk != null && UI.NpcUi.Mode == UI.TalkMode.Chat) { mapTip = _minimap.Draw(_player, RegionMap.For(hud), style, m); _info.Hide(); }
            else
            {
                mapTip = _minimap.Draw(_player, RegionMap.For(hud), style, m);
                int clock = _player.room.game.clock;
                if (_infoStale || inv.Open != _infoOpen || Mathf.Abs(clock - _infoAt) >= InfoEvery)
                {
                    _infoLines.Clear();
                    if (!inv.Open) _infoLines.Add(InfoDisplays.KarmaLine(_player));
                    _infoLines.AddRange(InfoDisplays.Lines(_player, inv.Open));
                    _infoStale = false;
                    _infoOpen = inv.Open;
                    _infoAt = clock;
                }
                infoTip = _info.Draw(_infoLines, inv.Open, minimap, m, _mouseText, () => Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick));
            }
            string styleTip = DrawMapIcons(inv.Open && !paused && !ModalOpen && !noMap, m, style);

            PlayerHealth h = PlayerHealth.For(_player);
            _life.Draw(h, _cursor.Scale, text, HeadTop(timeStacker), inv.Open);
            _mana.Draw(PlayerMana.For(_player), _cursor.Scale);
            int hoverBuff = _buffs.Draw(_player, PlayerBuffs.For(_player), BuffsShown(inv) && !paused, m, frames);
            DrawDefense(inv.Open && !paused && !EquipHidden && !ShowMisc, m);
            _bossBar.Draw(Bosses.BossDirector.Showing);

            if (inv.Mouse != null && !paused && !ModalOpen) _mouseItem.Draw(m.x, m.y, _cursor.Scale, null, Color.white, inv.Mouse, 1f);
            else _mouseItem.Hide();
            ItemStack held = inv.Held;
            RoomCamera cam = _player.room?.game.cameras[0];
            int chestIcon = 0;
            string chestTip = null;
            bool chestHint = !paused && !ModalOpen && !TerraInput.UiCapturesMouse && cam?.room == _player.room && cam != null
                && Chests.Hint(_player, TerraInput.MouseRoom(cam), out chestIcon, out chestTip);
            bool carrying = inv.Mouse != null && !paused && !ModalOpen;
            WorldItem ground = !carrying && !paused && !ModalOpen && cam?.room == _player.room && cam != null ? WorldItem.Under(_player.room, TerraInput.MouseRoom(cam)) : null;
            if (chestIcon > 0) Ui.Put(_cursorIcon, new ItemStack(chestIcon).Texture, m.x + 10f, m.y + 10f, _cursor.Scale, Color.white);
            else if (!paused && !ModalOpen && ground == null && held != null && held.Type == ItemUser.For(_player).CursorIcon) Ui.Put(_cursorIcon, held.Texture, m.x + 10f, m.y + 10f, _cursor.Scale, Color.white);
            else _cursorIcon.isVisible = false;

            ItemStack hovered = hover >= 0 && !paused && !carrying ? Get(hover) : null;
            if (UI.NpcUi.MouseNpc != null) HideTooltip();
            else if (tickTip != null) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(tickTip) }, Color.white, false, false);
            else if (hovered != null && !inv.Open)
                DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(UiStrings.Name(hovered) + (hovered.Stack > 1 ? " (" + hovered.Stack + ")" : "")) }, UiStrings.RareColor(hovered.Def?.ShownRare ?? 0), false, false);
            else if (hovered != null) DrawTooltip(m, hovered, null, inv.Mouse != null, hover >= Equip && hover < Equip + ArmorCount, InventorySlots.VanityIndex(hover) >= 0);
            else if (EmptyTip(hover) != null && inv.Open && !paused && !carrying) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(EmptyTip(hover)) }, Color.white, inv.Mouse != null, false);
            else if (lockTip != null) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(lockTip) }, Color.white, inv.Mouse != null, false);
            else if (loadoutTip != null) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(loadoutTip) }, Color.white, inv.Mouse != null, false);
            else if (miscTip) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(VanillaDataSys.TerraLang.Interface(79)) }, Color.white, inv.Mouse != null, false);
            else if (inv.Open && !paused && !carrying && !CraftHidden && _craft.HoverItem != null) DrawTooltip(m, _craft.HoverItem, _craft.HoverName, inv.Mouse != null, false, false, _craft.Window.MissingLine);
            else if (hoverBuff > 0) DrawLines(m, BuffDisplay.Tooltip(_player, hoverBuff), Color.white, inv.Mouse != null, false);
            else if (_defenseHover) DrawLines(m, DefenseTooltip(), Color.white, inv.Mouse != null, false);
            else if (_echoHover) DrawLines(m, EchoTooltip(), Color.white, inv.Mouse != null, false);
            else if (ButtonTip(sortTip, stackTip, infoTip, styleTip, mapTip) is string buttonTip && !paused) DrawLines(m, SplitTip(buttonTip), Color.white, inv.Mouse != null, false);
            else if (ExternalTip != null && !paused) DrawLines(m, ExternalTip, ExternalTipColor, inv.Mouse != null, ExternalTipItem);
            else if (chestHint && chestTip != null) DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(chestTip) }, Color.white, inv.Mouse != null, false);
            else if (ground != null)
                DrawLines(m, new System.Collections.Generic.List<TipLine> { new TipLine(UiStrings.Name(ground.Stack) + (ground.Stack.Stack > 1 ? " (" + ground.Stack.Stack + ")" : "")) }, UiStrings.RareColor(ground.Stack.Def?.ShownRare ?? 0), inv.Mouse != null, false);
            else if (!paused && !ModalOpen && !TerraInput.UiCapturesMouse && cam?.room == _player.room && cam != null && InfoDisplays.Shows(_player, InfoDisplays.Affinity)
                && AffinityReadout.Lines(_player, TerraInput.MouseRoom(cam)) is System.Collections.Generic.List<TipLine> affinity) DrawLines(m, affinity, Color.white, inv.Mouse != null, false);
            else HideTooltip();

            DrawSettingsButton(!paused && SettingsShown);
            DrawSign();
            if (menu) _menu.Draw(m);
            else _menu.Hide();
            InventorySlots.Alt alt = inv.Open && !paused && hover >= 0 ? InventorySlots.AltAction(inv, hover) : InventorySlots.Alt.None;
            _cursor.Draw(m, !gamePaused || menu, Items.SmartCursor.On && !menu, menu ? -1 : (int)alt);
        }

        private string ButtonTip(string sortTip, string stackTip, string infoTip, string styleTip, string mapTip) =>
            sortTip ?? stackTip ?? _craft.Tip ?? (BestiaryView.ButtonHovered ? TerraLang.Get("GameUI.Bestiary") : null)
            ?? (EmotesView.ButtonHovered ? TerraLang.Get("GameUI.Emote") : null) ?? infoTip ?? styleTip ?? mapTip;

        private void StepFrame()
        {
            _cursor.Step();
            StepPulses();
            ItemSorting.StepGlow();
            CoinAnim.Step();
            UiFrames++;
            _settingsScale = _settingsHover ? Mathf.Min(0.96f, _settingsScale + 0.02f) : Mathf.Max(0.8f, _settingsScale - 0.02f);
            _mouseText += _mouseTextDir;
            if (_mouseText >= 255) _mouseTextDir = -1;
            if (_mouseText <= 190) _mouseTextDir = 1;
            for (int i = 0; i < 10; i++)
            {
                if (i == Inv.Selected && !ItemUser.For(_player).SelectOverridden) { if (_hotbarScale[i] < 1f) _hotbarScale[i] = Mathf.Min(1f, _hotbarScale[i] + 0.05f); }
                else if (_hotbarScale[i] > 0.75f) _hotbarScale[i] = Mathf.Max(0.75f, _hotbarScale[i] - 0.05f);
            }
        }

        private void FindPipes(float timeStacker)
        {
            Ui.Pipes.Clear();
            Room room = _player.room;
            RoomCamera cam = room?.game.cameras[0];
            if (cam == null || cam.room != room) return;
            foreach (PipeInteract.Zone z in PipeInteract.For(room))
            {
                if (PipeInteract.Sealed(room, z)) continue;
                Rect box = PipeInteract.Box(room, z);
                Vector2 lo = TerraScale.RoomToScreen(cam, box.min), hi = TerraScale.RoomToScreen(cam, box.max);
                Ui.Pipes.Add(Rect.MinMaxRect(lo.x, Ui.H - hi.y, hi.x, Ui.H - lo.y));
            }
        }

        private Vector2? HeadTop(float timeStacker)
        {
            RoomCamera cam = _player.room?.game.cameras[0];
            if (cam == null || _player.room != cam.room || _player.inShortcut) return null;
            TerraPlayerState st = TerraPlayerState.For(_player);
            Vector2 feet = Vector2.Lerp(st.LastFeet, st.Feet, timeStacker);
            Vector2 f = TerraScale.RoomToScreen(cam, feet + new Vector2(0f, st.BodyH));
            return new Vector2(f.x, Ui.H - f.y);
        }

        private bool _defenseHover, _echoHover;
        private int _defenseRow;

        public override void ClearSprites()
        {
            Items.Signs.Close(false);
            TextInput.Release();
            CraftingWindow.Close(true);
            CraftingPanel.BigList = false;
            CraftingPanel.ClassicFilter = null;
            TerraInput.UiCapturesMouse = false;
            if (Current == this) Current = null;
            Cursor.visible = !hud.rainWorld.options.fullScreen;
            _root.RemoveFromContainer();
        }
    }
}
