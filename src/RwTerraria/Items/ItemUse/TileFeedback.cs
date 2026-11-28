using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 每房间一个的方块裂纹、粉尘与光标描边；须放在 Foreground 关卡图之后，否则被地形盖住。
    internal sealed class TileFeedback : CosmeticSprite
    {
        private const int CrackPool = 12, DustPool = 400, OutlineSprites = 6;

        private static readonly GameTable<Room, TileFeedback> Table = new GameTable<Room, TileFeedback>();

        private readonly FineGrid _grid;
        private readonly List<TerraDust> _dust = new List<TerraDust>();
        private readonly Stack<TerraDust> _free = new Stack<TerraDust>();
        private float _frameAcc;

        internal Vector2Int? SmartTarget;
        /// <summary>实际作用的小格范围（原生地形、中景墙按整格）。</summary>
        internal RectInt SmartBox;

        internal Vector2Int? Arrow;

        private TileFeedback(FineGrid grid) { _grid = grid; }

        internal void Shift(float dx)
        {
            var d = new Vector2(dx / TerraScale.Px, 0f);
            foreach (TerraDust t in _dust)
            {
                t.Position += d;
                t.LastPos += d;
                if (t.OwnerLastPos != Vector2.zero) t.OwnerLastPos += d;
            }
        }

        internal static TileFeedback For(Room room)
        {
            if (Table.TryGetValue(room, out TileFeedback f) && !f.slatedForDeletetion) return f;
            if (f != null) Table.Remove(room);
            f = new TileFeedback(FineGrid.For(room));
            Table.Add(room, f);
            room.AddObject(f);
            return f;
        }

        internal void SpawnDust(int sx, int sy, int type, int count)
        {
            Vector2 corner = new Vector2(sx * TerraTiles.Tile, (_grid.Height - 1 - sy) * TerraTiles.Tile);
            for (int k = 0; k < count; k++) NewDustDirect(corner, 16, 16, type);
        }

        internal TerraDust NewDustDirect(Vector2 pos, int w, int h, int type, float speedX = 0f, float speedY = 0f, int alpha = 0, Color color = default, float scale = 1f)
        {
            if (_dust.Count >= DustPool) return TerraDust.Dummy;
            TerraDust d = _free.Count > 0 ? _free.Pop() : new TerraDust();
            d.Init(pos, w, h, type, new Vector2(speedX, speedY), alpha, color, scale);
            _dust.Add(d);
            return d;
        }

        internal TerraDust NewDustPerfect(Vector2 pos, int type, Vector2? velocity = null, int alpha = 0, Color color = default, float scale = 1f)
        {
            TerraDust d = NewDustDirect(pos, 0, 0, type, 0f, 0f, alpha, color, scale);
            d.Position = d.LastPos = pos;
            if (velocity.HasValue) d.Velocity = velocity.Value;
            return d;
        }

        internal void NewDust(Vector2 pos, int w, int h, int type, Vector2 speed, int alpha = 0, float scale = 1f, bool noGravity = false, float speedMul = 1f)
        {
            TerraDust d = NewDustDirect(pos, w, h, type, speed.x, speed.y, alpha, default, scale);
            d.NoGravity = noGravity;
            d.Velocity *= speedMul;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            foreach (TerraDust d in _dust)
            {
                d.LastPos = d.Position;
                d.LastRot = d.Rotation;
            }
            System.Func<Vector2, bool> solid = SolidAround;
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
                for (int i = _dust.Count - 1; i >= 0; i--)
                {
                    TerraDust d = _dust[i];
                    if (d.Update(room, solid)) continue;
                    d.Active = false;
                    _dust.RemoveAt(i);
                    _free.Push(d);
                }
        }

        private bool SolidAround(Vector2 t)
        {
            var tiles = new TerraTiles(_grid);
            for (int i = Mathf.FloorToInt((t.x - 5f) / TerraTiles.Tile); i <= Mathf.FloorToInt((t.x + 5f) / TerraTiles.Tile); i++)
                for (int j = Mathf.FloorToInt((t.y - 5f) / TerraTiles.Tile); j <= Mathf.FloorToInt((t.y + 5f) / TerraTiles.Tile); j++)
                    if (tiles.Solid(i, j)) return true;
            return false;
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[CrackPool + DustPool + OutlineSprites];
            for (int i = 0; i < sLeaser.sprites.Length; i++)
                sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            for (int i = CrackPool; i < CrackPool + DustPool; i++) sLeaser.sprites[i].anchorX = sLeaser.sprites[i].anchorY = 0.5f;
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Foreground"));
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            DrawCracks(sLeaser, rCam, cam);
            DrawDust(sLeaser, rCam, timeStacker, cam);
            DrawOutline(sLeaser, rCam, cam);
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }

        // 黑线裂纹在雨世界地形上看不见，细线缩小又会被点采样丢掉，所以按 alpha 最大值缩小并改成白线
        private const int CrackPx = 10;
        private static FAtlas _cracks;

        private static FAtlasElement CrackElement(int col, int stage)
        {
            if (_cracks == null)
            {
                const string name = "rwterraria_tilecracks_10px";
                if (Futile.atlasManager.DoesContainAtlas(name)) _cracks = Futile.atlasManager.GetAtlasWithName(name);
                else
                {
                    Texture2D src = RwTerraria.Core.Textures.Load("Images/TileCracks");
                    if (src == null) return null;
                    Color32[] sp = src.GetPixels32();
                    int w = 6 * CrackPx, h = 4 * CrackPx;
                    var px = new Color32[w * h];
                    for (int c = 0; c < 6; c++)
                        for (int st = 0; st < 4; st++)
                            for (int oy = 0; oy < CrackPx; oy++)
                                for (int ox = 0; ox < CrackPx; ox++)
                                {
                                    byte a = 0;
                                    for (int y = oy * TerraTiles.Tile / CrackPx; y < (oy + 1) * TerraTiles.Tile / CrackPx; y++)
                                        for (int x = ox * TerraTiles.Tile / CrackPx; x < (ox + 1) * TerraTiles.Tile / CrackPx; x++)
                                        {
                                            // 源帧左上原点，Unity 贴图第 0 行在底部
                                            Color32 v = sp[(src.height - 1 - (st * 18 + y)) * src.width + c * 18 + x];
                                            if (v.a > a) a = v.a;
                                        }
                                    px[(h - 1 - (st * CrackPx + oy)) * w + c * CrackPx + ox] = new Color32(255, 255, 255, a);
                                }
                    var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                    t.SetPixels32(px);
                    t.Apply(false, false);
                    _cracks = Futile.atlasManager.LoadAtlasFromTexture(name, t, false);
                }
                for (int c = 0; c < 6; c++)
                    for (int st = 0; st < 4; st++)
                        CrackElements[c * 4 + st] = _cracks.CreateUnnamedElement(c * CrackPx, _cracks.textureSize.y - (st + 1) * CrackPx, CrackPx, CrackPx);
            }
            return CrackElements.TryGetValue(col * 4 + stage, out FAtlasElement e) ? e : null;
        }

        private static readonly Dictionary<int, FAtlasElement> CrackElements = new Dictionary<int, FAtlasElement>();

        private void DrawCracks(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, Vector2 cam)
        {
            int n = 0;
            foreach (TileDamage.Entry e in TileDamage.For(_grid).Entries)
            {
                if (n >= CrackPool) break;
                int pct = e.Damage * 100 / e.Target;
                if (pct < 20) continue;
                if (e.Beam ? !_grid.InTiles(e.X, e.Y) || !(room.Tiles[e.X, e.Y].verticalBeam || room.Tiles[e.X, e.Y].horizontalBeam) : !(_grid.Solid(e.X, e.Y) || e.Whole && _grid.NativeFloor(e.X >> 1, e.Y >> 1))) continue;
                int stage = pct >= 80 ? 3 : pct >= 60 ? 2 : pct >= 40 ? 1 : 0;
                int col = e.Beam ? 4 + e.CrackStyle / 2 : e.CrackStyle;
                FAtlasElement el = CrackElement(col, stage);
                if (el == null) break;
                FSprite sp = sLeaser.sprites[n++];
                sp.element = el;
                sp.isVisible = true;
                sp.scale = e.Whole ? 2f : 1f;
                Vector2 corner = e.Beam ? new Vector2(e.X * 20f + 5f, e.Y * 20f + 5f) : new Vector2(e.X * 10f, e.Y * 10f);
                sp.SetPosition(corner - cam);
                sp.color = TerraLight.Tint(room, rCam, corner + new Vector2(5f, 5f));
            }
            for (; n < CrackPool; n++) sLeaser.sprites[n].isVisible = false;
        }

        private void DrawDust(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 cam)
        {
            float roomH = _grid.Height * 10f;
            int n = 0;
            foreach (TerraDust d in _dust)
            {
                FSprite sp = sLeaser.sprites[CrackPool + n++];
                Vector2 t = Vector2.Lerp(d.LastPos, d.Position, timeStacker);
                Vector2 r = new Vector2(t.x * TerraScale.Px, roomH - t.y * TerraScale.Px);
                sp.SetPosition(r - cam);
                sp.rotation = Mathf.Lerp(d.LastRot, d.Rotation, timeStacker) * Mathf.Rad2Deg;
                if (d.Flat)
                {
                    sp.element = Futile.atlasManager.GetElementWithName("pixel");
                    sp.scaleX = sp.scaleY = Mathf.Max(1.5f, d.Scale * 3.5f);
                    Color fc = d.Color;
                    fc.a = d.Opacity;
                    sp.color = fc;
                    sp.isVisible = true;
                    continue;
                }
                string el = Core.Textures.Element("Images/Dust", new RectInt(10 * (d.Type % 100), d.FrameY + 30 * (d.Type / 100), 8, 8));
                if (el == null) { sp.isVisible = false; continue; }
                sp.element = Futile.atlasManager.GetElementWithName(el);
                sp.scale = d.Scale * TerraScale.Px;
                Color c = d.Glows ? Color.white : TerraLight.Tint(room, rCam, r);
                if (d.Color.a > 0f || d.Color.r + d.Color.g + d.Color.b > 0f) c = new Color(c.r * d.Color.r, c.g * d.Color.g, c.b * d.Color.b);
                c.a = d.Opacity;
                sp.color = c;
                sp.isVisible = true;
            }
            for (; n < DustPool; n++) sLeaser.sprites[CrackPool + n].isVisible = false;
        }

        private void DrawOutline(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, Vector2 cam)
        {
            int b = CrackPool + DustPool;
            if (!SmartTarget.HasValue || UI.TerraHud.HideUI)
            {
                for (int i = 0; i < OutlineSprites; i++) sLeaser.sprites[b + i].isVisible = false;
                return;
            }
            Vector2 o = new Vector2(SmartBox.x * 10f, SmartBox.y * 10f);
            float sw = SmartBox.width * 10f, sh = SmartBox.height * 10f, w = 2f * TerraScale.Px;
            Color l = TerraLight.Tint(room, rCam, o + new Vector2(sw, sh) * 0.5f);
            Rect(sLeaser.sprites[b], o, sw, sh, new Color(l.r, l.g * 0.9f, l.b * 0.1f, 0.6f), cam);
            Color edge = new Color(l.r, l.g * 0.95f, l.b * 0.3f, 1f);
            Rect(sLeaser.sprites[b + 1], o + new Vector2(-w, 0f), w, sh, edge, cam);
            Rect(sLeaser.sprites[b + 2], o + new Vector2(sw, 0f), w, sh, edge, cam);
            Rect(sLeaser.sprites[b + 3], o + new Vector2(0f, -w), sw, w, edge, cam);
            Rect(sLeaser.sprites[b + 4], o + new Vector2(0f, sh), sw, w, edge, cam);
            DrawArrow(sLeaser.sprites[b + 5], cam);
        }

        private static readonly Vector2Int[] ArrowDirs = { new Vector2Int(0, -1), new Vector2Int(1, -1), new Vector2Int(1, 0), new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(-1, 1), new Vector2Int(-1, 0), new Vector2Int(-1, -1) };

        private void DrawArrow(FSprite sp, Vector2 cam)
        {
            int n = Arrow.HasValue ? System.Array.IndexOf(ArrowDirs, Arrow.Value) : -1;
            Texture2D tex = n >= 0 ? RwTerraria.Core.Textures.Load("Images/UI/SmartCursorArrow") : null;
            string el = tex == null ? null : RwTerraria.Core.Textures.Element("Images/UI/SmartCursorArrow", new RectInt(n * (tex.width / 8), 0, tex.width / 8, tex.height));
            if (el == null) { sp.isVisible = false; return; }
            Vector2 dir = new Vector2(Arrow.Value.x, Arrow.Value.y);
            float bob = 2f - 2f * Mathf.Sin(Time.time / 0.9f % 1f * Mathf.PI);
            Vector2 t = new Vector2(SmartTarget.Value.x * TerraTiles.Tile, (_grid.Height - 1 - SmartTarget.Value.y) * TerraTiles.Tile) + dir * (n % 2 == 1 ? 16f : 20f) + dir * bob;
            sp.element = Futile.atlasManager.GetElementWithName(el);
            sp.SetAnchor(0f, 1f);
            sp.SetPosition(new Vector2(t.x * TerraScale.Px, _grid.Height * 10f - t.y * TerraScale.Px) - cam);
            sp.scaleX = sp.scaleY = TerraScale.Px;
            sp.rotation = 0f;
            sp.color = Color.white;
            sp.isVisible = true;
        }

        private static void Rect(FSprite sp, Vector2 corner, float w, float h, Color c, Vector2 cam)
        {
            sp.element = Futile.atlasManager.GetElementWithName("pixel");
            sp.SetPosition(corner - cam);
            sp.scaleX = w;
            sp.scaleY = h;
            sp.rotation = 0f;
            sp.color = c;
            sp.isVisible = true;
        }
    }
}
