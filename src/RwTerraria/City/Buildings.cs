using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.City
{
    internal struct Anchor { internal string Role; internal IntVector2 Tile; }

    internal sealed class BuildingItem
    {
        internal string Kind = "stall";
        internal int X, Y, W = 7, Variant;
        internal bool Flip;
        internal readonly List<DecorItem> Decor = new List<DecorItem>();
        internal readonly List<Anchor> Anchors = new List<Anchor>();
        internal readonly List<IntVector2> Cells = new List<IntVector2>();
        internal readonly List<int> Dangling = new List<int>();
        internal RectInt Bounds;

        internal Vector2 Foot => new Vector2(X * 20f + W * 10f, Y * 20f);

        internal static BuildingItem Read(Dictionary<string, object> d)
        {
            var b = new BuildingItem
            {
                Kind = ContentDb.Str(d, "kind", "stall"), X = ContentDb.Int(d, "x", 0), Y = ContentDb.Int(d, "y", 0),
                Variant = ContentDb.Int(d, "variant", 0), Flip = ContentDb.Bool(d, "flip"),
            };
            b.W = Buildings.ClampW(b.Kind, ContentDb.Int(d, "w", 0));
            return b;
        }
    }

    // 拾荒者建筑：由结构件和自带装饰拼成，并给出岗位站位。
    internal static class Buildings
    {
        internal static readonly string[] Kinds = { "stall", "workshop", "nest", "hut", "yard", "plaza", "totem", "walkway", "emporium", "beacon", "rack", "flag", "lamp", "rope" };

        private struct Spec { internal int Min, Def, Max, Variants; }

        private static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>
        {
            ["stall"] = new Spec { Min = 6, Def = 8, Max = 10, Variants = 4 },
            ["workshop"] = new Spec { Min = 5, Def = 6, Max = 8, Variants = 4 },
            ["nest"] = new Spec { Min = 3, Def = 3, Max = 8, Variants = 6 },
            ["hut"] = new Spec { Min = 5, Def = 8, Max = 10, Variants = 8 },
            ["yard"] = new Spec { Min = 5, Def = 9, Max = 14, Variants = 3 },
            ["plaza"] = new Spec { Min = 6, Def = 12, Max = 14, Variants = 3 },
            ["totem"] = new Spec { Min = 2, Def = 2, Max = 3, Variants = 1 },
            ["walkway"] = new Spec { Min = 2, Def = 8, Max = 30, Variants = 10 },
            ["emporium"] = new Spec { Min = 10, Def = 12, Max = 14, Variants = 2 },
            ["beacon"] = new Spec { Min = 8, Def = 8, Max = 8, Variants = 1 },
            ["rack"] = new Spec { Min = 3, Def = 3, Max = 5, Variants = 2 },
            ["flag"] = new Spec { Min = 2, Def = 2, Max = 2, Variants = 2 },
            ["lamp"] = new Spec { Min = 2, Def = 2, Max = 2, Variants = 2 },
            ["rope"] = new Spec { Min = 6, Def = 16, Max = 40, Variants = 1 },
        };

        private static Spec Of(string kind) => Specs.TryGetValue(kind, out Spec s) ? s : Specs["stall"];
        internal static int ClampW(string kind, int w) => w <= 0 ? Of(kind).Def : Mathf.Clamp(w, Of(kind).Min, Of(kind).Max);
        internal static int Variants(string kind) => Of(kind).Variants;

        private const int SlatGaps = 22;

        private static readonly string[] MarketRooms = { "LC_FINAL", "LC_longslum", "LC_stripmallNEW" };

        internal static bool OnePerRoom(string kind, string room) => kind == "nest" || kind == "workshop" || kind == "emporium" || kind == "stall" && !System.Array.Exists(MarketRooms, r => string.Equals(r, room, System.StringComparison.OrdinalIgnoreCase));

        private sealed class Ctx
        {
            private readonly Room _room;
            private readonly BuildingItem _b;
            internal readonly int X, Y, W;
            internal readonly bool Flip;
            internal RectInt Bounds;

            internal Ctx(Room room, BuildingItem b)
            {
                _room = room; _b = b;
                X = b.X; Y = b.Y; W = b.W; Flip = b.Flip;
                Bounds = new RectInt(X * 20, Y * 20, W * 20, 20);
            }

            internal int T(int i) => Flip ? X + W - 1 - i : X + i;
            internal float P(float dx) => Flip ? (X + W) * 20 - dx : X * 20 + dx;

            private void CoverPx(float x0, float y0, float x1, float y1)
            {
                Bounds.SetMinMax(Vector2Int.Min(Bounds.min, new Vector2Int(Mathf.FloorToInt(x0), Mathf.FloorToInt(y0))), Vector2Int.Max(Bounds.max, new Vector2Int(Mathf.CeilToInt(x1), Mathf.CeilToInt(y1))));
            }

            private void Cover(int tx0, int ty0, int tx1, int ty1) => CoverPx(Mathf.Min(tx0, tx1) * 20, Mathf.Min(ty0, ty1) * 20, (Mathf.Max(tx0, tx1) + 1) * 20, (Mathf.Max(ty0, ty1) + 1) * 20);

            internal DecorItem Add(string kind, float x, float y, int w = 60, int variant = 0, string item = "Spear", bool lit = false, bool flip = false, int stock = 0)
            {
                var i = new DecorItem
                {
                    Kind = kind, X = Mathf.Round(x), Y = Mathf.Round(y), W = w, Variant = variant, Item = item, Lit = lit, Flip = flip, Depth = 4, Owner = _b, Stock = stock,
                };
                _b.Decor.Add(i);
                CoverPx(x - w / 2f - 10f, y - 48f, x + w / 2f + 10f, y + 70f);
                return i;
            }

            internal void Ware(float x, float y, int stock, bool flat = false) => Add("ware", x, y, 16, flat ? 1 : 0, stock: stock);

            internal void Anchor(string role, int tx, int ty) => _b.Anchors.Add(new Anchor { Role = role, Tile = new IntVector2(tx, ty) });

            internal void Back(int x0, int y0, int x1, int y1) { Structures.Back(_room, x0, y0, x1, y1); Cover(x0, y0, x1, y1); }
            internal void Deck(int x0, int x1, int ty) { Structures.Deck(_room, x0, x1, ty); Cover(x0, ty, x1, ty); }
            internal void Rail(int a, int b, int ty) { Structures.Rail(_room, Mathf.Min(a, b), Mathf.Max(a, b), ty); Cover(a, ty, b, ty); }
            internal void Counter(int a, int b, int ty) { Structures.Counter(_room, Mathf.Min(a, b), Mathf.Max(a, b), ty); Cover(a, ty, b, ty); }
            internal void Post(int tx, int y0, int y1, int reach = 0, bool freeTop = false, int lift = 0) { Structures.Post(_room, tx, y0, y1, reach, freeTop, lift); Cover(tx, y0, tx, y1 + 1); }
            internal void PostUnder(int tx, int y0, int deckTy) => Post(tx, y0, deckTy - 1, Structures.PlankBottom);
            internal void Ladder(int tx, int y0, int y1) { Structures.Ladder(_room, tx, y0, y1); Cover(tx, y0, tx, y1); }
            internal void Heap(float cx, int ty, int size)
            {
                if (!Settle(ref cx, 16f + size * 5, ty)) return;
                Structures.Heap(_room, Mathf.RoundToInt(cx), ty, size);
                CoverPx(cx - 16f - size * 5, ty * 20, cx + 16f + size * 5, ty * 20 + 24 + size * 4);
            }

            internal bool Settle(ref float cx, float half, int ty)
            {
                for (int step = 0; step <= W * 2; step++)
                {
                    float at = cx + (step % 2 == 0 ? step : -step - 1) * 5f;
                    if (at - half < X * 20 && step > 0 || at + half > (X + W) * 20 && step > 0) continue;
                    bool flat = true;
                    for (int tx = Mathf.FloorToInt((at - half) / 20f); tx <= Mathf.FloorToInt((at + half) / 20f) && flat; tx++) flat = !Structures.Thin(_room, tx, ty);
                    if (flat) { cx = at; return true; }
                }
                return false;
            }

            internal int FirstFlat(int tx, int dir, int ty)
            {
                for (int i = 0; i < W / 2 - 1; i++, tx += dir)
                    if (!Structures.Thin(_room, tx, ty) && !Structures.Thin(_room, tx + dir, ty)) return tx;
                return tx;
            }
            internal void Furnace(float cx, int ty) { Structures.Furnace(_room, Mathf.RoundToInt(cx), ty, Flip ? -1 : 1); CoverPx(cx - 14f, ty * 20, cx + 14f, ty * 20 + 54); }

            internal void Shed(int roof, bool reverse = false, int floor = -1, bool lean = false, bool open = false, int gaps = 0)
            {
                int x1 = X + W - 1, y0 = floor < 0 ? Y : floor;
                bool flip = Flip != reverse;
                if (!open) Structures.Back(_room, X, y0, x1, roof - 1, Structures.EaveInset, rx => Structures.RoofUnder(X, x1, roof, rx, flip), gaps);
                Structures.Roof(_room, X, x1, roof, flip);
                Cover(X, y0, x1, roof + Structures.RoofRise(X, x1, flip ? X : x1, flip) / 20 + 1);
                foreach (int tx in lean ? new[] { flip ? x1 : X } : new[] { X, x1 })
                {
                    int rise = Structures.RoofRise(X, x1, tx, flip);
                    Post(tx, y0, roof + rise / 20 - 1, rise % 20 + Structures.PlankBottom);
                }
            }

            internal void Brace(int tx0, int y0, int tx1, int y1)
            {
                Structures.Brace(_room, tx0 * 20 + 10, y0, tx1 * 20 + 10, y1);
                Cover(tx0, y0 / 20, tx1, y1 / 20);
            }

            internal void Cross(int a, int b, int y0, int y1)
            {
                Brace(a, y0, b, y1);
                Brace(b, y0, a, y1);
            }

            internal void Stakes(int a, int b, int ty, int h, int crenel = 0)
            {
                Structures.Stakes(_room, Mathf.Min(a, b), Mathf.Max(a, b), ty, h, crenel);
                CoverPx(Mathf.Min(a, b) * 20, ty * 20, (Mathf.Max(a, b) + 1) * 20, ty * 20 + h + 4);
            }

            internal void Chimney(float cx, int y0, int topTy)
            {
                int top = (topTy + 1) * 20;
                Structures.Chimney(_room, Mathf.RoundToInt(cx), y0, top);
                CoverPx(cx - 6f, y0, cx + 6f, top);
                Add("smoke", cx, top + 2, 20);
            }

            internal void Panel(int x0, int x1, int roof, int gaps = 0)
            {
                Structures.Back(_room, x0, Y, x1, roof - 1, 0, rx => roof * 20 + Structures.PlankBottom - 1, gaps);
                Cover(x0, Y, x1, roof);
            }

            private bool Surface(int tx, int ty)
            {
                Room.Tile.TerrainType t = _room.GetTile(tx, ty).Terrain;
                return t == Room.Tile.TerrainType.Floor || t == Room.Tile.TerrainType.Slope || (t == Room.Tile.TerrainType.Solid && FineGrid.For(_room).OrigTerrain(tx, ty) == t);
            }

            internal int Ground(int tx, int from, int maxDrop)
            {
                for (int ty = from; ty > from - maxDrop && ty >= 0; ty--)
                    if (_room.GetTile(tx, ty).Terrain != Room.Tile.TerrainType.Air) return Surface(tx, ty) ? ty : -1;
                return -1;
            }

            internal bool Free(int tx, int y0, int y1, List<BuildingItem> built)
            {
                var post = new RectInt(tx * 20, y0 * 20, 20, (y1 - y0 + 1) * 20);
                foreach (BuildingItem o in built)
                    if (o.Bounds.Overlaps(post)) return false;
                return !_room.GetTile(tx, y1).verticalBeam;
            }

            internal int Stand(int tx)
            {
                int ground = Ground(tx, Y + 2, 7);
                return ground < 0 ? Y : ground + 1;
            }

            internal bool Lands(int tx, int dir, int deckTy)
            {
                int nx = tx + dir;
                for (int ty = deckTy - 1; ty <= deckTy + 1; ty++)
                    if (Surface(nx, ty) && !_room.GetTile(nx, ty + 1).Solid) return true;
                return _room.GetTile(tx, deckTy - 1).verticalBeam || _room.GetTile(nx, deckTy).verticalBeam || _room.GetTile(nx, deckTy + 1).verticalBeam;
            }
        }

        internal static void Build(Room room, BuildingItem b, List<BuildingItem> built)
        {
            b.Decor.Clear();
            b.Anchors.Clear();
            b.Cells.Clear();
            b.Dangling.Clear();
            Structures.Begin(room, b.Cells);
            var c = new Ctx(room, b);
            int X = b.X, Y = b.Y, W = b.W, x1 = X + W - 1;
            int variant = b.Variant >= 0 ? b.Variant : LevelPixel.Hash(X * 31 + Y, room.game.GetStorySession?.saveState.seed ?? 0, 67) % Variants(b.Kind);
            switch (b.Kind)
            {
                case "stall":
                {
                    int cl = W >= 7 ? 3 : 2, dir = b.Flip ? -1 : 1, roof = Y + 4;
                    float top = Y * 20 + 20, rail = c.P((4 + cl) * 10f);
                    float lamp = roof * 20 + 8 + Structures.RoofRise(X, x1, c.T(1), b.Flip != (variant == 1));
                    if (variant == 2)
                    {
                        c.Panel(X, x1, roof);
                        c.Post(X, Y, roof - 1, Structures.PlankBottom);
                        c.Post(x1, Y, roof - 1, Structures.PlankBottom);
                        c.Deck(X, x1, roof);
                        lamp = roof * 20 + 6;
                    }
                    else if (variant == 3)
                    {
                        c.Post(X, Y, roof, freeTop: true);
                        c.Post(x1, Y, roof, freeTop: true);
                        c.Add("curtain", X * 20 + 10, (roof + 1) * 20 - 4, (W - 1) * 20);
                        lamp = (roof + 1) * 20 - 4;
                    }
                    else c.Shed(roof, variant == 1);
                    c.Counter(c.T(2), c.T(1 + cl), Y);
                    c.Add("sign", c.P(-7f), (Y + 3) * 20 + 6, 20, flip: b.Flip);
                    c.Add("hang", c.T(1) * 20 + 10, lamp, item: "Lantern");
                    c.Add("board", c.P((2 + cl) * 20 + 10f), Y * 20 + 84, 20);
                    c.Add("jar", c.P((2 + cl) * 20 - 6f), top, 20);
                    c.Add("rack", rail, top, cl * 20 + 4);
                    for (int k = 0; k < cl; k++) c.Ware(rail + (k - (cl - 1) * 0.5f) * 22f * dir, top + 36, Shop.Misc);
                    for (int k = 0; k < cl - 1; k++) c.Ware(c.P(54f + k * 24), top + 13, 0, true);
                    c.Anchor("counter", c.T(2 + cl), Y);
                    break;
                }
                case "emporium":
                {
                    int roof = Y + 5;
                    // 酋长房长厅净高只有 7 格，斜顶会穿进天花板
                    if (variant == 1)
                    {
                        c.Panel(X, x1, roof);
                        c.Post(X, Y, roof - 1, Structures.PlankBottom);
                        c.Post(x1, Y, roof - 1, Structures.PlankBottom);
                        c.Deck(X, x1, roof);
                    }
                    else c.Shed(roof);
                    c.Counter(c.T(2), c.T(4), Y);
                    c.Add("sign", c.P(-7f), (Y + 4) * 20 + 6, 20, 1, flip: b.Flip);
                    foreach (int tx in new[] { c.T(2), c.T(W - 3) })
                        c.Add("hang", tx * 20 + 10, roof * 20 + 8 + (variant == 1 ? 0 : Structures.RoofRise(X, x1, tx, b.Flip)), item: "Lantern");
                    c.Add("board", c.P(110f), Y * 20 + 84, 20);
                    c.Add("jar", c.P(94f), Y * 20 + 20, 20);
                    c.Anchor("counter", c.T(5), Y);
                    c.Anchor("guard", c.T(W - 2), Y);
                    break;
                }
                case "workshop":
                {
                    int hooks = W - 3, rw = (W - 4) * 20 - 4;
                    float top = Y * 20 + 20, rack = c.P(80f + (W - 4) * 10f);
                    if (variant == 1)
                    {
                        c.Post(X, Y, Y + 3, Structures.PlankBottom);
                        c.Post(x1, Y, Y + 3, Structures.PlankBottom);
                        c.Deck(X, x1, Y + 4);
                    }
                    else if (variant == 2) c.Shed(Y + 4, lean: true);
                    else if (variant == 3)
                    {
                        c.Panel(X, x1, Y + 4);
                        c.Post(X, Y, Y + 3, Structures.PlankBottom);
                        c.Ladder(x1, Y, Y + 4);
                        c.Deck(X, x1, Y + 4);
                        c.Stakes(X, x1 - 1, Y + 5, 16);
                        c.Shed(Y + 9, floor: Y + 5, open: true);
                        c.Heap(c.P(W * 10f), Y + 5, 2);
                    }
                    else c.Shed(Y + 4);
                    c.Chimney(c.P(2f), Y * 20 + 50, variant == 3 ? Y + 10 : Y + 6);
                    c.Add("hang", c.P(W * 20 - 10f), (Y + 4) * 20 - 6, item: "Lantern");
                    c.Furnace(c.P(11f), Y);
                    c.Add("furnace", c.P(20f), Y * 20 + 8, 20, flip: b.Flip);
                    c.Counter(c.T(2), c.T(3), Y);
                    c.Add("hang", c.P(56f), top + 10, 20, 1, flip: b.Flip);
                    if (W >= 6) c.Add("hang", c.P(60f), top + 13, 20, 1, flip: !b.Flip);
                    c.Heap(c.P(84f), Y, 0);
                    c.Add("rack", rack, Y * 20, rw);
                    for (int k = 0; k < hooks; k++) c.Ware(rack + (k - (hooks - 1) * 0.5f) * (rw - 6f) / (hooks - 1), Y * 20 + 36, Shop.Forge);
                    c.Anchor("work", c.T(1), Y);
                    break;
                }
                case "nest" when variant == 1 || variant == 2:
                {
                    int deck = variant == 1 ? Y + 7 : Y + 6, mid = Y + (deck - Y) / 2, a = c.T(0), e = c.T(W - 2);
                    c.PostUnder(a, Y, deck);
                    c.PostUnder(e, Y, deck);
                    c.Cross(a, e, Y * 20, mid * 20);
                    c.Cross(a, e, mid * 20, Structures.Under(deck));
                    c.Ladder(c.T(W - 1), Y, deck);
                    c.Deck(X, x1, deck);
                    c.Stakes(a, e, deck + 1, 26, 8);
                    if (variant == 2)
                    {
                        c.Shed(deck + 5, floor: deck + 1, open: true);
                        c.Add("hang", c.P(W * 10f), (deck + 5) * 20 + 8 + Structures.RoofRise(X, x1, Mathf.RoundToInt(c.P(W * 10f)) / 20, b.Flip), item: "Lantern");
                    }
                    else
                    {
                        c.Post(a, deck + 1, deck + 5, freeTop: true);
                        c.Add("banner", a * 20 + 10, (deck + 6) * 20 - 4, 44, 1, flip: b.Flip);
                        c.Add("post", c.P(W * 20 - 26f), (deck + 1) * 20, variant: 1, lit: true, flip: b.Flip);
                    }
                    c.Add("hang", c.P(W * 10f), (deck + 1) * 20 + 14, item: "Spear", variant: 1, flip: b.Flip);
                    c.Anchor("guard", a, deck + 1);
                    c.Anchor("guard", e, deck + 1);
                    break;
                }
                case "nest" when variant == 4:
                {
                    int deck = Y + 6, a0 = c.T(0), a1 = c.T(1), e0 = c.T(W - 3), e1 = c.T(W - 2);
                    foreach (int tx in new[] { a0, a1, e0, e1 }) c.PostUnder(tx, Y, deck);
                    c.Cross(a0, a1, Y * 20, (Y + 3) * 20);
                    c.Cross(a0, a1, (Y + 3) * 20, Structures.Under(deck));
                    c.Cross(e0, e1, Y * 20, (Y + 3) * 20);
                    c.Cross(e0, e1, (Y + 3) * 20, Structures.Under(deck));
                    c.Brace(a1, (deck - 2) * 20, a1 + (e0 > a1 ? 2 : -2), Structures.Under(deck));
                    c.Brace(e0, (deck - 2) * 20, e0 + (e0 > a1 ? -2 : 2), Structures.Under(deck));
                    c.Ladder(c.T(W - 1), Y, deck);
                    c.Deck(X, x1, deck);
                    c.Stakes(a0, e1, deck + 1, 26, 8);
                    c.Add("banner", c.P((W - 1) * 10f), deck * 20 + 8, 44, 1, flip: b.Flip);
                    c.Add("hang", c.P(W * 10f), (deck + 1) * 20 + 14, item: "Spear", variant: 1, flip: b.Flip);
                    c.Anchor("guard", a0, deck + 1);
                    c.Anchor("guard", e1, deck + 1);
                    break;
                }
                case "nest" when variant == 5:
                {
                    int deck = Y + 5;
                    foreach (int tx in new[] { X, x1 })
                    {
                        int top = deck + 1;
                        while (top < deck + 14 && !room.GetTile(tx, top).Solid && !room.GetTile(tx, top).verticalBeam) top++;
                        c.Post(tx, deck, top, lift: Structures.PlankBottom);
                    }
                    int floor = c.Ground(c.T(W - 1), deck - 1, 14);
                    if (floor >= 0) c.Ladder(c.T(W - 1), floor + 1, deck);
                    c.Deck(X, x1, deck);
                    c.Stakes(c.T(0), c.T(W - 2), deck + 1, 24, 8);
                    c.Add("hang", c.P(W * 10f), deck * 20 + 2, item: "Lantern");
                    c.Anchor("guard", c.T(0), deck + 1);
                    c.Anchor("guard", c.T(W - 2), deck + 1);
                    break;
                }
                case "nest":
                {
                    int deck = Y + 3;
                    c.PostUnder(c.T(0), Y, deck);
                    if (W >= 3) c.Brace(c.T(0), Y * 20, c.T(W - 2), Structures.Under(deck));
                    c.Ladder(c.T(W - 1), Y, deck);
                    c.Deck(X, x1, deck);
                    c.Rail(c.T(0), c.T(W - 2), deck + 1);
                    c.Add("post", c.P(6f), (deck + 1) * 20, variant: 1, lit: true, flip: b.Flip);
                    c.Add("hang", c.P(W * 10f), (deck + 1) * 20 + 14, item: "Spear", variant: 1, flip: b.Flip);
                    c.Anchor("guard", c.T(0), deck + 1);
                    c.Anchor("guard", c.T(W - 2), deck + 1);
                    break;
                }
                case "hut" when variant == 2 || variant == 7:
                {
                    int roof = Y + 4, doorAt = c.T(2);
                    int gaps = variant == 7 ? SlatGaps : 0;
                    c.Panel(X, Mathf.Min(doorAt - 1, x1), roof, gaps);
                    if (doorAt + 2 <= x1) c.Panel(doorAt + 2, x1, roof, gaps);
                    c.Post(c.T(0), Y, roof - 1, Structures.PlankBottom);
                    c.Ladder(c.T(W - 1), Y, roof);
                    c.Deck(X, x1, roof);
                    c.Rail(c.T(0), c.T(W - 2), roof + 1);
                    c.Add("hang", c.P(W * 20 - 50f), roof * 20 + 6, item: "Lantern");
                    break;
                }
                case "hut" when variant == 3:
                {
                    int top = Y + 4;
                    c.Post(X, Y, top, freeTop: true);
                    c.Post(x1, Y, top, freeTop: true);
                    c.Add("curtain", X * 20 + 10, (top + 1) * 20 - 4, (W - 1) * 20);
                    c.Heap(c.P(W * 10f), Y, 0);
                    c.Add("hang", c.P(30f), (top + 1) * 20 - 4, item: "Lantern");
                    break;
                }
                case "hut" when variant == 4:
                {
                    int deck = Y + 3, roof = deck + 5;
                    c.PostUnder(c.T(0), Y, deck);
                    c.PostUnder(c.T(W - 2), Y, deck);
                    c.Ladder(c.T(W - 1), Y, deck);
                    c.Deck(X - 1, x1 + 1, deck);
                    c.Shed(roof, floor: deck + 1);
                    c.Rail(X - 1, X - 1, deck + 1);
                    break;
                }
                case "hut" when variant == 5:
                    c.Shed(Y + 3, lean: true);
                    c.Add("hang", c.P(W * 10f), (Y + 3) * 20 + 6, item: "Lantern");
                    break;
                case "hut":
                {
                    c.Shed(Y + 4, gaps: variant == 6 ? SlatGaps : 0);
                    break;
                }
                case "yard":
                {
                    bool large = W >= 9;
                    int big = Mathf.Max(1, W / 4), small = Mathf.Max(2, W / 3), stock = CityDecor.ShowStage > 0 ? Settlement.MaxStock : Settlement.Stock(room);
                    for (int i = 0; i < big; i++) c.Heap(c.P((i + 0.5f) * W * 20 / big), Y, (large ? 2 : 1) + stock + (variant + i) % 3);
                    for (int i = 0; i < small; i++) c.Heap(c.P(26f + i * (W * 20 - 52f) / (small - 1)), Y, (variant + i * 2) % 3);
                    foreach (int end in large ? new[] { 0, W - 1 } : new[] { W - 1 })
                    {
                        int tx = c.T(end), ty = c.Stand(tx);
                        if (large) c.Add("post", tx * 20 + 10, ty * 20, variant: 1, lit: true, flip: end == 0 == b.Flip);
                    }
                    break;
                }
                case "rack":
                {
                    int rw = (Mathf.Min(W, 3) - 1) * 20 + 10, hooks = rw >= 50 ? 3 : 2;
                    float rack = c.P(rw / 2f + 5f);
                    c.Add("rack", rack, Y * 20, rw);
                    for (int k = 0; k < hooks; k++) c.Add("hang", rack + (k - (hooks - 1) * 0.5f) * (rw - 8f) / (hooks - 1), Y * 20 + 38, item: hooks == 3 && k == 1 ? "Lantern" : "Spear");
                    if (variant == 1 && W >= 4) c.Heap(c.P((W - 1) * 20f), Y, 0);
                    break;
                }
                case "flag":
                {
                    int pole = c.T(0), top = Y + (variant == 1 ? 7 : 6);
                    float side = b.Flip ? -1f : 1f;
                    c.Post(pole, Y, top, freeTop: true);
                    c.Add("banner", pole * 20 + 10 + 9f * side, (top + 1) * 20 - 4, variant == 1 ? 44 : 34, variant, flip: b.Flip);
                    if (variant == 1) c.Stakes(X, x1, Y, 10);
                    break;
                }
                case "rope":
                    c.Add("pearls", X * 20, Y * 20 + 10, W * 20);
                    break;
                case "lamp":
                {
                    c.Add("post", c.P(14f), Y * 20, variant: 1, lit: true, flip: b.Flip);
                    float foot = c.P(28f);
                    if (variant == 1 && c.Settle(ref foot, 8f, Y)) c.Add("bones", foot, Y * 20);
                    break;
                }
                case "plaza" when variant == 2:
                {
                    int deck = Y + 2;
                    c.PostUnder(c.T(0), Y, deck);
                    c.PostUnder(x1 - (c.T(0) == X ? 1 : W - 2), Y, deck);
                    c.Ladder(c.T(W - 1), Y, deck);
                    c.Deck(X, x1, deck);
                    c.Rail(c.T(0), c.T(W - 2), deck + 1);
                    c.Add("post", c.P(14f), (deck + 1) * 20, variant: 1, lit: true, flip: b.Flip);
                    break;
                }
                case "plaza" when variant == 1:
                {
                    int gap = Mathf.Min(4, W - 3), left = X + (W - gap) / 2 - 1, right = left + gap + 1;
                    int a = c.FirstFlat(X, 1, Y), e = c.FirstFlat(x1, -1, Y);
                    float fire = (left + right + 1) * 10;
                    c.Stakes(a, a + 1, Y, 14);
                    c.Stakes(e - 1, e, Y, 14);
                    if (c.Settle(ref fire, 14f, Y)) c.Add("brazier", fire, Y * 20);
                    c.Add("post", a * 20 + 14f, Y * 20, variant: 1, lit: true, flip: b.Flip);
                    c.Add("post", e * 20 + 6f, Y * 20, variant: 1, lit: true, flip: !b.Flip);
                    float bl = a * 20 + 44f, br = e * 20 - 24f;
                    if (c.Settle(ref bl, 8f, Y)) c.Add("bones", bl, Y * 20);
                    if (c.Settle(ref br, 8f, Y)) c.Add("bones", br, Y * 20);
                    break;
                }
                case "plaza":
                {
                    int gap = Mathf.Min(4, W - 3), left = X + (W - gap) / 2 - 1, right = left + gap + 1;
                    int find = LevelPixel.Hash(X * 31 + Y, Progression.Stages.Cycle(room.game), 61);
                    float mid = (left + right + 1) * 10 + find % 13 - 6;
                    int a = c.FirstFlat(X, 1, Y), e = c.FirstFlat(x1, -1, Y);
                    c.Stakes(a, a + 1, Y, 14);
                    c.Stakes(e - 1, e, Y, 14);
                    c.Add("post", a * 20 + 14f, Y * 20, variant: 1, lit: true, flip: b.Flip);
                    c.Add("post", e * 20 + 6f, Y * 20, variant: 1, lit: true, flip: !b.Flip);
                    if (find >= 128)
                    {
                        if (find % 2 == 0) c.Heap(mid, Y, find / 64 % 2);
                        else if (c.Settle(ref mid, 18f, Y))
                        {
                            c.Add("bones", mid - 10, Y * 20);
                            c.Add("bones", mid + 10, Y * 20);
                        }
                    }
                    break;
                }
                case "totem":
                {
                    int pole = c.T(W - 1);
                    float px = pole * 20 + 10, side = b.Flip ? -1f : 1f;
                    c.Post(pole, Y, Y + 6, freeTop: true);
                    int masks = Mathf.Clamp(CityDecor.For(room).Stage, 1, 3);
                    for (int i = 0; i < masks; i++) c.Add("hang", px + (i % 2 == 0 ? -12f : 12f) * side, (Y + 5) * 20 - i * 26, item: "VultureMask", variant: 2, flip: i % 2 == 0 == side > 0);
                    c.Add("banner", px + 9f * side, (Y + 7) * 20 - 4, 40, flip: b.Flip);
                    c.Add("bones", px - 6f * side, Y * 20);
                    break;
                }
                case "walkway":
                {
                    int deck = Y - 1;
                    for (int tx = X; tx <= x1; tx++)
                        if (room.GetTile(tx, deck - 1).verticalBeam && !room.GetTile(tx, deck).verticalBeam) c.Post(tx, deck, deck);
                    if (variant == 8)
                    {
                        int tx = b.Flip ? X + 2 : x1 - 2, ground = c.Ground(tx, deck - 1, 60);
                        if (ground >= 0) c.Ladder(tx, ground + 1, deck);
                        else b.Dangling.Add(tx);
                    }
                    for (int tx = X; ; tx += 3)
                    {
                        tx = Mathf.Min(tx, x1);
                        bool end = tx == X || tx == x1, hangs = variant == 8 || variant == 9 ? false : variant == 7 ? tx == (b.Flip ? X : x1) : end && !c.Lands(tx, tx == X ? -1 : 1, deck);
                        int ground = c.Ground(tx, deck - 1, hangs ? (variant == 7 ? 60 : 14) : 8);
                        if (hangs && ground >= 0)
                        {
                            bool through = room.GetTile(tx, ground).Terrain == Room.Tile.TerrainType.Floor && room.GetTile(tx, ground - 1).verticalBeam;
                            c.Ladder(tx, through ? ground : ground + 1, deck);
                        }
                        else if (hangs) b.Dangling.Add(tx);
                        else if (!end && ground >= 0 && ground < deck - 1 && c.Free(tx, ground + 1, deck - 1, built)) c.PostUnder(tx, ground + 1, deck);
                        if (tx == x1) break;
                    }
                    c.Deck(X, x1, deck);
                    c.Rail(X, x1, Y);
                    break;
                }
                case "beacon":
                {
                    int cx = X * 20 + W * 10, level = CityDecor.For(room).Stage;
                    Structures.Bowl(room, cx, Y, 48);
                    c.Add("brazier", cx, Y * 20, 240);
                    foreach (int tx in new[] { X, x1 })
                    {
                        c.Post(tx, Y, Y + 6, freeTop: true);
                        c.Add("banner", tx * 20 + 10, (Y + 7) * 20 - 4, 40, 1, flip: tx == x1);
                    }
                    if (level >= 2)
                    {
                        foreach (int tx in new[] { X, x1 })
                        {
                            float px = tx * 20 + 10, side = tx == X ? 1f : -1f;
                            for (int i = 0; i < 3; i++) c.Add("hang", px + side * 12f, (Y + 5) * 20 - i * 26, item: "VultureMask", variant: 2, flip: side < 0f);
                        }
                        c.Add("bones", c.P(44f), Y * 20);
                        c.Add("bones", c.P(W * 20 - 44f), Y * 20);
                    }
                    if (level >= 3)
                    {
                        int deck = Y - 1;
                        // 灯串外端拴在 LC_FINAL 巢和棚屋顶的短杆上，所以 beacon 要排在它们之后
                        foreach (int[] wing in new[] { new[] { X - 5, X - 1, X - 5, X + 1, X - 28 }, new[] { x1 + 1, x1 + 5, x1 + 5, x1 - 1, x1 + 21 } })
                        {
                            c.Brace(wing[3], (deck - 4) * 20, wing[2] + (wing[2] < X ? 1 : -1), Structures.Under(deck));
                            c.Deck(wing[0], wing[1], deck);
                            c.Rail(wing[0], wing[1], Y);
                            c.Add("brazier", wing[2] * 20 + 10, Y * 20);
                            c.Add("hang", (wing[0] + wing[1]) * 10 + 10, deck * 20, item: "Lantern");
                            int mast = wing[4], foot = c.Ground(mast, Y + 1, 10);
                            if (foot < 0) continue;
                            c.Post(mast, foot + 1, Y + 1, freeTop: true);
                            int near = (mast < X ? X - 5 : x1 + 6) * 20, far = mast * 20 + 10;
                            c.Add("pearls", Mathf.Min(near, far), Y * 20 + 20, Mathf.Abs(far - near));
                        }
                    }
                    break;
                }
            }
            b.Bounds = c.Bounds;
            Structures.End(room);
        }
    }
}
