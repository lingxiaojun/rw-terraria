using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Npcs;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 布局与坐标：对话框、按钮、商店格与房屋图标的位置；房间泰拉 px 与屏幕坐标互换，鼠标下的 NPC 与横幅。
    internal sealed partial class NpcHud
    {
        private static int AdjY => Ui.H < 700f ? (int)(Ui.H - 508f) / 2 : (int)(Ui.H - 600f) / 2;

        private void Wrap(string text)
        {
            if (text == _wrappedFor) return;
            _wrappedFor = text;
            _wrapped.Clear();
            foreach (string para in (text ?? "").Split('\n'))
            {
                if (_wrapped.Count >= ChatLines) break;
                string line = "";
                foreach (char ch in para)
                {
                    string next = line + ch;
                    if (line.Length > 0 && _chat[0].Measure(next, 1f).x > 460f)
                    {
                        int sp = line.LastIndexOf(' ');
                        if (ch != ' ' && sp > 0 && line.Length - sp < 16) { _wrapped.Add(line.Substring(0, sp)); line = line.Substring(sp + 1) + ch; }
                        else { _wrapped.Add(line); line = ch == ' ' ? "" : ch.ToString(); }
                    }
                    else line = next;
                    if (_wrapped.Count >= ChatLines - 1) break;
                }
                _wrapped.Add(line);
            }
        }

        private Rect ChatRect(int buttonLines)
        {
            int lines = NpcUi.ChatText.Length == 0 ? 0 : _wrapped.Count;
            float h = 30 + 30 * lines + 30 * buttonLines + Mathf.Max(0, 2 * (buttonLines - 1));
            return new Rect((int)(Ui.W / 2f) - 250, 100, 500, h);
        }

        private float ButtonFit(string text) => Mathf.Min(1f, 260f / _buttons[0].Measure(text, 0.9f).x);

        private List<Rect> ButtonRects(List<string> ids, Rect panel, out float coinX)
        {
            var r = new List<Rect>();
            int lines = (ids.Count + 3) / 4;
            float x0 = panel.x + 30f, y0 = panel.yMax - 22 * lines + Mathf.Max(0, 2 * (lines - 1)) - 4;
            float x = x0;
            coinX = -1f;
            for (int i = 0; i < ids.Count; i++)
            {
                if (i % 4 == 0) x = x0;
                float w = _buttons[0].Measure(NpcUi.ButtonText(ids[i]), 0.9f).x * ButtonFit(NpcUi.ButtonText(ids[i]));
                r.Add(new Rect(x, y0 + i / 4 * 22, w, 22f));
                x += w + 30f;
                if (ids[i] == "heal" && NpcUi.HealCost(_player) > 0) { coinX = x; x += 106f; }
            }
            return r;
        }

        private static void ShopSlotPos(int k, out float x, out float y)
        {
            x = (int)(73f + k % 10 * 56 * ShopScale);
            y = (int)(258f + k / 10 * 56 * ShopScale);
        }

        private static Vector2 HousingIconPos => new Vector2(Ui.W - 128f, Ui.EquipTop - 32f);

        private static void HeadSlotPos(int k, out float x, out float y)
        {
            float col = 0f, shift = 0f;
            for (int i = 0; ; i++)
            {
                y = (int)(Ui.EquipTop + i * 56 * InvScale) + shift;
                if (y > Ui.H - 80f)
                {
                    col -= 48f;
                    shift -= y - Ui.EquipTop;
                    y = (int)(Ui.EquipTop + i * 56 * InvScale) + shift;
                }
                if (i == k) break;
            }
            x = Ui.W - 64f - 28f + col;
        }

        private List<Resident> HeadList()
        {
            var l = new List<Resident> { null };
            NpcWorld w = NpcWorld.For(_player.room?.game);
            if (w == null) return l;
            foreach (NpcDef d in NpcDefs.All)
            {
                Resident r = w.Get(d.Id);
                if (r != null && r.Alive) l.Add(r);
            }
            if (l.Count > HeadSlots) l.RemoveRange(HeadSlots, l.Count - HeadSlots);
            return l;
        }

        private Rect ReforgeButtonRect => new Rect(120f - 15f, 310f - 15f, 30f, 30f);


        private RoomCamera Cam => _player.room?.game.cameras[0];

        private Vector2 WorldToScreen(Vector2 tp, float timeStacker = 1f)
        {
            Vector2 f = TerraScale.RoomToScreen(Cam, TerraScale.ToRoom(tp, FineGrid.For(_player.room).Height * 10f), timeStacker);
            return new Vector2(f.x, Ui.H - f.y);
        }

        private Vector2 MouseWorld()
        {
            return TerraScale.ToTerra(TerraInput.MouseRoom(Cam), FineGrid.For(_player.room).Height * 10f);
        }

        private TownNpc NpcUnderMouse()
        {
            NpcWorld w = NpcWorld.For(_player.room?.game);
            if (w == null) return null;
            Vector2 m = MouseWorld();
            TownNpc best = null;
            foreach (TownNpc n in w.Live.Values)
                if (n.room == _player.room && !n.slatedForDeletetion && n.FrameRect.Contains(m) && (best == null || Mathf.Abs(n.CenterX - m.x) < Mathf.Abs(best.CenterX - m.x))) best = n;
            return best;
        }

        private struct BannerAt
        {
            internal Resident R;
            internal Vector2 Center;
            internal Rect Frame;
        }

        private List<BannerAt> BannersHere()
        {
            var l = new List<BannerAt>();
            NpcWorld w = NpcWorld.For(_player.room?.game);
            if (w == null || _player.room == null) return l;
            FineGrid g = FineGrid.For(_player.room);
            Vector2 size = Textures.Size("Images/UI/House_Banner");
            float fw = size.x / 2f, fh = size.y / 2f;
            foreach (Resident r in w.Residents)
            {
                if (!r.Alive || r.Homeless || r.Room != _player.room.abstractRoom.name) continue;
                int stack = l.FindAll(b => b.R.HomeX == r.HomeX && b.R.HomeY == r.HomeY).Count;
                int row = Housing.BannerRow(g, r.HomeX, r.HomeY, out bool plat);
                var c = new Vector2(r.HomeX * 16f + 8f, row * 16f + (plat ? 10f : 18f) + stack * 26f);
                l.Add(new BannerAt { R = r, Center = c, Frame = new Rect(c.x - fw / 2f, c.y - fh / 2f, fw, fh - 8f) });
            }
            return l;
        }
    }
}
