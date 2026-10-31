using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    /// <summary>泰拉屏幕坐标（左上原点、y 向下）；输入每 tick 处理一次，绘制每帧。</summary>
    internal sealed partial class NpcHud : HUD.HudPart
    {
        private const float ShopScale = 0.755f, InvScale = 0.85f;
        private const int ChatLines = 10, MaxButtons = 8, HeadSlots = 14, Banners = 14, CellPool = 760;

        private readonly Player _player;
        private readonly FContainer _root, _back, _icons, _text;
        private readonly FContainer _world = new FContainer(), _overlay = new FContainer(), _mouse = new FContainer();
        private readonly PanelView _chatPanel;
        private readonly TextView[] _chat = new TextView[ChatLines];
        private readonly TextView[] _buttons = new TextView[MaxButtons];
        private readonly FSprite[] _coinIcons = new FSprite[4];
        private readonly TextView[] _coinCounts = new TextView[4];
        private readonly TextView _shopLabel, _guideText1, _guideText2, _reforgeText;
        private readonly SlotView[] _shopSlots = new SlotView[NpcShop.Slots];
        private readonly SlotView _guideSlot, _reforgeSlot;
        private readonly FSprite _reforgeButton, _housingIcon, _housingHover, _carried, _flag, _portraitBack, _portrait, _bubble;
        private TownNpc _portraitFor;
        private bool _itemTip;
        private int _portraitTicks;
        private readonly FSprite[] _headBack = new FSprite[HeadSlots], _head = new FSprite[HeadSlots];
        private readonly FSprite[] _banner = new FSprite[Banners], _bannerHead = new FSprite[Banners];
        private readonly FSprite[] _cells = new FSprite[CellPool];

        private int _lastTicks = -1, _mouseText = 255, _mouseTextDir = -1, _hoverButton = -1;
        private bool _capture;
        private float _frameAcc;
        private string _wrappedFor;
        private readonly List<string> _wrapped = new List<string>();

        private static NpcHud _current;

        internal NpcHud(HUD.HUD hud, Player player) : base(hud)
        {
            _player = player;
            _current = this;
            _root = new FContainer();
            _back = Layer(); _icons = Layer(); _text = Layer();
            for (int i = 0; i < CellPool; i++) _cells[i] = Hidden(_world);
            for (int i = 0; i < Banners; i++) { _banner[i] = Hidden(_world); _bannerHead[i] = Hidden(_world); }
            _flag = Hidden(_world);
            _bubble = Hidden(_world);
            _chatPanel = new PanelView(_back);
            _portraitBack = Hidden(_icons);
            _portrait = Hidden(_icons);
            for (int i = 0; i < ChatLines; i++) _chat[i] = new TextView(_text, TerraFontId.MouseText);
            for (int i = 0; i < MaxButtons; i++) _buttons[i] = new TextView(_text, TerraFontId.MouseText);
            for (int i = 0; i < 4; i++) { _coinIcons[i] = Hidden(_icons); _coinCounts[i] = new TextView(_text, TerraFontId.ItemStack); }
            _shopLabel = new TextView(_text, TerraFontId.MouseText);
            _guideText1 = new TextView(_text, TerraFontId.MouseText);
            _guideText2 = new TextView(_text, TerraFontId.MouseText);
            _reforgeText = new TextView(_text, TerraFontId.MouseText);
            for (int i = 0; i < NpcShop.Slots; i++) _shopSlots[i] = new SlotView(_back, _icons, _text);
            _guideSlot = new SlotView(_back, _icons, _text);
            _reforgeSlot = new SlotView(_back, _icons, _text);
            _reforgeButton = Hidden(_icons);
            for (int i = 0; i < HeadSlots; i++) { _headBack[i] = Hidden(_back); _head[i] = Hidden(_icons); }
            _housingHover = Hidden(_back);
            _housingIcon = Hidden(_icons);
            _carried = Hidden(_mouse);
            TerraHud.ShopOpen = () => NpcUi.ShopOpen;
            TerraHud.SlotFrame += ShopFrame;
            TerraHud.Captures.Add(Capturing);
        }

        private FContainer Layer()
        {
            var c = new FContainer();
            _root.AddChild(c);
            return c;
        }

        private static FSprite Hidden(FContainer c)
        {
            FSprite s = Ui.Sprite(c);
            s.isVisible = false;
            return s;
        }

        private PlayerInventory Inv => PlayerInventory.For(_player);
        private bool Capturing() => _capture;
        private bool Paused => _player.room?.game.GamePaused ?? true;

        private static Vector2 MouseT()
        {
            Vector2 f = TerraInput.MouseScreen;
            return new Vector2(f.x, Ui.H - f.y);
        }


        public override void Update()
        {
            if (Paused || TerraInput.Ticks == _lastTicks || _player.room == null) return;
            _lastTicks = TerraInput.Ticks;
            PlayerInventory inv = Inv;
            if (_player.dead) { NpcUi.Close(_player, false); NpcUi.MouseNpc = null; NpcUi.Hovered = null; return; }

            TownNpc talk = NpcUi.Talk;
            if (talk != null)
            {
                bool lost = !NpcUi.InReach(talk, _player) || (NpcUi.Mode != TalkMode.Chat && !inv.Open) || (NpcUi.Mode == TalkMode.Chat && inv.Open);
                if (lost) NpcUi.Close(_player, true);
                else { talk.Talking = true; talk.TalkX = NpcUi.PlayerBox(_player).center.x; }
            }
            if (NpcUi.Host != null && (!NpcUi.Host.InReach(_player) || inv.Open)) NpcUi.Close(_player, true);
            if (NpcUi.StandaloneShop != null && (!inv.Open || _player.room != NpcUi.StandaloneRoom)) NpcUi.Close(_player, true);
            if (!inv.Open) { NpcUi.HousingPage = false; NpcUi.MouseNpc = null; }

            Vector2 m = MouseT();
            TownNpc under = inv.Open ? null : NpcUnderMouse();
            NpcUi.Hovered = under != null && NpcUi.InReach(under, _player) ? under : null;
            bool left = TerraInput.Pressed(TerraAction.UseItem), right = TerraInput.Pressed(TerraAction.Interact);
            bool over = OverUi(m);
            _capture = over || NpcUi.MouseNpc != null;
            TerraInput.UiCapturesMouse |= _capture;
            if (TerraInput.UiCapturesMouse && !over && NpcUi.MouseNpc == null) return;

            if (NpcUi.Chatting)
            {
                Wrap(NpcUi.ChatText);
                List<string> ids = NpcUi.ChatButtons();
                List<Rect> rects = ButtonRects(ids, ChatRect((ids.Count + 3) / 4), out _);
                for (int i = 0; i < rects.Count; i++)
                    if (left && rects[i].Contains(m))
                    {
                        NpcUi.Press(ids[i], _player);
                        // 点完按钮：这一下不再落到随之打开的物品栏
                        TerraInput.Consume(TerraAction.UseItem);
                        return;
                    }
            }
            if (NpcUi.Talk != null && NpcUi.Mode == TalkMode.Craft && left && Ui.In(m, 73f, 331f + AdjY, 52f * InvScale, 52f * InvScale)) SwapSlot(ref NpcUi.GuideItem, inv, true);
            if (NpcUi.Talk != null && NpcUi.Mode == TalkMode.Reforge)
            {
                if (left && Ui.In(m, 50f, 270f, 52f * InvScale, 52f * InvScale)) SwapSlot(ref NpcUi.ReforgeItem, inv, false);
                else if (left && NpcUi.ReforgeItem != null && ReforgeButtonRect.Contains(m)) NpcUi.DoReforge(_player);
            }
            if (inv.Open) HousingInput(m, left, right);
            else if (right && !over && NpcUi.MouseNpc == null && !PlayerSys.PlayerStats.Of(_player).CCed)
            {
                TownNpc n = NpcUnderMouse();
                if (n != null && NpcUi.InReach(n, _player) && n != NpcUi.Talk) NpcUi.Open(n, _player);
                else if (n == null && NpcUi.Host == null && Cam != null)
                    foreach (System.Func<Player, Vector2, NpcUi.ChatHost> at in NpcUi.HostAt)
                        if (at(_player, TerraInput.MouseRoom(Cam)) is NpcUi.ChatHost h) { NpcUi.OpenHost(h, _player); break; }
            }
        }

        private bool OverUi(Vector2 m)
        {
            if (NpcUi.Chatting)
            {
                Wrap(NpcUi.ChatText);
                int lines = (NpcUi.ChatButtons().Count + 3) / 4;
                if (ChatRect(lines).Contains(m)) return true;
            }
            if (!Inv.Open) return false;
            if (NpcUi.ShopOpen && m.x > 73f && m.x < 73f + 560f * ShopScale && m.y > 258f && m.y < 258f + 224f * ShopScale) return true;
            if (NpcUi.Mode == TalkMode.Craft && NpcUi.Talk != null && Ui.In(m, 73f, 331f + AdjY, 52f * InvScale, 52f * InvScale + 60f)) return true;
            if (NpcUi.Mode == TalkMode.Reforge && NpcUi.Talk != null && (Ui.In(m, 50f, 270f, 52f * InvScale, 52f * InvScale) || ReforgeButtonRect.Contains(m))) return true;
            Vector2 hp = HousingIconPos;
            if (Ui.In(m, hp.x, hp.y, 40f, 40f)) return true;
            if (NpcUi.HousingPage)
                for (int k = HeadList().Count - 1; k >= 0; k--)
                {
                    HeadSlotPos(k, out float x, out float y);
                    if (Ui.In(m, x, y, 56f * InvScale, 56f * InvScale)) return true;
                }
            return false;
        }

        private int ShopHover(Vector2 m)
        {
            for (int k = 0; k < NpcShop.Slots; k++)
            {
                ShopSlotPos(k, out float x, out float y);
                if (Ui.In(m, x, y, 52f * ShopScale, 52f * ShopScale)) return k;
            }
            return -1;
        }

        private void ShopFrame(Vector2 m, bool first)
        {
            PlayerInventory inv = Inv;
            NpcShop shop = NpcUi.Shop;
            if (Paused || !NpcUi.ShopOpen || shop == null || !inv.Open) return;
            int hover = ShopHover(m);
            if (hover < 0) return;
            bool lc = first && TerraInput.Pressed(TerraAction.UseItem);
            bool left = TerraInput.IsHeld(TerraAction.UseItem) || lc, right = TerraInput.IsHeld(TerraAction.Interact) || (first && TerraInput.Pressed(TerraAction.Interact));
            ItemStack item = shop.Items[hover], mouse = inv.Mouse;
            int act = -1;
            if (item != null && (mouse == null || (mouse.Type == item.Type && mouse.Stack < PlayerInventory.MaxStack(mouse)))) act = 3;
            else if (item == null && mouse != null && !PlayerInventory.IsCoin(mouse.Type)) act = 4;
            if (act == 4 && lc)
            {
                if (shop.Sell(inv, mouse))
                {
                    inv.Mouse = null;
                    TerraSound.PlayUi((mouse.Def?.Value ?? 0) > 0 ? TerraSoundID.Coins : TerraSoundID.Grab);
                }
                StackSplit.Lock();
                return;
            }
            if (!((act == 3 && left) || right) || !StackSplit.Ready || item == null) return;
            int count = StackSplit.SuperFast + 1;
            if (TerraInput.HeldRaw(TerraAction.QuickMove)) count *= shop.BuyBack[hover] ? Mathf.Min(NpcShop.BulkBuy, item.Stack) : NpcShop.BulkBuy;
            bool paid = (item.Def?.Value ?? 0) > 0;
            int n = shop.Buy(hover, inv, count);
            for (int i = 0; i < n; i++) StackSplit.Refresh();
            if (n > 0) TerraSound.PlayUi(paid ? TerraSoundID.Coins : TerraSoundID.Grab);
        }

        private void SwapSlot(ref ItemStack slot, PlayerInventory inv, bool guide)
        {
            ItemStack m = inv.Mouse;
            if (slot != null && TerraInput.HeldRaw(TerraAction.QuickMove))
            {
                int left = inv.Add(slot);
                if (left == slot.Stack) return;
                TerraSound.PlayUi(InventorySlots.GetItemSound(slot));
                slot.Stack = left;
                if (left <= 0) slot = null;
                TerraSound.PlayUi(TerraSoundID.MenuTick);
                return;
            }
            if (m != null && (guide ? !(m.Base?.Material ?? false) : !Prefixes.CanHave(m.Base))) return;
            if (m == null && slot == null) return;
            inv.Mouse = slot;
            slot = m;
            if (slot != null) slot.Favorited = false;
            TerraSound.PlayUi(TerraSoundID.Grab);
        }

        private void HousingInput(Vector2 m, bool left, bool right)
        {
            Vector2 hp = HousingIconPos;
            if (left && Ui.In(m, hp.x, hp.y, 40f, 40f) && Inv.Mouse == null)
            {
                NpcUi.HousingPage = !NpcUi.HousingPage;
                if (NpcUi.HousingPage) UI.TerraHud.MiscPage = false;
                NpcUi.MouseNpc = null;
                TerraSound.PlayUi(TerraSoundID.MenuOpen);
                return;
            }
            if (!NpcUi.HousingPage) return;
            List<Resident> heads = HeadList();
            for (int k = 0; k < heads.Count; k++)
            {
                HeadSlotPos(k, out float x, out float y);
                if (!Ui.In(m, x, y, 52f * InvScale, 52f * InvScale)) continue;
                if (left && Inv.Mouse == null)
                {
                    NpcUi.MouseNpc = heads[k] == null ? "?" : heads[k].Id;
                    TerraSound.PlayUi(TerraSoundID.MenuTick);
                }
                return;
            }
            if (OverUi(m)) return;
            Vector2 w = MouseWorld();
            if (NpcUi.MouseNpc != null)
            {
                if (right) { NpcUi.MouseNpc = null; TerraSound.PlayUi(TerraSoundID.MenuTick); return; }
                if (!left) return;
                int i = Mathf.FloorToInt(w.x / 16f), j = Mathf.FloorToInt(w.y / 16f);
                if (NpcUi.MouseNpc == "?") NpcUi.QueryAt(_player, i, j);
                else if (NpcUi.AssignAt(_player, NpcUi.MouseNpc, i, j)) NpcUi.MouseNpc = null;
                return;
            }
            if (right)
                foreach (BannerAt b in BannersHere())
                    if (b.Frame.Contains(w)) { NpcUi.KickOut(NpcWorld.For(_player.room.game), b.R); TerraSound.PlayUi(TerraSoundID.MenuTick); return; }
        }


        public override void Draw(float timeStacker)
        {
            Vector2 screen = hud.rainWorld.options.ScreenSize;
            Ui.W = screen.x;
            Ui.H = screen.y;
            TerraHud.Attach(_world, h => h.World);
            TerraHud.Attach(_root, h => h.Under);
            TerraHud.Attach(_overlay, h => h.Overlay);
            TerraHud.Attach(_mouse, h => h.Mouse);
            for (_frameAcc += Mathf.Min(Time.deltaTime, 0.1f) * 60f; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                _mouseText += _mouseTextDir;
                _portraitTicks++;
                if (_mouseText >= 255) _mouseTextDir = -1;
                if (_mouseText <= 190) _mouseTextDir = 1;
            }
            bool paused = Paused, show = !paused && _player.room != null && Cam?.room == _player.room;
            PlayerInventory inv = Inv;
            Vector2 m = MouseT();
            List<TipLine> tip = null;
            _itemTip = false;
            Color tipColor = Color.white;
            _capture = show && (OverUi(m) || NpcUi.MouseNpc != null);
            TerraInput.UiCapturesMouse |= _capture;
            TerraHud.EquipHidden = show && inv.Open && NpcUi.HousingPage;
            TerraHud.CraftHidden = show && inv.Open && NpcUi.Talk != null && NpcUi.Mode == TalkMode.Reforge;

            DrawChatBubble(show && !_player.dead && !TerraInput.UiCapturesMouse);
            DrawChat(show, m);
            DrawShop(show && NpcUi.ShopOpen && inv.Open, m, ref tip, ref tipColor);
            DrawGuide(show && NpcUi.Talk != null && NpcUi.Mode == TalkMode.Craft && inv.Open, m, ref tip, ref tipColor);
            DrawReforge(show && NpcUi.Talk != null && NpcUi.Mode == TalkMode.Reforge && inv.Open, m, ref tip, ref tipColor);
            DrawHousing(show && inv.Open, m, timeStacker, ref tip);
            DrawQuery(show, timeStacker);
            if (show && tip == null && !TerraInput.UiCapturesMouse)
            {
                TownNpc n = NpcUnderMouse();
                if (n != null) tip = new List<TipLine> { new TipLine(n.R.GivenOrTypeName + ": " + n.Life + "/" + n.LifeMax) };
            }
            TerraHud.ExternalTip = tip;
            TerraHud.ExternalTipItem = _itemTip;
            TerraHud.ExternalTipColor = tipColor;
        }

        private Color TextColor => Ui.Pm(_mouseText, _mouseText, _mouseText, _mouseText);

        private void DrawChatBubble(bool show)
        {
            TownNpc n = show ? NpcUi.Hovered : null;
            if (n == null) { _bubble.isVisible = false; return; }
            const string tex = "Images/Chat";
            Vector2 size = Textures.Size(tex);
            float off = (TownNpc.W / 2 + 8) * (n.Dir == -1 ? 1f : -1f), s = TerraScale.Px * TerraScale.Zoom(Cam);
            Vector2 tl = WorldToScreen(new Vector2(n.Pos.x + TownNpc.W / 2f - size.x / 2f - off, n.Pos.y - size.y));
            Ui.Put(_bubble, tex, tl.x, tl.y, s, Ui.Pm(_mouseText, _mouseText, _mouseText, _mouseText));
            if (n.Dir == -1)
            {
                _bubble.scaleX = -_bubble.scaleX;
                _bubble.x += size.x * s;
            }
        }

        private void DrawPortrait(Rect panel)
        {
            string tex = NpcUi.Talk?.R.Def?.Portrait;
            if (tex == null || Textures.Load(tex) == null) { _portraitBack.isVisible = _portrait.isVisible = false; return; }
            if (NpcUi.Talk != _portraitFor) { _portraitFor = NpcUi.Talk; _portraitTicks = 0; }
            float t = Mathf.Clamp01(_portraitTicks / 80f);
            Vector2 c = new Vector2(panel.x - 62f, panel.y + 62f - (_portraitTicks < 120 ? 56f * 0.25f * (1f - EaseOutBounce(t)) : 0f));
            const string window = "Images/TownNPCs/Portraits/Portrait_Window";
            Vector2 ws = Textures.Size(window), ps = Textures.Size(tex);
            Ui.Put(_portraitBack, window, c.x - ws.x / 2f, c.y - ws.y / 2f, 1f, Ui.Pm(200f, 200f, 200f, 200f));
            Ui.Put(_portrait, tex, c.x - ps.x / 2f, c.y - ps.y / 2f, 1f, Color.white);
        }

        private static float EaseOutBounce(float t)
        {
            const float n = 7.5625f, d = 2.75f;
            if (t < 1f / d) return n * t * t;
            if (t < 2f / d) return n * (t -= 1.5f / d) * t + 0.75f;
            if (t < 2.5f / d) return n * (t -= 2.25f / d) * t + 0.9375f;
            return n * (t -= 2.625f / d) * t + 0.984375f;
        }

        private void DrawChat(bool show, Vector2 m)
        {
            bool on = show && NpcUi.Chatting;
            if (!on)
            {
                _chatPanel.Hide();
                foreach (TextView t in _chat) t.Hide();
                foreach (TextView t in _buttons) t.Hide();
                DrawCost(0, 0f, 0f);
                _portraitBack.isVisible = _portrait.isVisible = false;
                _portraitFor = null;
                _hoverButton = -1;
                return;
            }
            Wrap(NpcUi.ChatText);
            List<string> ids = NpcUi.ChatButtons();
            int bl = (ids.Count + 3) / 4;
            Rect panel = ChatRect(bl);
            _chatPanel.Draw(panel.x, panel.y, panel.width, panel.height, PanelView.DefaultColor);
            DrawPortrait(panel);
            int c = (_mouseText * 2 + 255) / 3;
            Color textColor = Ui.Pm(c, c, c, c);
            int lines = NpcUi.ChatText.Length == 0 ? 0 : _wrapped.Count;
            for (int i = 0; i < ChatLines; i++)
            {
                if (i < lines) _chat[i].Show(_wrapped[i], panel.x + 20f, panel.y + 20f + i * 30f, 1f, textColor);
                else _chat[i].Hide();
            }
            List<Rect> rects = ButtonRects(ids, panel, out float coinX);
            int hover = -1;
            byte b = (byte)_mouseText;
            Color bc = new Color32(b, (byte)(b / 1.1f), (byte)(b / 2), 255);
            for (int i = 0; i < MaxButtons; i++)
            {
                if (i >= ids.Count) { _buttons[i].Hide(); continue; }
                bool h = rects[i].Contains(m);
                if (h) hover = i;
                string text = NpcUi.ButtonText(ids[i]);
                float s = (h ? 1.2f : 0.9f) * ButtonFit(text);
                Vector2 size = _buttons[i].Measure(text, s);
                float x = rects[i].x - (h ? (1.2f - 0.9f) * rects[i].width * 0.5f : 0f);
                Color tc = bc;
                if (ids[i] == "heal" && NpcUi.HealCost(_player) > 0) { tc = Coins.Color(NpcUi.HealCost(_player)); tc.a = _mouseText / 255f; }
                _buttons[i].Show(text, x, rects[i].center.y - size.y * 0.5f, s, tc);
            }
            if (hover != _hoverButton) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _hoverButton = hover;
            int cost = ids.Contains("heal") ? NpcUi.HealCost(_player) : 0;
            DrawCost(cost > 0 && coinX > 0f ? cost : 0, coinX, cost > 0 && coinX > 0f ? rects[ids.IndexOf("heal")].y + 6f : 0f);
        }

        private void DrawCost(long cost, float x, float y)
        {
            for (int i = 0; i < 4; i++)
            {
                if (cost <= 0) { _coinIcons[i].isVisible = false; _coinCounts[i].Hide(); continue; }
                int type = 74 - i;
                long n = System.Math.Min(999, type == 74 ? cost / Coins.Value(type) : cost / Coins.Value(type) % 100);
                string tex = "Images/Coin_" + (type - 71);
                Vector2 full = Textures.Size(tex);
                float fh = full.y / 8f, cx = x + 24f * i;
                Ui.Stretch(_coinIcons[i], Textures.Part(tex, 0, 0, (int)full.x, (int)fh), cx - full.x / 2f, y - fh / 2f, full.x, fh, Color.white);
                _coinCounts[i].Show(n.ToString(), cx - 11f, y, 0.75f, Color.white);
            }
        }

        public override void ClearSprites()
        {
            TerraHud.EquipHidden = TerraHud.CraftHidden = false;
            TerraHud.ExternalTip = null;
            NpcUi.Hovered = null;
            TerraHud.SlotFrame -= ShopFrame;
            TerraHud.Captures.Remove(Capturing);
            if (_current == this) _current = null;
            _world.RemoveFromContainer();
            _root.RemoveFromContainer();
            _overlay.RemoveFromContainer();
            _mouse.RemoveFromContainer();
        }
    }
}
