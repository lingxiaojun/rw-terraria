using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 建角界面：上排分类，下面是该分类的面板，面板上方整身预览。没有角色难度，信息页只有名字；
    // 名字在信息页直接键入，为空时“创建”转到信息页。Esc 先回信息页再返回，有改动时先确认放弃。
    // 按钮 id 供测试点击：cat:<0-9>、cloth:<款式>、hair:<发型>、armor:<0-4>、voice:prev / voice:next / voice:play、pitch、hsl:<0-2>、
    // hairbar（发型滚动条）、hex:copy / hex:paste / hex:random、copy、paste、random、back、create、discard:yes / discard:no。
    internal sealed class CharacterCreationView
    {
        private enum Category { CharInfo, Clothing, HairStyle, HairColor, Eye, Skin, Shirt, Undershirt, Pants, Shoes }

        private const float TextDrop = 4f, W = 500f, BlipCount = 167f;
        private static readonly Color PanelBack = Ui.Pm(33f * 0.8f, 43f * 0.8f, 79f * 0.8f, 255f * 0.8f);
        private static readonly Color InnerBack = Ui.Pm(63f * 0.7f, 82f * 0.7f, 151f * 0.7f, 255f * 0.7f);
        private static readonly Color BigBack = Ui.Pm(63f * 0.8f, 82f * 0.8f, 151f * 0.8f, 255f * 0.8f);
        private static readonly Color BigHover = new Color(73f / 255f, 94f / 255f, 171f / 255f);
        private static readonly Color Favorite = new Color(1f, 231f / 255f, 69f / 255f);
        private static readonly Color Separator = Ui.Pm(91.8f * 0.9f, 93.5f * 0.9f, 166.6f * 0.9f, 255f * 0.9f);
        private static readonly Color HalfWhite = new Color(1f, 1f, 1f, 0.5f), Faded = new Color(1f, 1f, 1f, 0.4f);
        private static readonly Color32[] VoiceColors = { new Color32(255, 255, 255, 255), new Color32(100, 149, 237, 255), new Color32(255, 105, 180, 255), new Color32(50, 205, 50, 255) };

        private static readonly string[] PickerTextures = { "CharInfo", "ClothStyleMale", "HairStyle_Hair", "ColorHair", "ColorEye", "ColorSkin", "ColorShirt", "ColorUndershirt", "ColorPants", "ColorShoes" };
        private static readonly string[] PickerTips = { "Info", "BodyStyle", "HairStyle", "HairColor", "EyeColor", "SkinColor", "ShirtColor", "UndershirtColor", "PantsColor", "ShoesColor" };
        private static readonly Dictionary<int, int> DefaultHair = new Dictionary<int, int> { { 0, 0 }, { 2, 1 }, { 1, 12 }, { 3, 2 }, { 8, 28 }, { 9, 68 }, { 7, 18 }, { 5, 22 }, { 6, 81 }, { 4, 5 } };
        // 整体随机后按发型定性别：这些发型（编号加一）为女
        private static readonly HashSet<int> FemaleHairs = new HashSet<int> { 5, 6, 7, 10, 12, 19, 22, 23, 26, 27, 30, 33, 34, 35, 37, 38, 39, 40, 41, 44, 45, 46, 47, 48, 49, 51, 56, 65, 66, 67, 68, 69,
            70, 71, 72, 73, 74, 79, 80, 81, 82, 84, 85, 86, 87, 88, 90, 91, 92, 93, 95, 96, 98, 100, 102, 104, 107, 108, 113, 124, 126, 133, 134, 135, 144, 146, 147, 163, 165 };
        // 试穿：无、神圣、银、礼服、泳装，按钮从左到右为 无、银、神圣、礼服、泳装
        private static readonly int[][] MaleArmor = { new int[0], new[] { 5660, 551, 552 }, new[] { 91, 82, 78 }, new[] { 239, 240, 241 }, new[] { 237, 3785, 5649 } };
        private static readonly int[][] FemaleArmor = { new int[0], new[] { 5660, 551, 552 }, new[] { 91, 82, 78 }, new[] { 3478, 3479, 0 }, new[] { 237, 5646, 5647, 208 } };
        private static readonly int[] ArmorIcons = { 271, 5660, 91, 239, 237 };
        private static readonly float[] ArmorAlign = { 0f, 0.5f, 0.25f, 0.75f, 1f };
        private static readonly string[] ArmorTips = { "None", "Hallowed", "Silver", "Formal", "Swimming" };

        private readonly FContainer _c;
        private readonly FSprite _dim;
        private readonly UiPool _ui;
        private readonly Action _back;
        private readonly Action<string, TerraAppearance> _create;
        private readonly Action<SoundID> _play;
        private readonly TextInput _name = new TextInput();
        private readonly TerraAppearance _look = new TerraAppearance();
        private readonly string _initial;

        private Category _cat = Category.CharInfo;
        private Vector3 _hsl;
        private bool _hairPicked, _oldMale = true, _confirm, _playedVoice, _click;
        private int _armor, _hairScroll, _pitchCooldown;
        private string _locked, _lastHover, _tip;
        private float _frameAcc, _time, _dragOffset = -1f;
        private Vector2 _m;

        internal CharacterCreationView(FContainer c, Action back, Action<string, TerraAppearance> create, Action<SoundID> play)
        {
            _back = back;
            _create = create;
            _play = play;
            _c = new FContainer();
            c.AddChild(_c);
            _dim = Ui.Sprite(_c);
            _ui = new UiPool(_c);
            _initial = Template();
        }

        internal Rect? RectOf(string id) => _ui.RectOf(id);

        private string Template() => Json.Serialize(_look.Template());

        private bool Dirty => _name.Text.Trim().Length > 0 || Template() != _initial;

        internal void Draw()
        {
            Vector2 screen = RWCustom.Custom.rainWorld.options.ScreenSize;
            Ui.W = screen.x;
            Ui.H = screen.y;
            _frameAcc += Mathf.Min(Time.unscaledDeltaTime, 0.1f) * 60f;
            for (; _frameAcc >= 1f; _frameAcc -= 1f)
                if (_pitchCooldown > 0 && --_pitchCooldown == 0) PlayVoice();
            _time += Time.unscaledDeltaTime;
            _playedVoice = false;
            Vector2 f = TerraInput.MouseScreen;
            _m = new Vector2(f.x, Ui.H - f.y);
            _click = MenuInput.Clicked();
            if (!Input.GetMouseButton(0) && !_click) { _locked = null; _dragOffset = -1f; }
            _tip = null;
            _ui.Begin();
            Ui.Stretch(_dim, Futile.atlasManager.GetElementWithName("pixel"), 0f, 0f, Ui.W, Ui.H, new Color(0f, 0f, 0f, 0.75f));

            float x0 = Mathf.Round(Ui.W / 2f - W / 2f), y0 = 220f;
            if (_confirm) DrawConfirm(x0, y0);
            else
            {
                if (_cat == Category.CharInfo) _name.Update();
                Panel("panel", new Rect(x0, y0 + 50f, W, 230f), PanelBack);
                DrawCategories(x0, y0);
                var mid = new Rect(x0, y0 + 109f, W, 157f);
                switch (_cat)
                {
                    case Category.CharInfo: DrawInfo(mid); break;
                    case Category.Clothing: DrawClothing(mid); break;
                    case Category.HairStyle: DrawHair(mid); break;
                    default: DrawHsl(mid); break;
                }
                if (!_hairPicked) _look.HairStyle = DefaultHair[_look.SkinVariant];
                PlayerPreview.Body(_ui.Sprite("preview"), "preview", _look, PreviewArmor(_look), PreviewAcc(_look), true, _time, x0 + 220f, y0 - 37f, 1.5f, false);
                BigButton("back", TerraLang.Get("UI.Back"), new Rect(x0, y0 + 289f, W / 2f - 10f, 50f));
                BigButton("create", TerraLang.Get("UI.Create"), new Rect(x0 + W / 2f + 10f, y0 + 289f, W / 2f - 10f, 50f));
            }
            if (_tip != null)
            {
                Vector2 size = TerraText.Measure(_tip, TerraFontId.MouseText, 1f);
                float tx = _m.x + 16f, ty = Mathf.Min(_m.y + 16f, Ui.H - 30f);
                if (tx > Ui.W - size.x) tx = Ui.W - 460f;
                _ui.Text("tip", _tip, TerraFontId.MouseText, tx, ty, 0f, 0f, 1f, Color.white);
            }
            _ui.End();

            if (_ui.Hover != null && _ui.Hover != _lastHover) _play(SoundID.MENU_Button_Select_Mouse);
            _lastHover = _ui.Hover;
            HandleInput();
        }

        private void HandleInput()
        {
            string click = _click ? _ui.Hover : null;
            if (Input.GetKeyDown(KeyCode.Escape)) click = _confirm ? "discard:no" : _cat != Category.CharInfo ? "cat:0" : "back";
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) click = _confirm ? "discard:yes" : "create";
            else if (_cat == Category.HairStyle && !_confirm)
            {
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (wheel != 0f) _hairScroll = Mathf.Clamp(_hairScroll + (wheel < 0f ? 1 : -1), 0, MaxHairScroll);
            }
            if (click != null) Activate(click);
        }

        private void Activate(string id)
        {
            string arg = id.Contains(":") ? id.Substring(id.IndexOf(':') + 1) : null;
            int n = arg != null && int.TryParse(arg, out int v) ? v : -1;
            if (id == "back")
            {
                if (Dirty) { _confirm = true; Click(); }
                else _back();
            }
            else if (id == "discard:yes") _back();
            else if (id == "discard:no") { _confirm = false; Click(); }
            else if (id == "create")
            {
                if (_name.Text.Trim().Length == 0) { Select(Category.CharInfo); return; }
                if (!_hairPicked) _look.HairStyle = DefaultHair[_look.SkinVariant];
                Click();
                _create(_name.Text.Trim(), _look.Clone());
            }
            else if (id.StartsWith("cat:")) { Select((Category)n); Click(); }
            else if (id.StartsWith("cloth:")) ClothStyle(n);
            else if (id.StartsWith("hair:")) { _look.HairStyle = n; _hairPicked = true; Click(); }
            else if (id.StartsWith("armor:")) { _armor = n; Click(); }
            else if (id == "voice:prev" || id == "voice:next")
            {
                int i = Array.IndexOf(TerraAppearance.Voices, _look.Voice), count = TerraAppearance.Voices.Length;
                _look.Voice = TerraAppearance.Voices[((i + (id == "voice:next" ? 1 : -1)) % count + count) % count];
                PlayVoice();
            }
            else if (id == "voice:play") PlayVoice();
            else if (id == "hex:copy") { GUIUtility.systemCopyBuffer = TerraAppearance.Hex(GetColor(_cat)); Click(); }
            else if (id == "hex:paste")
            {
                Click();
                if (TerraAppearance.TryHex(GUIUtility.systemCopyBuffer, out Color32 c)) SetHsl(TerraAppearance.RgbToScaledHsl(c));
            }
            else if (id == "hex:random") { Click(); SetHsl(RandomHsl()); }
            else if (id == "copy") { GUIUtility.systemCopyBuffer = Json.Serialize(_look.Template()); Click(); }
            else if (id == "paste") { Click(); Paste(); }
            else if (id == "random") { Click(); Randomize(); }
            if (id != "back" && id != "discard:yes" && id != "create") Log.Info($"character creation: {id}");
        }

        private void Click() => _play(SoundID.MENU_Button_Standard_Button_Pressed);

        private void PlayVoice()
        {
            if (_playedVoice) return;
            _playedVoice = true;
            _look.PlayVoice();
        }

        private void Select(Category c)
        {
            _cat = c;
            if (c >= Category.HairColor) _hsl = TerraAppearance.RgbToScaledHsl(GetColor(c));
        }

        private void ClothStyle(int style)
        {
            if (_armor != 0) { _armor = 0; Click(); return; }
            if (style >= 0) _look.SkinVariant = style;
            Click();
            UpdateGender();
        }

        private void UpdateGender()
        {
            if (_oldMale != _look.Male)
            {
                if (_look.Voice == 1 && _oldMale) _look.Voice = 2;
                else if (_look.Voice == 2 && !_oldMale) _look.Voice = 1;
                _oldMale = _look.Male;
            }
            PlayVoice();
        }

        private void Paste()
        {
            string s = GUIUtility.systemCopyBuffer ?? "";
            int a = s.IndexOf('{'), b = s.LastIndexOf('}');
            if (a < 0 || b < a || !(Json.Deserialize(s.Substring(a, b - a + 1)) is Dictionary<string, object> d)) return;
            if (_look.Apply(d, true)) _hairPicked = true;
            ClothStyle(-1);
        }

        private void Randomize()
        {
            _look.HairStyle = TerraAppearance.CreationHairs[UnityEngine.Random.Range(0, TerraAppearance.CreationHairs.Count)];
            _hairPicked = true;
            do _look.Eyes = TerraAppearance.ScaledHslToRgb(RandomHsl());
            while (_look.Eyes.r + _look.Eyes.g + _look.Eyes.b > 300);
            float k = Mathf.Min(1f, UnityEngine.Random.Range(60, 120) * 0.01f);
            _look.Skin = new Color32((byte)(UnityEngine.Random.Range(240, 255) * k), (byte)(UnityEngine.Random.Range(110, 140) * k), (byte)(UnityEngine.Random.Range(75, 110) * k), 255);
            _look.Hair = TerraAppearance.ScaledHslToRgb(RandomHsl());
            _look.Shirt = TerraAppearance.ScaledHslToRgb(RandomHsl());
            _look.Undershirt = TerraAppearance.ScaledHslToRgb(RandomHsl());
            _look.Pants = TerraAppearance.ScaledHslToRgb(RandomHsl());
            _look.Shoes = TerraAppearance.ScaledHslToRgb(RandomHsl());
            _look.SkinVariant = TerraAppearance.ClothStyles[UnityEngine.Random.Range(0, TerraAppearance.ClothStyles.Length)];
            _look.Voice = _look.Male ? 1 : 2;
            if (UnityEngine.Random.Range(0, 2) == 0) _look.Voice = 3;
            _look.Male = !FemaleHairs.Contains(_look.HairStyle + 1);
            _armor = 0;
            ClothStyle(-1);
        }

        private static Vector3 RandomHsl() => new Vector3(UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value);

        private Color32 GetColor(Category c)
        {
            switch (c)
            {
                case Category.HairColor: return _look.Hair;
                case Category.Eye: return _look.Eyes;
                case Category.Skin: return _look.Skin;
                case Category.Shirt: return _look.Shirt;
                case Category.Undershirt: return _look.Undershirt;
                case Category.Pants: return _look.Pants;
                case Category.Shoes: return _look.Shoes;
                default: return new Color32(255, 255, 255, 255);
            }
        }

        private void SetHsl(Vector3 hsl)
        {
            _hsl = hsl;
            Color32 c = TerraAppearance.ScaledHslToRgb(hsl);
            switch (_cat)
            {
                case Category.HairColor: _look.Hair = c; break;
                case Category.Eye: _look.Eyes = c; break;
                case Category.Skin: _look.Skin = c; break;
                case Category.Shirt: _look.Shirt = c; break;
                case Category.Undershirt: _look.Undershirt = c; break;
                case Category.Pants: _look.Pants = c; break;
                case Category.Shoes: _look.Shoes = c; break;
            }
        }

        private int[] PreviewSet(TerraAppearance look) => (look.Male ? MaleArmor : FemaleArmor)[_armor];

        private ArmorLook PreviewArmor(TerraAppearance look)
        {
            int[] set = PreviewSet(look);
            int Slot(int i, Func<ItemDef, int> slot) => i < set.Length && set[i] > 0 && ItemDef.Get(set[i]) is ItemDef d ? Mathf.Max(0, slot(d)) : 0;
            return new ArmorLook { Head = Slot(0, d => d.HeadSlot), Body = Slot(1, d => d.BodySlot), Legs = Slot(2, d => d.LegSlot) }.Matched(look.Male);
        }

        private AccessoryLook PreviewAcc(TerraAppearance look)
        {
            int[] set = PreviewSet(look);
            return AccessoryLook.Preview(PreviewArmor(look), set.Length > 3 ? new[] { ItemDef.Get(set[3]) } : new ItemDef[0]);
        }


        private void DrawCategories(float x0, float y0)
        {
            for (int i = 0; i < PickerTextures.Length; i++)
            {
                var cat = (Category)i;
                Vector2 size = Textures.Size("Images/UI/CharCreation/CategoryPanel");
                var r = new Rect(x0 + 10f + i * 48f, y0 + 54f, size.x, size.y);
                string tex = "Images/UI/CharCreation/" + (cat == Category.Clothing && !_look.Male ? "ClothStyleFemale" : PickerTextures[i]);
                Color color = cat == Category.Clothing ? Color.clear : cat == Category.HairStyle ? (Color)_look.Hair : cat >= Category.HairColor ? (Color)GetColor(cat) : Color.white;
                string middle = cat == Category.Eye ? "Images/UI/CharCreation/ColorEyeBack" : cat == Category.HairStyle ? "Images/UI/CharCreation/HairStyle_Arrow" : null;
                ImageButton("cat:" + i, false, r, tex, color, _cat == cat, middle, "UI.PlayerCreateCategory" + PickerTips[i]);
                if (cat == Category.Clothing)
                {
                    const string layers = "Images/UI/CharCreation/ColorCharacter";
                    Vector2 ls = Textures.Size(layers);
                    int h = (int)ls.y / 7;
                    Color32[] colors = { _look.Hair, _look.Eyes, _look.Skin, _look.Shirt, _look.Undershirt, _look.Pants, _look.Shoes };
                    for (int k = 0; k < 7; k++) PutPart("cat:1#layer" + k, layers, new RectInt(0, k * h, (int)ls.x, h), r.center, colors[k]);
                }
            }
            SeparatorLine("sep:top", x0 + 10f, y0 + 106f, W - 25f);
        }

        private void DrawInfo(Rect mid)
        {
            var r = new Rect(mid.x + 10f, mid.y, W - 20f, 40f);
            _ui.Hit("name", r, _m);
            SlicedView[] box = _ui.Boxes("name", 2);
            box[0].Draw("Images/UI/CharCreation/CategoryPanel", 10, r.x, r.y, r.width, r.height, HalfWhite);
            if (_ui.Hover == "name") box[1].Draw("Images/UI/CharCreation/CategoryPanelBorder", 10, r.x, r.y, r.width, r.height, Color.white);
            else box[1].Hide();
            string title = TerraLang.Get("UI.WorldCreationName");
            Rect t = _ui.Text("name#title", title, TerraFontId.MouseText, r.x + 10f, r.center.y + TextDrop, 0f, 0.5f, 1f, Color.white);
            bool empty = _name.Text.Length == 0 && Input.compositionString.Length == 0;
            string content = empty ? TerraLang.Get("UI.PlayerEmptyName") : _name.Display(_time);
            _ui.Text("name#text", content, TerraFontId.MouseText, r.x + t.width + 20f, r.center.y + TextDrop, 0f, 0.5f, 1f, empty ? Color.gray : Color.white, r.xMax - 10f - r.x - t.width - 20f);
        }

        private void DrawClothing(Rect mid)
        {
            for (int i = 0; i < TerraAppearance.ClothStyles.Length; i++)
            {
                int style = TerraAppearance.ClothStyles[i];
                string id = "cloth:" + style;
                var r = new Rect(mid.x + i * 46f + (i < 5 ? 11f : 29f), mid.y, 44f, 80f);
                _ui.Hit(id, r, _m);
                bool hov = _ui.Hover == id;
                SlicedView[] box = _ui.Boxes(id, 3);
                box[0].Draw("Images/UI/CharCreation/CategoryPanel", 10, r.x, r.y, r.width, r.height, HalfWhite);
                if (_look.SkinVariant == style) box[1].Draw("Images/UI/CharCreation/CategoryPanelHighlight", 10, r.x + 3f, r.y + 3f, r.width - 6f, r.height - 6f, Color.white);
                else box[1].Hide();
                if (hov) box[2].Draw("Images/UI/CharCreation/CategoryPanelBorder", 10, r.x, r.y, r.width, r.height, Color.white);
                else box[2].Hide();
                TerraAppearance look = _look.Clone();
                look.SkinVariant = style;
                if (!_hairPicked) look.HairStyle = DefaultHair[style];
                PlayerPreview.Body(_ui.Sprite(id + "#body"), id, look, PreviewArmor(look), PreviewAcc(look), hov, _time, r.x + 2f, r.y + 9f, 1f, !look.Male);
            }

            var armor = new Rect(mid.x + 276f, mid.y + 85f, 170f, 50f);
            for (int i = 0; i < ArmorIcons.Length; i++)
            {
                Rect b = Align(armor, SmallSize, ArmorAlign[i], 0.5f);
                ImageButton("armor:" + i, true, b, "Images/Item_" + ArmorIcons[i], i == 0 ? (Color)_look.Hair : Color.white, false, null, "UI.PreviewArmor" + ArmorTips[i]);
            }
            var template = new Rect(mid.x + 310f, mid.y + 121f, 100f, 50f);
            ImageButton("copy", true, Align(template, SmallSize, 0f, 0.5f), "Images/UI/CharCreation/Copy", Color.white, false, null, "UI.CopyPlayerToClipboard");
            ImageButton("paste", true, Align(template, SmallSize, 0.5f, 0.5f), "Images/UI/CharCreation/Paste", Color.white, false, null, "UI.PastePlayerFromClipboard");
            ImageButton("random", true, Align(template, SmallSize, 1f, 0.5f), "Images/UI/CharCreation/Randomize", Color.white, false, null, "UI.RandomizePlayer");

            var voice = new Rect(mid.x + 100f, mid.y + 92f, 90f, 50f);
            const string arrows = "Images/UI/TexturePackButtons", outline = "Images/UI/TexturePackButtonsOutline";
            Vector2 aSize = Textures.Size(arrows) / 2f;
            for (int k = 0; k < 2; k++)
            {
                string id = k == 0 ? "voice:prev" : "voice:next";
                Rect b = Align(voice, aSize, k, 0.5f);
                _ui.Hit(id, b, _m);
                var src = new RectInt(k * (int)aSize.x, (int)aSize.y, (int)aSize.x, (int)aSize.y);
                PutPart(id, arrows, src, b.center, Color.white);
                FSprite o = PutPart(id + "#hover", outline, src, b.center, Favorite);
                o.isVisible = _ui.Hover == id;
                if (_ui.Hover == id) _tip = TerraLang.Get(k == 0 ? "UI.PlayerCreateVoicePrev" : "UI.PlayerCreateVoiceNext");
            }
            Rect play = Align(voice, new Vector2(52f, 52f), 0.5f, 0.5f);
            ImageButton("voice:play", false, play, "Images/UI/CharCreation/Voice", VoiceColors[_look.Voice], false, null, "UI.PlayerCreateVoicePlay");
            int number = Array.IndexOf(TerraAppearance.Voices, _look.Voice) + 1;
            _ui.Text("voice:number", number.ToString(), TerraFontId.MouseText, play.xMax - 12f, play.yMax - 6f, 0.5f, 1f, 0.85f, Color.white);
            float pitch = Slider("pitch", voice.x + 183.5f, voice.y + 58f, (Mathf.Round((_look.VoicePitch + 1f) / 2f * 20f) / 20f), PitchColor);
            if (_ui.Hover == "pitch" || _locked == "pitch") _tip = TerraLang.Get("UI.PlayerCreateVoicePitch");
            if (pitch >= 0f)
            {
                float p = Mathf.Round(pitch * 20f) / 20f * 2f - 1f;
                if (p != _look.VoicePitch) { _look.VoicePitch = p; _pitchCooldown = 3; }
            }
            SeparatorLine("sep:cloth", mid.x + 16f, mid.yMax - SeparatorHeight - 67f, W - 38f);
        }

        private static Color32 PitchColor(float x)
        {
            float v = (x * 4f + 0.5f) % 1f;
            float a = Mathf.Clamp01(v / 0.5f) * Mathf.Clamp01((1f - v) / 0.5f);
            return Color.Lerp(new Color(90f / 255f, 90f / 255f, 120f / 255f), Color.white, a * a * a * a * a);
        }

        private const int HairColumns = 10, HairViewRows = 3;
        private static int HairRows => (TerraAppearance.CreationHairs.Count + HairColumns - 1) / HairColumns;
        private static int MaxHairScroll => Mathf.Max(0, HairRows - HairViewRows);

        private void DrawHair(Rect mid)
        {
            var list = new Rect(mid.x + 5f, mid.y + 6f, 472f, 151f);
            List<int> hairs = TerraAppearance.CreationHairs;
            for (int row = _hairScroll; row < _hairScroll + HairViewRows && row < HairRows; row++)
                for (int col = 0; col < HairColumns; col++)
                {
                    int i = row * HairColumns + col;
                    if (i >= hairs.Count) break;
                    int hair = hairs[i];
                    string id = "hair:" + hair;
                    var r = new Rect(list.x + 4f + col * 46f + 6f, list.y + 4f + (row - _hairScroll) * 48f + 1f, 44f, 44f);
                    ImageButton(id, false, r, null, Color.white, _look.HairStyle == hair, null, null);
                    TerraAppearance look = _look.Clone();
                    look.HairStyle = hair;
                    PlayerPreview.Head(_ui, id, look, r.center.x - 21f, r.center.y - 19f);
                }

            var bar = new Rect(mid.x + 475f, mid.y + 16f, 20f, 127f);
            float innerY = bar.y + 5f, innerH = bar.height - 10f, max = HairRows * 48f, view = 143f, pos = _hairScroll * 48f;
            var handle = new Rect(bar.x, Mathf.Floor(innerY + innerH * (pos / max)) - 3f, 20f, Mathf.Floor(innerH * (view / max)) + 7f);
            _ui.Hit("hairbar", bar, _m);
            if (_click && _ui.Hover == "hairbar")
            {
                _locked = "hairbar";
                _dragOffset = handle.Contains(_m) ? _m.y - handle.y : handle.height / 2f;
            }
            if (_locked == "hairbar")
                _hairScroll = Mathf.Clamp(Mathf.RoundToInt((_m.y - innerY - _dragOffset) / innerH * max / 48f), 0, MaxHairScroll);
            ScrollBar("hairbar#track", "Images/UI/Scrollbar", bar, Color.white);
            ScrollBar("hairbar#handle", "Images/UI/ScrollbarInner", handle, new Color(1f, 1f, 1f, _locked == "hairbar" || handle.Contains(_m) ? 1f : 0.85f));
        }

        private void ScrollBar(string id, string tex, Rect r, Color c)
        {
            Vector2 s = Textures.Size(tex);
            Ui.Stretch(_ui.Sprite(id + "#top"), Textures.Part(tex, 0, 0, (int)s.x, 6), r.x, r.y - 6f, r.width, 6f, c);
            Ui.Stretch(_ui.Sprite(id + "#mid"), Textures.Part(tex, 0, 6, (int)s.x, 4), r.x, r.y, r.width, r.height, c);
            Ui.Stretch(_ui.Sprite(id + "#bottom"), Textures.Part(tex, 0, (int)s.y - 6, (int)s.x, 6), r.x, r.yMax, r.width, 6f, c);
        }

        private void DrawHsl(Rect mid)
        {
            var h = new Rect(mid.x + 140f, mid.y, 220f, 158f);
            Panel("hsl:panel", new Rect(h.x, h.y + 10f, 220f, 104f), InnerBack);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                float value = Slider("hsl:" + i, h.x + 200f, h.y + 13f + 30f * i + 18f, _hsl[i], x =>
                {
                    Vector3 p = _hsl;
                    if (k == 0) p = new Vector3(x, 1f, 0.5f);
                    else p[k] = x;
                    return TerraAppearance.ScaledHslToRgb(p);
                });
                if (value >= 0f)
                {
                    Vector3 p = _hsl;
                    p[i] = value;
                    SetHsl(p);
                }
            }
            var hex = new Rect(h.x + 120f, h.y + 126f, 100f, 32f);
            Panel("hex:panel", hex, InnerBack);
            _ui.Text("hex:text", TerraAppearance.Hex(TerraAppearance.ScaledHslToRgb(_hsl)), TerraFontId.MouseText, hex.center.x, hex.center.y + TextDrop, 0.5f, 0.5f, 1f, Color.white);
            float by = h.yMax - SmallSize.y;
            ImageButton("hex:copy", true, new Rect(h.x, by, SmallSize.x, SmallSize.y), "Images/UI/CharCreation/Copy", Color.white, false, null, "UI.CopyColorToClipboard");
            ImageButton("hex:paste", true, new Rect(h.x + 40f, by, SmallSize.x, SmallSize.y), "Images/UI/CharCreation/Paste", Color.white, false, null, "UI.PasteColorFromClipboard");
            ImageButton("hex:random", true, new Rect(h.x + 80f, by, SmallSize.x, SmallSize.y), "Images/UI/CharCreation/Randomize", Color.white, false, null, "UI.RandomizeColor");
        }

        private void DrawConfirm(float x0, float y0)
        {
            string name = _name.Text.Trim();
            string ask = name.Length == 0 ? TerraLang.Get("UI.PlayerCreateDiscardWarningNoName") : TerraLang.Get("UI.PlayerCreateDiscardWarningWithName").Replace("{0}", name);
            float cx = x0 + W / 2f;
            _ui.Text("discard:ask", ask, TerraFontId.MouseText, cx, y0 + 60f, 0.5f, 0f, MenuText.Fit(ask, 1f, Ui.W - 80f), Color.white);
            BigButton("discard:yes", TerraLang.Get("UI.PlayerCreateDiscardWarningYes"), new Rect(cx - 120f, y0 + 130f, 240f, 50f));
            BigButton("discard:no", TerraLang.Get("UI.PlayerCreateDiscardWarningNo"), new Rect(cx - 120f, y0 + 196f, 240f, 50f));
        }


        private static Vector2 SmallSize => Textures.Size("Images/UI/CharCreation/SmallPanel");
        private static float SeparatorHeight => Textures.Size("Images/UI/CharCreation/Separator1").y;

        private static Rect Align(Rect parent, Vector2 size, float h, float v) =>
            new Rect(Mathf.Round(parent.x + (parent.width - size.x) * h), Mathf.Round(parent.y + (parent.height - size.y) * v), size.x, size.y);

        private void ImageButton(string id, bool small, Rect r, string tex, Color color, bool selected, string middle, string tipKey)
        {
            _ui.Hit(id, r, _m);
            bool hov = _ui.Hover == id;
            string cc = "Images/UI/CharCreation/";
            Center(id + "#back", cc + (small ? "SmallPanel" : "CategoryPanel"), r.center, hov ? Color.white : Faded, true);
            Center(id + "#border", cc + (small ? "SmallPanelBorder" : "CategoryPanelBorder"), r.center, Color.white, hov);
            Center(id + "#selected", cc + "CategoryPanelHighlight", r.center, Color.white, selected);
            if (middle != null) Center(id + "#middle", middle, r.center, Color.white, true);
            if (tex != null) Center(id + "#icon", tex, r.center, color, color.a > 0f);
            if (hov && tipKey != null) _tip = TerraLang.Get(tipKey);
        }

        private void Center(string id, string tex, Vector2 c, Color color, bool visible)
        {
            FSprite s = _ui.Sprite(id);
            Vector2 size = Textures.Size(tex);
            Ui.Put(s, tex, c.x - size.x / 2f, c.y - size.y / 2f, 1f, color);
            s.isVisible = visible;
        }

        private FSprite PutPart(string id, string tex, RectInt src, Vector2 c, Color color)
        {
            FSprite s = _ui.Sprite(id);
            Ui.Stretch(s, Textures.Part(tex, src.x, src.y, src.width, src.height), Mathf.Round(c.x - src.width / 2f), Mathf.Round(c.y - src.height / 2f), src.width, src.height, color);
            return s;
        }

        private float Slider(string id, float right, float cy, float value, Func<float, Color32> blip)
        {
            Vector2 size = Textures.Size("Images/ColorBar");
            var bar = new Rect(right - size.x, cy - (int)size.y / 2, size.x, size.y);
            Ui.Put(_ui.Sprite(id + "#bar"), "Images/ColorBar", bar.x, bar.y, 1f, Color.white);
            for (int i = 0; i < BlipCount; i++) Ui.Put(_ui.Sprite(id + "#blip" + i), "Images/ColorBlip", bar.x + 5f + i, bar.y + 4f, 1f, blip(i / BlipCount));
            var hit = new Rect(bar.x + 3f, bar.y + 4f, bar.width - 4f, bar.height - 8f);
            _ui.Hit(id, hit, _m);
            if (_click && _ui.Hover == id) _locked = id;
            bool locked = _locked == id;
            FSprite glow = _ui.Sprite(id + "#highlight");
            Ui.Stretch(glow, Textures.Get("Images/UI/Slider_Highlight"), bar.x, bar.y, bar.width, bar.height, Favorite);
            glow.isVisible = locked || _ui.Hover == id && _locked == null;
            Center(id + "#knob", "Images/ColorSlider", new Vector2(bar.x + 5f + BlipCount * value, bar.y + 8f), Color.white, true);
            return locked ? Mathf.Clamp01((_m.x - hit.x) / hit.width) : -1f;
        }

        private void Panel(string id, Rect r, Color back)
        {
            SlicedView[] box = _ui.Boxes(id, 2);
            box[0].Draw("Images/UI/PanelBackground", 12, r.x, r.y, r.width, r.height, back);
            box[1].Draw("Images/UI/PanelBorder", 12, r.x, r.y, r.width, r.height, Color.black);
        }

        private void SeparatorLine(string id, float x, float y, float w)
        {
            const string tex = "Images/UI/CharCreation/Separator1";
            Vector2 s = Textures.Size(tex);
            int tw = (int)s.x, th = (int)s.y;
            Ui.Stretch(_ui.Sprite(id + "#l"), Textures.Part(tex, 0, 0, 2, th), x, y, 2f, th, Separator);
            Ui.Stretch(_ui.Sprite(id + "#m"), Textures.Part(tex, 2, 0, tw - 4, th), x + 2f, y, w - 4f, th, Separator);
            Ui.Stretch(_ui.Sprite(id + "#r"), Textures.Part(tex, tw - 2, 0, 2, th), x + w - 2f, y, 2f, th, Separator);
        }

        private void BigButton(string id, string label, Rect r)
        {
            _ui.Hit(id, r, _m);
            bool hov = _ui.Hover == id;
            SlicedView[] box = _ui.Boxes(id, 2);
            box[0].Draw("Images/UI/PanelBackground", 12, r.x, r.y, r.width, r.height, hov ? BigHover : BigBack);
            box[1].Draw("Images/UI/PanelBorder", 12, r.x, r.y, r.width, r.height, hov ? Favorite : Color.black);
            _ui.Text(id, label, TerraFontId.MouseText, r.center.x, r.center.y + TextDrop, 0.5f, 0.5f, 1f, Color.white);
        }
    }
}
