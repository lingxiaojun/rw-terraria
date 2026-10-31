using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 每房间一个：方块裂纹、泰拉粉尘、智能光标描边。须放在 Foreground 关卡图之后，否则被实心地形盖住。粉尘为泰拉 px（y 向下）。
    /// </summary>
    internal sealed class TileFeedback : CosmeticSprite
    {
        private const int CrackPool = 12, DustPool = 400, OutlineSprites = 5;

        private static readonly ConditionalWeakTable<Room, TileFeedback> Table = new ConditionalWeakTable<Room, TileFeedback>();

        private readonly FineGrid _grid;
        private readonly List<TerraDust> _dust = new List<TerraDust>();
        private readonly Stack<TerraDust> _free = new Stack<TerraDust>();
        private float _frameAcc;

        /// <summary>细网格坐标；null 时不画描边。</summary>
        internal Vector2Int? SmartTarget;

        private TileFeedback(FineGrid grid) { _grid = grid; }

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
            Vector2 corner = new Vector2(sx * 16f, (_grid.Height - 1 - sy) * 16f);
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

        /// <summary>泰拉 px，y 向下；speedMul 在随机速度加上 speed 之后再乘。</summary>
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
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
                for (int i = _dust.Count - 1; i >= 0; i--)
                {
                    TerraDust d = _dust[i];
                    if (d.Update(room, SolidAround)) continue;
                    d.Active = false;
                    _dust.RemoveAt(i);
                    _free.Push(d);
                }
        }

        private bool SolidAround(Vector2 t)
        {
            var tiles = new TerraTiles(_grid);
            for (int i = Mathf.FloorToInt((t.x - 5f) / 16f); i <= Mathf.FloorToInt((t.x + 5f) / 16f); i++)
                for (int j = Mathf.FloorToInt((t.y - 5f) / 16f); j <= Mathf.FloorToInt((t.y + 5f) / 16f); j++)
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

        // 黑线裂纹在近乎全黑的雨世界地形上看不见，缩到 10 px 时细线会被点采样丢掉：
        // 所以按 alpha 最大值缩小并改成白线，再按光照着色。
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
                                    for (int y = oy * 16 / CrackPx; y < (oy + 1) * 16 / CrackPx; y++)
                                        for (int x = ox * 16 / CrackPx; x < (ox + 1) * 16 / CrackPx; x++)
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
                int pct = e.Beam ? e.Damage * 100 / Core.ContentDb.Int(Core.ContentDb.Game, "poleLife", 100) : e.Damage;
                if (pct < 20) continue;
                if (e.Beam ? !_grid.InTiles(e.X, e.Y) || !(room.Tiles[e.X, e.Y].verticalBeam || room.Tiles[e.X, e.Y].horizontalBeam) : !_grid.Solid(e.X, e.Y)) continue;
                int stage = pct >= 80 ? 3 : pct >= 60 ? 2 : pct >= 40 ? 1 : 0;
                int col = e.Beam ? 4 + e.CrackStyle / 2 : e.CrackStyle;
                FAtlasElement el = CrackElement(col, stage);
                if (el == null) break;
                FSprite sp = sLeaser.sprites[n++];
                sp.element = el;
                sp.isVisible = true;
                sp.scale = 1f;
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
                string el = Core.Textures.Element("Images/Dust", new RectInt(10 * (d.Type % 100), d.FrameY + 30 * (d.Type / 100), 8, 8));
                if (el == null) break;
                FSprite sp = sLeaser.sprites[CrackPool + n++];
                sp.element = Futile.atlasManager.GetElementWithName(el);
                Vector2 t = Vector2.Lerp(d.LastPos, d.Position, timeStacker);
                Vector2 r = new Vector2(t.x * TerraScale.Px, roomH - t.y * TerraScale.Px);
                sp.SetPosition(r - cam);
                sp.scale = d.Scale * TerraScale.Px;
                sp.rotation = Mathf.Lerp(d.LastRot, d.Rotation, timeStacker) * Mathf.Rad2Deg;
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
            if (!SmartTarget.HasValue)
            {
                for (int i = 0; i < OutlineSprites; i++) sLeaser.sprites[b + i].isVisible = false;
                return;
            }
            Vector2 o = new Vector2(SmartTarget.Value.x * 10f, SmartTarget.Value.y * 10f);
            Color l = TerraLight.Tint(room, rCam, o + new Vector2(5f, 5f));
            const float s = 10f, w = 2f * TerraScale.Px;
            Rect(sLeaser.sprites[b], o, s, s, new Color(l.r, l.g * 0.9f, l.b * 0.1f, 0.6f), cam);
            Color edge = new Color(l.r, l.g * 0.95f, l.b * 0.3f, 1f);
            Rect(sLeaser.sprites[b + 1], o + new Vector2(-w, 0f), w, s, edge, cam);
            Rect(sLeaser.sprites[b + 2], o + new Vector2(s, 0f), w, s, edge, cam);
            Rect(sLeaser.sprites[b + 3], o + new Vector2(0f, -w), s, w, edge, cam);
            Rect(sLeaser.sprites[b + 4], o + new Vector2(0f, s), s, w, edge, cam);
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
