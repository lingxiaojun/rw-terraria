using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.Saves;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 片尾：结档回主菜单时盖在最上层，演出新泰拉世界出生点的场景与结算。
    internal sealed class EndingScene
    {
        private const float Black = 0.8f, FadeIn = 1.4f, CardAt = 3.5f, FadeOutAt = 10f, FadeOut = 1.2f, Skip = 1f, GuideSpeed = 50f;
        private const int GuideFrames = 26;
        // Tiles_3 里的草与小花（第 8 帧是蘑菇，不用）
        private static readonly int[] Plants = { 0, 1, 2, 3, 4, 5, 6, 7, 9, 10 };

        private struct Part { internal int Col, Row, Fx, Fy; }

        private sealed class Tree
        {
            internal int Col, Height, Top = -1;
            internal readonly List<Part> Tiles = new List<Part>();
            internal readonly List<Part> Branches = new List<Part>();
        }

        private readonly FContainer _root = new FContainer();
        private readonly UiPool _ui;
        private readonly WorldInfo _world;
        private readonly CharacterData _char;
        private readonly ArmorLook _armor;
        private readonly AccessoryLook _acc;
        private readonly List<Tree> _trees = new List<Tree>();
        private readonly Dictionary<int, int> _plants = new Dictionary<int, int>(), _tall = new Dictionary<int, int>();
        private readonly System.Random _rng;
        private float _t, _end = FadeOutAt, _guide, _guideWait = 1f;
        private int _guideDir = -1;

        private static float GroundY => Ui.H - 104f;
        private static int Cols => Mathf.CeilToInt(Ui.W / 16f);
        private static float Center => Ui.W / 2f;

        internal EndingScene(WorldInfo world, CharacterData c)
        {
            _world = world;
            _char = c;
            (_armor, _acc) = PlayerPreview.Gear(c, c.Inventory != null ? Items.InventorySave.Decode(c.Inventory) : null);
            _rng = new System.Random(world.Name.GetHashCode());
            Grow();
            _guide = Center + 220f;
            _ui = new UiPool(_root);
            Futile.stage.AddChild(_root);
            Draw(0f, false);
        }

        private void Grow()
        {
            int mid = Cols / 2, last = -10;
            var taken = new HashSet<int>();
            for (int col = 2; col < Cols - 2; col++)
            {
                if (Mathf.Abs(col - mid) <= 4 || col - last < 4 || _rng.Next(3) != 0) continue;
                _trees.Add(GrowTree(col));
                last = col;
                for (int k = col - 1; k <= col + 1; k++) taken.Add(k);
            }
            for (int col = 0; col < Cols; col++)
            {
                if (taken.Contains(col) || _rng.Next(5) < 2) continue;
                if (_rng.Next(6) == 0) _tall[col] = _rng.Next(6);
                else _plants[col] = Plants[_rng.Next(Plants.Length)];
            }
        }

        private Tree GrowTree(int col)
        {
            int[] fx = { 0, 0, 22, 44, 22, 88, 66, 110, 0, 0 };
            int[] fy = { 0, 66, 0, 66, 66, 0, 66, 66, 0, 0 };
            var t = new Tree { Col = col, Height = _rng.Next(5, 17) };
            bool left = false, right = false;
            for (int row = t.Height; row >= 1; row--)
            {
                int v = _rng.Next(3), kind = row == 1 || row == t.Height ? 0 : _rng.Next(10);
                while ((kind == 5 || kind == 7) && left || (kind == 6 || kind == 7) && right) kind = _rng.Next(10);
                left = kind == 5 || kind == 7;
                right = kind == 6 || kind == 7;
                if (row == 1 || row == t.Height) continue;
                t.Tiles.Add(new Part { Col = col, Row = row, Fx = fx[kind], Fy = fy[kind] + 22 * v });
                if (left) Branch(t, col - 1, row, 44, 66, 0);
                if (right) Branch(t, col + 1, row, 66, 88, 66);
            }
            int roots = _rng.Next(3);
            if (roots != 2) t.Tiles.Add(new Part { Col = col + 1, Row = 1, Fx = 22, Fy = 132 + 22 * _rng.Next(3) });
            if (roots != 1) t.Tiles.Add(new Part { Col = col - 1, Row = 1, Fx = 44, Fy = 132 + 22 * _rng.Next(3) });
            t.Tiles.Add(new Part { Col = col, Row = 1, Fx = roots == 0 ? 88 : roots == 1 ? 0 : 66, Fy = 132 + 22 * _rng.Next(3) });
            int tv = _rng.Next(3);
            bool leafy = _rng.Next(13) != 0;
            if (leafy) t.Top = tv;
            t.Tiles.Add(new Part { Col = col, Row = t.Height, Fx = leafy ? 22 : 0, Fy = 198 + 22 * tv });
            return t;
        }

        private void Branch(Tree t, int col, int row, int leafyFx, int bareFx, int bareFy)
        {
            int v = _rng.Next(3);
            if (_rng.Next(3) < 2)
            {
                t.Tiles.Add(new Part { Col = col, Row = row, Fx = leafyFx, Fy = 198 + 22 * v });
                t.Branches.Add(new Part { Col = col, Row = row, Fx = leafyFx, Fy = v });
            }
            else t.Tiles.Add(new Part { Col = col, Row = row, Fx = bareFx, Fy = bareFy + 22 * v });
        }

        internal bool Draw(float dt, bool pressed)
        {
            _t += dt;
            if (pressed && _t > Skip && _end > _t) _end = _t;
            if (_t > _end + FadeOut)
            {
                _root.RemoveFromContainer();
                return false;
            }
            bool walking = Wander(dt);

            _root.MoveToFront();
            _ui.Begin();
            Sky();
            Layer("mnt0", 7, 1f, 280f);
            Layer("mnt1", 8, 1.15f, 410f);
            Layer("bg0", 9, 1.25f, 320f);
            Layer("bg1", 10, 1.31f, 400f);
            Layer("bg2", 11, 1.34f, 480f);
            foreach (Tree t in _trees) DrawTree(t);
            Ground();
            Guide(walking);
            PlayerPreview.Body(_ui.Sprite("player"), "ending", _char.Look, _armor, _acc, false, _t, Center - 20f, GroundY - 54f, 1f, _guide < Center);
            Card();
            float black = _t < Black ? 1f : _t < Black + FadeIn ? 1f - (_t - Black) / FadeIn : 0f;
            if (_t > _end) black = Mathf.Max(black, Mathf.Clamp01((_t - _end) / FadeOut));
            Ui.Stretch(_ui.Sprite("black"), Futile.atlasManager.GetElementWithName("pixel"), 0f, 0f, Ui.W, Ui.H, new Color(0f, 0f, 0f, black));
            _ui.End();
            return true;
        }

        private bool Wander(float dt)
        {
            if (_guideWait > 0f)
            {
                _guideWait -= dt;
                if (_guideWait <= 0f && _rng.Next(2) == 0) _guideDir = -_guideDir;
                return false;
            }
            _guide += _guideDir * GuideSpeed * dt;
            if (_guide < 120f || _guide > Ui.W - 120f || Mathf.Abs(_guide - Center) < 48f)
            {
                _guide -= _guideDir * GuideSpeed * dt;
                _guideDir = -_guideDir;
            }
            if (_rng.NextDouble() < dt / 3f) _guideWait = 1f + (float)_rng.NextDouble() * 2f;
            return true;
        }

        private void Sky()
        {
            Ui.Stretch(_ui.Sprite("sky"), Textures.Get("Images/Background_0"), 0f, 0f, Ui.W, Ui.H, Color.white);
            for (int i = 0; i < 5; i++)
            {
                string tex = "Images/Cloud_" + i;
                Vector2 size = Textures.Size(tex);
                float x = Mathf.Repeat(i * 331f - _t * (8f + i * 3f), Ui.W + size.x) - size.x;
                Ui.Put(_ui.Sprite("cloud" + i), tex, x, 40f + i * 37f % 140f, 1f, new Color(1f, 1f, 1f, 0.9f));
            }
        }

        private void Layer(string id, int bg, float scale, float top)
        {
            string tex = "Images/Background_" + bg;
            float w = Textures.Size(tex).x * scale;
            for (int i = 0; i * w - w / 2f < Ui.W; i++) Ui.Put(_ui.Sprite(id + i), tex, i * w - w / 2f, top, scale, Color.white);
        }

        private void Ground()
        {
            for (int col = 0; col < Cols; col++)
            {
                float x = col * 16f;
                int v = col * 7 % 3;
                Tile("g" + col, "Images/Tiles_2", 18 * (1 + v), 0, 16, 16, x, GroundY);
                for (int row = 1; GroundY + row * 16f < Ui.H; row++) Tile("d" + col + "_" + row, "Images/Tiles_0", 18 * (1 + (v + row) % 3), 18, 16, 16, x, GroundY + row * 16f);
                if (_plants.TryGetValue(col, out int p)) Tile("p" + col, "Images/Tiles_3", 18 * p, 0, 16, 20, x, GroundY - 20f);
                if (_tall.TryGetValue(col, out int tall)) Tile("tall" + col, "Images/Tiles_73", 18 * tall, 0, 16, 32, x, GroundY - 32f);
            }
        }

        private void Tile(string id, string tex, int fx, int fy, int w, int h, float x, float y) =>
            Ui.Stretch(_ui.Sprite(id), Textures.Part(tex, fx, fy, w, h), Mathf.Round(x), Mathf.Round(y), w, h, Color.white);

        private void DrawTree(Tree t)
        {
            float sway = Mathf.Sin(_t * 1.3f + t.Col) * 1.5f;
            foreach (Part p in t.Tiles) Tile("tree" + p.Col + "_" + p.Row, "Images/Tiles_5", p.Fx, p.Fy, 20, 20, p.Col * 16f - 2f, GroundY - p.Row * 16f);
            foreach (Part b in t.Branches)
            {
                float x = b.Col * 16f, y = GroundY - b.Row * 16f;
                if (b.Fx == 44) Rotated("br" + b.Col + "_" + b.Row, "Images/Tree_Branches_0", 0, b.Fy * 42, 40, 40, x + 16f, y + 12f, 40f, 24f, sway);
                else Rotated("br" + b.Col + "_" + b.Row, "Images/Tree_Branches_0", 42, b.Fy * 42, 40, 40, x, y + 18f, 0f, 30f, sway);
            }
            if (t.Top >= 0) Rotated("top" + t.Col, "Images/Tree_Tops_0", 82 * t.Top, 0, 80, 80, t.Col * 16f + 8f, GroundY - t.Height * 16f + 16f, 40f, 80f, sway);
        }

        private void Rotated(string id, string tex, int fx, int fy, int w, int h, float x, float y, float ox, float oy, float deg)
        {
            FSprite s = _ui.Sprite(id);
            FAtlasElement e = Textures.Part(tex, fx, fy, w, h);
            if (s.element != e) s.element = e;
            s.scaleX = w / e.sourceSize.x;
            s.scaleY = h / e.sourceSize.y;
            s.anchorX = ox / w;
            s.anchorY = 1f - oy / h;
            s.x = Mathf.Round(x);
            s.y = Ui.H - Mathf.Round(y);
            s.rotation = deg;
            s.color = Color.white;
            s.isVisible = true;
        }

        private void Guide(bool walking)
        {
            const string tex = "Images/NPC_22";
            Vector2 size = Textures.Size(tex);
            int fh = Mathf.RoundToInt(size.y / GuideFrames), frame = walking ? 2 + (int)(_t / 0.07f) % 14 : 0;
            FSprite s = _ui.Sprite("guide");
            Ui.Stretch(s, Textures.Part(tex, 0, frame * fh, (int)size.x, fh), Mathf.Round(_guide - size.x / 2f), GroundY - fh + 2f, size.x, fh, Color.white);
            if (_guideDir > 0) { s.scaleX = -s.scaleX; s.x += size.x; }
        }

        private void Card()
        {
            float a = Mathf.Clamp01((_t - CardAt) / 1f);
            if (a <= 0f) return;
            var d = _world.Ended;
            string[] lines = Lang.Get("menu.ended.stats", "name", "", "cycles", ContentDb.Int(d, "cycles", 0), "deaths", ContentDb.Int(d, "deaths", 0),
                "minutes", ContentDb.Int(d, "minutes", 0), "kills", ContentDb.Int(d, "kills", 0), "bosses", ContentDb.Int(d, "bosses", 0)).Split(new[] { "<LINE>" }, System.StringSplitOptions.RemoveEmptyEntries);
            var c = new Color(1f, 1f, 1f, a);
            float y = 150f;
            int n = 0;
            foreach (string line in lines)
            {
                if (line.Trim().Length == 0) continue;
                _ui.Text("line" + n++, line, TerraFontId.MouseText, Center, y, 0.5f, 0f, 1.1f, c);
                y += 34f;
            }
            _ui.Text("tml", Lang.Get("menu.ended.tml"), TerraFontId.MouseText, Center, y + 14f, 0.5f, 0f, 0.9f, new Color(0.85f, 0.85f, 0.7f, a));
        }
    }
}
