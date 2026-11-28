using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed partial class NpcHud
    {
        private void DrawShop(bool on, Vector2 m, ref List<TipLine> tip, ref Color tipColor)
        {
            if (!on || NpcUi.Shop == null)
            {
                _shopLabel.Hide();
                _moodText.Hide();
                _moodIcon.isVisible = false;
                foreach (SlotView s in _shopSlots) s.Hide();
                _shopSavings.Hide();
                return;
            }
            _shopLabel.Show(TerraLang.Interface(28), 504f, 258f, 1f, TextColor);
            _shopSavings.Draw(Inv, 504f, 258f, false, TextColor);
            float adj = NpcUi.Mood.Adjust;
            const string mood = "Images/UI/NPCHappiness";
            Vector2 ms = Textures.Size(mood);
            int fw = (int)ms.x / 4, frame = adj <= 0.82f ? 0 : adj <= 1f ? 1 : adj <= 1.1f ? 2 : 3;
            FAtlasElement e = Futile.atlasManager.GetElementWithName(Textures.Element(mood, new RectInt(frame * fw, 0, fw, (int)ms.y)));
            Ui.Stretch(_moodIcon, e, 504f + 12f - fw / 2f, 258f + 108f - ms.y / 2f, fw, ms.y, Color.white);
            _moodText.Show(adj.ToString("P0"), 504f + 26f, 258f + 98f, 1f, TextColor);
            Color back = Ui.Pm(220f, 220f, 220f, 220f);
            for (int k = 0; k < NpcShop.Slots; k++)
            {
                ShopSlotPos(k, out float x, out float y);
                ItemStack item = NpcUi.Shop.Items[k];
                _shopSlots[k].Draw(x, y, ShopScale, "Images/Inventory_Back6", back, item, 1f);
                if (item == null || !Ui.In(m, x, y, 52f * ShopScale, 52f * ShopScale)) continue;
                int n = NpcUi.Shop.BuyBack[k] ? 1 : item.Stack;
                if (TerraInput.HeldRaw(TerraAction.QuickMove)) n *= NpcUi.Shop.BuyBack[k] ? Mathf.Min(NpcShop.BulkBuy, item.Stack) : NpcShop.BulkBuy;
                _itemTip = true;
                tip = ItemTooltip.Lines(item, UiStrings.Name(item) + (n > 1 ? " (" + n + ")" : ""), _player, false, false);
                long price = NpcUi.Shop.PriceOf(k) * n;
                if (price > 0) tip.Add(new TipLine(TerraLang.Get("LegacyTooltip.50") + " " + Coins.Text(price), Coins.Color(price)));
                else tip.Add(new TipLine(TerraLang.Get("LegacyTooltip.51"), new Color32(120, 120, 120, 255)));
                tipColor = UiStrings.RareColor(item.Def?.ShownRare ?? 0);
            }
        }

        private void DrawGuide(bool on)
        {
            if (!on)
            {
                _guideSlot.Hide();
                _guideText1.Hide();
                _guideText2.Hide();
                return;
            }
            Vector2 at = CraftingWindow.Visible ? CraftingWindow.GuideSlotAt : new Vector2(73f, 331f + Ui.AdjY);
            float x0 = at.x, y0 = at.y;
            ItemStack g = NpcUi.GuideItem;
            _guideSlot.Draw(x0, y0, InvScale, "Images/Inventory_Back4", Ui.Pm(220f, 220f, 220f, 220f), g, 1f);
            if (CraftingWindow.Visible) { _guideText1.Hide(); _guideText2.Hide(); return; }
            if (g == null)
            {
                _guideText1.Show(TerraLang.Interface(24), x0 + 50f, y0 + 12f, 1f, TextColor);
                _guideText2.Hide();
                return;
            }
            Recipe focus = TerraHud.Current?.CraftFocus;
            _guideText1.Show(TerraLang.Interface(21) + " " + UiStrings.Name(g), x0 + 50f, y0 - 2f, 1f, TextColor);
            _guideText2.Show(TerraLang.Interface(22) + " " + (focus == null ? TerraLang.Interface(23) : Requirements(focus)), x0 + 50f, y0 + 24f, 1f, TextColor);
        }

        // 没有地图图例名，合成站名取放出该物块的物品名
        internal static string TileName(int tile)
        {
            int item = ItemDef.ItemForTile(tile);
            return item > 0 ? UiStrings.Name(new ItemStack(item)) : "#" + tile;
        }

        internal static string Requirements(Recipe r)
        {
            var l = new List<string>();
            if (r.Tile >= 0) l.Add(TileName(r.Tile));
            if (r.NeedWater) l.Add(TerraLang.Interface(53));
            if (r.NeedHoney) l.Add(TerraLang.Interface(58));
            if (r.NeedLava) l.Add(TerraLang.Interface(56));
            if (r.NeedSnow) l.Add(TerraLang.Interface(123));
            if (r.NeedGraveyard) l.Add(TerraLang.Interface(124));
            if (r.NeedTorchGod) l.Add(TerraLang.Interface(125));
            return l.Count == 0 ? TerraLang.Interface(23) : string.Join(", ", l.ToArray());
        }

        private bool _reforgeHover, _housingIconHover;

        private void DrawReforge(bool on, Vector2 m, ref List<TipLine> tip)
        {
            if (!on || NpcUi.ReforgeItem == null) _reforgeHover = false;
            if (!on)
            {
                _reforgeSlot.Hide();
                _reforgeText.Hide();
                _reforgeButton.isVisible = false;
                _reforgeSavings.Hide();
                return;
            }
            _reforgeSlot.Draw(50f, 270f, InvScale, "Images/Inventory_Back4", Ui.Pm(220f, 220f, 220f, 220f), NpcUi.ReforgeItem, 1f);
            if (NpcUi.ReforgeItem == null)
            {
                _reforgeText.Show(TerraLang.Interface(20), 100f, 270f, 1f, TextColor);
                _reforgeButton.isVisible = false;
                _reforgeSavings.Hide();
                return;
            }
            _reforgeSavings.Draw(Inv, 180f, 258f, true, TextColor);
            int cost = NpcUi.ReforgeCost(_player);
            _reforgeText.Show(TerraLang.Interface(46) + ": " + Coins.Text(cost), 100f, 270f, 1f, TextColor);
            bool h = ReforgeButtonRect.Contains(m);
            if (h && !_reforgeHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _reforgeHover = h;
            string tex = h ? "Images/UI/Reforge_1" : "Images/UI/Reforge_0";
            Vector2 size = Textures.Size(tex);
            Ui.Put(_reforgeButton, tex, 120f - size.x / 2f, 310f - size.y / 2f, 1f, Color.white);
            if (h) tip = new List<TipLine> { new TipLine(TerraLang.Interface(19)) };
        }

        private static string HeadTex(Resident r) => "Images/NPC_Head_" + (r == null ? 0 : r.Def?.Head ?? 0);

        private void DrawHousing(bool on, Vector2 m, float timeStacker, ref List<TipLine> tip)
        {
            if (!on)
            {
                _housingIcon.isVisible = _housingHover.isVisible = _carried.isVisible = _housingIconHover = false;
                for (int i = 0; i < HeadSlots; i++) _headBack[i].isVisible = _head[i].isVisible = false;
                for (int i = 0; i < Banners; i++) _banner[i].isVisible = _bannerHead[i].isVisible = false;
                return;
            }
            Vector2 hp = HousingIconPos;
            bool hover = Ui.In(m, hp.x, hp.y, 40f, 40f) && Inv.Mouse == null;
            if (hover && !_housingIconHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _housingIconHover = hover;
            Ui.Put(_housingIcon, NpcUi.HousingPage ? "Images/UI/DisplaySlots_5" : "Images/UI/DisplaySlots_4", hp.x, hp.y, 0.9f, Color.white);
            if (hover)
            {
                Ui.Put(_housingHover, "Images/UI/DisplaySlots_7", hp.x - 2f * 0.9f, hp.y - 2f * 0.9f, 0.9f, new Color(1f, 231f / 255f, 69f / 255f));
                tip = new List<TipLine> { new TipLine(TerraLang.Interface(80)) };
            }
            else _housingHover.isVisible = false;

            List<Resident> heads = NpcUi.HousingShown ? HeadList() : new List<Resident>();
            for (int k = 0; k < HeadSlots; k++)
            {
                if (k >= heads.Count) { _headBack[k].isVisible = _head[k].isVisible = false; continue; }
                HeadSlotPos(k, out float x, out float y);
                Ui.Put(_headBack[k], "Images/Inventory_Back11", x, y, InvScale, Ui.Pm(220f, 220f, 220f, 220f));
                string tex = HeadTex(heads[k]);
                Vector2 size = Textures.Size(tex);
                float s = Mathf.Min(1f, 36f / Mathf.Max(size.x, size.y));
                Ui.Put(_head[k], tex, x + 26f * InvScale - size.x * s / 2f, y + 26f * InvScale - size.y * s / 2f, s, Color.white);
                if (Ui.In(m, x, y, 52f * InvScale, 52f * InvScale)) tip = new List<TipLine> { new TipLine(heads[k] == null ? TerraLang.Interface(8) : heads[k].FullName) };
            }

            if (NpcUi.MouseNpc != null)
            {
                Resident r = NpcUi.MouseNpc == "?" ? null : NpcWorld.For(_player.room.game)?.Get(NpcUi.MouseNpc);
                string tex = HeadTex(r);
                Vector2 size = Textures.Size(tex);
                float s = TerraHud.Current?.CursorScale ?? 1f;
                Ui.Put(_carried, tex, m.x + 26f * s - size.x * s / 2f, m.y + 26f * s - size.y * s / 2f, s, Color.white);
            }
            else _carried.isVisible = false;

            List<BannerAt> banners = NpcUi.HousingShown ? BannersHere() : new List<BannerAt>();
            Vector2 bsize = Textures.Size("Images/UI/House_Banner");
            int fw = (int)bsize.x / 2, fh = (int)bsize.y / 2;
            Vector2 mw = MouseWorld();
            for (int i = 0; i < Banners; i++)
            {
                if (i >= banners.Count) { _banner[i].isVisible = _bannerHead[i].isVisible = false; continue; }
                BannerAt b = banners[i];
                Vector2 c = WorldToScreen(b.Center, timeStacker);
                float s = TerraScale.Px * TerraScale.Zoom(Cam);
                Ui.Stretch(_banner[i], Textures.Part("Images/UI/House_Banner", 0, 0, fw, fh), c.x - fw * s / 2f, c.y - fh * s / 2f, fw * s, fh * s, Color.white);
                string tex = HeadTex(b.R);
                Vector2 size = Textures.Size(tex);
                float hs = Mathf.Min(1f, 24f / Mathf.Max(size.x, size.y)) * s;
                Vector2 hc = WorldToScreen(b.Center + new Vector2(0f, 2f), timeStacker);
                Ui.Put(_bannerHead[i], tex, hc.x - size.x * hs / 2f, hc.y - size.y * hs / 2f, hs, Color.white);
                if (b.Frame.Contains(mw)) tip = new List<TipLine> { new TipLine(b.R.FullName) };
            }
        }

        private void DrawQuery(bool show, float timeStacker)
        {
            NpcUi.QueryResult q = NpcUi.Query;
            bool on = show && q != null && q.Room == _player.room && Time.unscaledTime - q.Time < 3f;
            int n = 0;
            if (on)
            {
                float a = Mathf.Clamp01(3f - (Time.unscaledTime - q.Time)) * 0.35f;
                Color c = q.Ok ? new Color(0.3f, 1f, 1f, a) : new Color(1f, 0.16f, 0.16f, a);
                float s = TerraTiles.Tile * TerraScale.Px * TerraScale.Zoom(Cam);
                foreach (Vector2Int cell in q.Cells)
                {
                    if (n >= CellPool) break;
                    Vector2 p = WorldToScreen(new Vector2(cell.x * TerraTiles.Tile, cell.y * TerraTiles.Tile), timeStacker);
                    Ui.Stretch(_cells[n++], Futile.atlasManager.GetElementWithName("pixel"), p.x, p.y, s, s, c);
                }
                const string flag = "Images/NPC_Head_0";
                Vector2 size = Textures.Size(flag);
                Vector2 f = WorldToScreen(new Vector2(q.X * TerraTiles.Tile + 8f, q.Y * TerraTiles.Tile + 8f), timeStacker);
                Ui.Put(_flag, flag, f.x - size.x / 2f, f.y - size.y / 2f, 1f, q.Ok ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.5f, 0.5f));
            }
            else _flag.isVisible = false;
            for (; n < CellPool; n++) _cells[n].isVisible = false;
        }
    }
}
