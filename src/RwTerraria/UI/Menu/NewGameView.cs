using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 新建世界面板：世界名称一行 + 开局设置（每行一组选项按钮），描述框显示悬停项说明。Esc 返回，回车创建，名称为空不能创建。
    internal sealed class NewGameView
    {
        // 泰拉字体的度量高度含行距，按中心摆放时整体下移
        private const float TextDrop = 4f;
        private const float PW = 640f, B = 20f, LabelW = 150f, RowH = 44f, RowGap = 14f;
        private static readonly Color Outer = Ui.Pm(33f * 0.685f, 15f * 0.685f, 91f * 0.685f, 255f * 0.685f);
        private static readonly Color OptBase = Ui.Pm(63f * 0.7f, 65f * 0.7f, 151f * 0.7f, 255f * 0.7f);
        private static readonly Color OptLight = Ui.Pm(197.4f * 0.7f, 198f * 0.7f, 223.8f * 0.7f, 255f * 0.7f);
        private static readonly Color DescColor = Ui.Pm(211f * 0.7f, 211f * 0.7f, 211f * 0.7f, 255f * 0.7f);
        private static readonly Color BigBack = Ui.Pm(63f * 0.8f, 82f * 0.8f, 151f * 0.8f, 255f * 0.8f);
        private static readonly Color BigHover = new Color(73f / 255f, 94f / 255f, 171f / 255f);
        private static readonly Color Favorite = new Color(1f, 231f / 255f, 69f / 255f);

        internal static WorldChoice Choice;

        private sealed class Option
        {
            internal string Id, Label, Desc, Icon;
            internal int[] Items;
            internal Color TextColor;
            internal System.Action Pick;
            internal System.Func<bool> Selected;
        }

        private readonly FContainer _c;
        private readonly FSprite _dim, _backing;
        private readonly PanelView _outer, _inner;
        private readonly SlicedView _desc;
        private readonly UiPool _ui;
        private readonly List<KeyValuePair<string, Option[]>> _rows = new List<KeyValuePair<string, Option[]>>();
        private string _lastHover;
        private float _time;
        private readonly string _title;
        private readonly TextInput _name;
        private readonly System.Action _back, _confirm;
        private readonly System.Action<SoundID> _play;

        private float PH => _name != null ? 460f : 400f;

        internal NewGameView(FContainer c, string title, TextInput name, System.Action back, System.Action confirm, System.Action<SoundID> play)
        {
            _title = title;
            _name = name;
            _back = back;
            _confirm = confirm;
            _play = play;
            _c = new FContainer();
            c.AddChild(_c);
            _dim = Ui.Sprite(_c);
            _backing = Ui.Sprite(_c);
            _outer = new PanelView(_c);
            _inner = new PanelView(_c);
            _desc = new SlicedView(_c);
            _ui = new UiPool(_c);
            BuildRows();
        }

        internal Rect? RectOf(string id) => _ui.RectOf(id);

        private static string Ore(string key)
        {
            string s = TerraLang.ItemName(key);
            string suffix = Lang.Get("menu.newWorld.oreSuffix");
            return suffix.Length > 0 && s.EndsWith(suffix) && s.Length > suffix.Length ? s.Substring(0, s.Length - suffix.Length) : s;
        }

        private void BuildRows()
        {
            var diff = new[]
            {
                Opt("difficulty:classic", TerraLang.Get("UI.Normal"), TerraLang.Get("UI.WorldDescriptionNormal"), "Images/UI/WorldCreation/IconDifficultyNormal", Color.white, () => Choice.Difficulty = Difficulty.Classic, () => Choice.Difficulty == Difficulty.Classic),
                Opt("difficulty:expert", TerraLang.Get("UI.Expert"), TerraLang.Get("UI.WorldDescriptionExpert"), "Images/UI/WorldCreation/IconDifficultyExpert", new Color(1f, 0.6f, 0f), () => Choice.Difficulty = Difficulty.Expert, () => Choice.Difficulty == Difficulty.Expert),
                Opt("difficulty:master", TerraLang.Get("UI.Master"), TerraLang.Get("UI.WorldDescriptionMaster"), "Images/UI/WorldCreation/IconDifficultyMaster", new Color(1f, 0.15f, 0.1f), () => Choice.Difficulty = Difficulty.Master, () => Choice.Difficulty == Difficulty.Master),
            };
            var hm = new[]
            {
                Route("hardmode:cobalt", HardmodeRoute.Cobalt, new[] { "CobaltOre", "MythrilOre", "AdamantiteOre" }, new[] { 364, 365, 366 }, new Color(0.45f, 0.65f, 1f)),
                Route("hardmode:palladium", HardmodeRoute.Palladium, new[] { "PalladiumOre", "OrichalcumOre", "TitaniumOre" }, new[] { 1104, 1105, 1106 }, new Color(1f, 0.6f, 0.45f)),
            };
            _rows.Add(new KeyValuePair<string, Option[]>(TerraLang.Get("UI.WorldCreationDifficulty"), diff));
            _rows.Add(new KeyValuePair<string, Option[]>(Lang.Get("menu.newWorld.hardmodeOres"), hm));
        }

        private static Option Opt(string id, string label, string desc, string icon, Color color, System.Action pick, System.Func<bool> selected) =>
            new Option { Id = id, Label = label, Desc = desc, Icon = icon, TextColor = color, Pick = pick, Selected = selected };

        private static Option Route(string id, HardmodeRoute r, string[] ores, int[] items, Color color)
        {
            string a = Ore(ores[0]), b = Ore(ores[1]), c = Ore(ores[2]);
            string label = Lang.Get("menu.newWorld.routeLabel", "a", a, "b", b, "c", c);
            string desc = Lang.Get("menu.newWorld.routeDesc", "route", a, "ore1", TerraLang.ItemName(ores[0]), "ore2", TerraLang.ItemName(ores[1]), "ore3", TerraLang.ItemName(ores[2]));
            return new Option
            {
                Id = id, Label = label, Desc = desc, Items = items, TextColor = color,
                Pick = () => Choice.HardmodeRoute = r, Selected = () => Choice.HardmodeRoute == r,
            };
        }

        internal void Draw()
        {
            Vector2 screen = RWCustom.Custom.rainWorld.options.ScreenSize;
            Ui.W = screen.x;
            Ui.H = screen.y;
            _time += Time.unscaledDeltaTime;
            _name?.Update();
            Vector2 f = TerraInput.MouseScreen;
            Vector2 m = new Vector2(f.x, Ui.H - f.y);
            _ui.Begin();

            float x0 = Mathf.Round(Ui.W / 2f - PW / 2f), y0 = Mathf.Round(Ui.H / 2f - PH / 2f);
            FAtlasElement px = Futile.atlasManager.GetElementWithName("pixel");
            Ui.Stretch(_dim, px, 0f, 0f, Ui.W, Ui.H, new Color(0f, 0f, 0f, 0.75f));
            Ui.Stretch(_backing, px, x0 - B + 4f, y0 - B + 4f, PW + B * 2f - 8f, PH + B * 2f - 8f, Color.black);
            _outer.Draw(x0 - B, y0 - B, PW + B * 2f, PH + B * 2f, Outer);
            _ui.Text("title", _title, TerraFontId.MouseText, x0 + PW / 2f, y0, 0.5f, 0f, 1f, Color.white);
            var inner = new Rect(x0 + B / 2f, y0 + B * 3f / 2f, PW - B, PH - B * 2f - 70f);
            _inner.Draw(inner.x, inner.y, inner.width, inner.height, PanelView.DefaultColor);

            string desc = null, nameLabel = Lang.Get("menu.newWorld.name");
            float y = inner.y + 16f;
            float labelW = LabelW;
            if (_name != null) labelW = Mathf.Max(labelW, TerraText.Measure(nameLabel, TerraFontId.MouseText, 1f).x + 28f);
            foreach (var row in _rows) labelW = Mathf.Max(labelW, TerraText.Measure(row.Key, TerraFontId.MouseText, 1f).x + 28f);
            if (_name != null)
            {
                _ui.Text("nameLabel", nameLabel, TerraFontId.MouseText, inner.x + 20f, y + RowH / 2f + TextDrop, 0f, 0.5f, 1f, Color.white);
                var r = new Rect(inner.x + labelW, y, inner.xMax - 16f - inner.x - labelW, RowH);
                SlicedView[] box = _ui.Boxes("name", 1);
                box[0].Draw("Images/UI/CharCreation/PanelGrayscale", 10, r.x, r.y, r.width, r.height, OptBase);
                _ui.Text("name", _name.Display(_time), TerraFontId.MouseText, r.x + 12f, r.center.y + TextDrop, 0f, 0.5f, 1f, Color.white);
                y += RowH + RowGap;
            }
            for (int ri = 0; ri < _rows.Count; ri++)
            {
                Option[] opts = _rows[ri].Value;
                _ui.Text("label" + ri, _rows[ri].Key, TerraFontId.MouseText, inner.x + 20f, y + RowH / 2f + TextDrop, 0f, 0.5f, 1f, Color.white);
                float bx = inner.x + labelW, bw = (inner.xMax - 16f - bx - 4f * (opts.Length - 1)) / opts.Length;
                for (int i = 0; i < opts.Length; i++)
                {
                    var r = new Rect(Mathf.Round(bx + i * (bw + 4f)), y, Mathf.Round(bw), RowH);
                    _ui.Hit(opts[i].Id, r, m);
                    DrawOption(opts[i], r);
                    if (_ui.Hover == opts[i].Id) desc = opts[i].Desc;
                }
                y += RowH + RowGap;
            }

            var dr = new Rect(inner.x + 16f, y + 4f, inner.width - 32f, inner.yMax - y - 20f);
            _desc.Draw("Images/UI/CharCreation/CategoryPanelHighlight", 10, dr.x, dr.y, dr.width, dr.height, DescColor);
            Paragraph("desc", desc ?? TerraLang.Get("UI.WorldDescriptionDefault"), dr, 0.82f);

            float bw2 = (PW - B * 3f) / 2f, by = inner.yMax + 16f;
            BigButton("back", TerraLang.Get("UI.Back"), new Rect(x0 + B / 2f, by, bw2, 50f), m);
            BigButton("start", _name != null ? Lang.Get("menu.create") : TerraLang.Get("UI.Play"), new Rect(x0 + PW - B / 2f - bw2, by, bw2, 50f), m);

            _ui.End();

            if (_ui.Hover != null && _ui.Hover != _lastHover) _play(SoundID.MENU_Button_Select_Mouse);
            _lastHover = _ui.Hover;
            string click = null;
            if (MenuInput.Clicked()) click = _ui.Hover;
            if (Input.GetKeyDown(KeyCode.Escape)) click = "back";
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) click = "start";
            if (click != null) Activate(click);
        }

        private void Activate(string id)
        {
            if (id == "back") { _back(); return; }
            if (id == "start")
            {
                if (_name == null || _name.Text.Trim().Length > 0) _confirm();
                return;
            }
            foreach (var row in _rows)
                foreach (Option o in row.Value)
                    if (o.Id == id)
                    {
                        o.Pick();
                        _play(SoundID.MENU_Button_Standard_Button_Pressed);
                        Log.Info($"new-game options: picked {id}");
                    }
        }

        private void DrawOption(Option o, Rect r)
        {
            bool sel = o.Selected(), hov = _ui.Hover == o.Id;
            SlicedView[] box = _ui.Boxes(o.Id, 3);
            box[0].Draw("Images/UI/CharCreation/PanelGrayscale", 10, r.x, r.y, r.width, r.height, OptBase);
            if (sel) box[1].Draw("Images/UI/CharCreation/CategoryPanelHighlight", 10, r.x + 7f, r.y + 7f, r.width - 14f, r.height - 14f, OptLight);
            else box[1].Hide();
            if (hov) box[2].Draw("Images/UI/CharCreation/CategoryPanelBorder", 10, r.x, r.y, r.width, r.height, Color.white);
            else box[2].Hide();
            Color iconColor = sel || hov ? Color.white : OptLight;
            float textLeft = r.x + 12f;
            if (o.Icon != null)
            {
                Vector2 s = Textures.Size(o.Icon);
                textLeft = r.x + 8f + s.x;
                Ui.Put(_ui.Sprite(o.Id + "#icon"), o.Icon, r.x + 4f, r.y + (r.height - s.y) / 2f, 1f, iconColor);
            }
            if (o.Items != null)
            {
                textLeft = r.x + 16f + o.Items.Length * 22f;
                for (int i = 0; i < o.Items.Length; i++)
                {
                    string tex = "Images/Item_" + o.Items[i];
                    Vector2 s = Textures.Size(tex);
                    Ui.Put(_ui.Sprite(o.Id + "#item" + i), tex, r.x + 12f + i * 22f + (16f - s.x) / 2f, r.y + (r.height - s.y) / 2f, 1f, iconColor);
                }
            }
            _ui.Text(o.Id, o.Label, TerraFontId.MouseText, r.xMax - 12f, r.center.y + TextDrop, 1f, 0.5f, MenuText.Fit(o.Label, 0.9f, r.xMax - 12f - textLeft), o.TextColor);
        }

        private void BigButton(string id, string label, Rect r, Vector2 m)
        {
            _ui.Hit(id, r, m);
            bool hov = _ui.Hover == id;
            SlicedView[] box = _ui.Boxes(id, 2);
            box[0].Draw("Images/UI/PanelBackground", 12, r.x, r.y, r.width, r.height, hov ? BigHover : BigBack);
            box[1].Draw("Images/UI/PanelBorder", 12, r.x, r.y, r.width, r.height, hov ? Favorite : Color.black);
            _ui.Text(id, label, TerraFontId.MouseText, r.center.x, r.center.y + TextDrop, 0.5f, 0.5f, 1f, Color.white);
        }

        private void Paragraph(string id, string text, Rect r, float scale)
        {
            float y = r.y + 11f;
            List<string> lines = MenuText.Wrap(text, scale, r.width - 40f);
            for (int i = 0; i < lines.Count; i++)
                y += _ui.Text(id + i, lines[i], TerraFontId.MouseText, r.x + 20f, y, 0f, 0f, scale, Color.white).height + 2f;
        }
    }
}
