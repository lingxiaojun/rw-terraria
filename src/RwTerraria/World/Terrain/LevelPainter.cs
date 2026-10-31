using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 切屏时拍下原图快照；改动只把受影响的格子重画进当前画面（原图的副本，首次改动时才建），再按格子行上传到显示的贴图。
    // 显示的贴图是 levelTexture，或 SBCameraScroll 的 RenderTexture（单屏或整房拼图；那时 levelTexture 按机位序号缓存，可能是别的房间的图）。
    internal static class LevelPainter
    {
        private class CamState
        {
            internal LevelSnapshot Snapshot;
            internal readonly HashSet<int> Dirty = new HashSet<int>();
            internal RenderTexture Shown;
            internal bool Pending;
            internal Color32[] Current;
            internal readonly HashSet<int> Painted = new HashSet<int>();
        }

        private static readonly ConditionalWeakTable<RoomCamera, CamState> States = new ConditionalWeakTable<RoomCamera, CamState>();
        private static readonly Color32[] Block = new Color32[400];

        internal static void Enable()
        {
            On.RoomCamera.ApplyPositionChange += RoomCamera_ApplyPositionChange;
            On.RoomCamera.DrawUpdate += RoomCamera_DrawUpdate;
            FineGrid.TileChanged += OnTileChanged;
            FineGrid.WallChanged += (g, sx, sy) => OnTileChanged(g, sx >> 1, sy >> 1);
            // 雨世界读 levelTexture、SBCameraScroll 读它缓存的原图，都看不到重画的格子：落在这些格子里改读我们画的像素，解码同原版。
            // 玩法钩子在会话开始时挂上，晚于 SBCameraScroll 在 OnModsInit 挂的同名钩子，所以总是先于它执行。
            On.RoomCamera.PixelColorAtCoordinate += (orig, self, coord) => Painted(self, coord) is Color32 c ? PaletteColor(self, c) : orig(self, coord);
            On.RoomCamera.DepthAtCoordinate += (orig, self, coord) => Painted(self, coord) is Color32 c ? LevelPixel.Depth(c) / 30f : orig(self, coord);
            On.RoomCamera.LitAtCoordinate += (orig, self, coord) =>
                Painted(self, coord) is Color32 c ? (LevelPixel.IsSky(c) ? null : (bool?)(c.r > 90)) : orig(self, coord);
        }

        private static Color32? Painted(RoomCamera cam, Vector2 coord) => ShownPixel(cam, Mathf.FloorToInt(coord.x), Mathf.FloorToInt(coord.y), true);

        private static Color PaletteColor(RoomCamera cam, Color32 c)
        {
            Texture2D pal = cam.paletteTexture;
            if (LevelPixel.IsSky(c)) return pal.GetPixel(0, 7);
            int n = c.r > 90 ? c.r - 90 : c.r, depth = (n - 1) % 30, group = n / 30;
            Color shade = Color.Lerp(pal.GetPixel(depth, group + 3), pal.GetPixel(depth, group), c.r > 90 ? 0f : 1f);
            return Color.Lerp(shade, pal.GetPixel(1, 7), depth * (1f - pal.GetPixel(9, 7).r) / 30f);
        }

        private static void RoomCamera_ApplyPositionChange(On.RoomCamera.orig_ApplyPositionChange orig, RoomCamera self)
        {
            orig(self);
            if (self.room == null || self.currentCameraPosition < 0) return;
            CamState st = States.GetOrCreateValue(self);
            st.Snapshot = null;
            st.Dirty.Clear();
            st.Painted.Clear();
            st.Shown = ShownTexture(self);
            st.Pending = st.Shown != null;
            if (st.Pending) return;
            Begin(st, new LevelSnapshot(self.room, Vector2Int.RoundToInt(self.room.cameraPositions[self.currentCameraPosition]), LevelSnapshot.ScreenW, LevelSnapshot.ScreenH, self.levelTexture.GetPixels32(), null)
                { Codes = TerraBake.CodesFor(self) });
            Flush(self, st);
        }

        private static void RoomCamera_DrawUpdate(On.RoomCamera.orig_DrawUpdate orig, RoomCamera self, float timeStacker, float timeSpeed)
        {
            orig(self, timeStacker, timeSpeed);
            if (!States.TryGetValue(self, out CamState st)) return;
            if (st.Pending) ShootShown(self, st);
            if (st.Dirty.Count > 0) Flush(self, st);
        }

        internal static Color32? ShownPixel(RoomCamera cam, int rx, int ry, bool paintedOnly = false)
        {
            if (!States.TryGetValue(cam, out CamState st) || !(st.Snapshot is LevelSnapshot s) || s.Room != cam.room || !s.InImage(rx, ry)) return null;
            if (paintedOnly)
            {
                FineGrid grid = FineGrid.For(cam.room);
                int tx = rx / 20, ty = ry / 20;
                if (rx < 0 || ry < 0 || !grid.InTiles(tx, ty) || !st.Painted.Contains(grid.Index(tx, ty))) return null;
            }
            return (st.Current ?? s.Pixels)[(ry - s.CamY) * s.W + rx - s.CamX];
        }

        private static RenderTexture ShownTexture(RoomCamera cam) => cam.levelGraphic?._atlas?.texture as RenderTexture;

        private static void ShootShown(RoomCamera cam, CamState st)
        {
            st.Pending = false;
            Room room = cam.room;
            RenderTexture rt = ShownTexture(cam);
            if (room == null || rt == null || cam.currentCameraPosition < 0) return;
            st.Shown = rt;
            RenderTexture prev = RenderTexture.active;
            var read = new Texture2D(rt.width, rt.height, TextureFormat.ARGB32, false);
            RenderTexture.active = rt;
            read.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0, false);
            RenderTexture.active = prev;
            Color32[] px = read.GetPixels32();
            Vector2Int origin = Vector2Int.RoundToInt(room.cameraPositions[cam.currentCameraPosition]);
            List<Vector2Int> screens = null;
            if (rt.width != LevelSnapshot.ScreenW || rt.height != LevelSnapshot.ScreenH)
            {
                screens = SbcsScreens(room, out origin);
                if (ClearUncovered(px, rt.width, rt.height, screens))
                {
                    read.SetPixels32(px);
                    read.Apply(false);
                    Graphics.CopyTexture(read, rt);
                }
            }
            Object.Destroy(read);
            Begin(st, new LevelSnapshot(room, origin, rt.width, rt.height, px, screens) { Codes = TerraBake.CodesFor(cam) });
        }

        private static void Begin(CamState st, LevelSnapshot s)
        {
            st.Snapshot = s;
            st.Current = null;
            Decorations.Prepare(FineGrid.For(s.Room), s);
            MarkEdited(st, s.Room);
        }

        // 照抄 SBCameraScroll 的拼图规则：剔除坐标绝对值超过 20000 的机位，原点为其余机位的最小值截断取整，各屏放在 (int)(机位 - 原点)
        private static List<Vector2Int> SbcsScreens(Room room, out Vector2Int origin)
        {
            var valid = new List<Vector2>();
            foreach (Vector2 c in room.cameraPositions)
                if (Mathf.Abs(c.x) <= 20000f && Mathf.Abs(c.y) <= 20000f) valid.Add(c);
            Vector2 min = valid.Count > 0 ? valid[0] : room.cameraPositions[0];
            foreach (Vector2 c in valid) min = Vector2.Min(min, c);
            origin = new Vector2Int((int)min.x, (int)min.y);
            var screens = new List<Vector2Int>();
            foreach (Vector2 c in valid) screens.Add(new Vector2Int((int)(c.x - origin.x), (int)(c.y - origin.y)));
            return screens;
        }

        // 拼图里没有机位覆盖的缺角（L 形房间），SBCameraScroll 只在图换尺寸时清成 (1,0,0)，否则留着上一间的图；补清并写回，免得显示和取样到旧图
        private static bool ClearUncovered(Color32[] px, int w, int h, List<Vector2Int> screens)
        {
            var cuts = new SortedSet<int> { 0, h };
            foreach (Vector2Int c in screens)
            {
                cuts.Add(Mathf.Clamp(c.y, 0, h));
                cuts.Add(Mathf.Clamp(c.y + LevelSnapshot.ScreenH, 0, h));
            }
            var covered = new bool[w];
            bool changed = false;
            int y0 = 0;
            foreach (int y1 in cuts)
            {
                if (y1 <= y0) continue;
                System.Array.Clear(covered, 0, w);
                foreach (Vector2Int c in screens)
                    if (c.y <= y0 && y0 < c.y + LevelSnapshot.ScreenH)
                        for (int x = Mathf.Max(c.x, 0); x < Mathf.Min(c.x + LevelSnapshot.ScreenW, w); x++) covered[x] = true;
                for (int x = 0; x < w; x++)
                    if (!covered[x])
                        for (int y = y0; y < y1; y++)
                        {
                            Color32 p = px[y * w + x];
                            if (p.r == 1 && p.g == 0 && p.b == 0) continue;
                            px[y * w + x] = new Color32(1, 0, 0, 255);
                            changed = true;
                        }
                y0 = y1;
            }
            return changed;
        }

        private static void MarkEdited(CamState st, Room room)
        {
            FineGrid grid = FineGrid.For(room);
            foreach (int i in grid.EditedTiles) MarkAround(st, grid, i % grid.TilesW, i / grid.TilesW);
            foreach (int k in grid.Walls.Keys) MarkAround(st, grid, k % grid.Width >> 1, k / grid.Width >> 1);
        }

        private static void OnTileChanged(FineGrid grid, int tx, int ty)
        {
            foreach (RoomCamera cam in grid.Room.game.cameras)
                if (cam.room == grid.Room && States.TryGetValue(cam, out CamState st) && st.Snapshot?.Room == grid.Room)
                    MarkAround(st, grid, tx, ty);
        }

        private static void MarkAround(CamState st, FineGrid grid, int tx, int ty)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (grid.InTiles(tx + dx, ty + dy)) st.Dirty.Add(grid.Index(tx + dx, ty + dy));
        }

        private static void Flush(RoomCamera cam, CamState st)
        {
            LevelSnapshot s = st.Snapshot;
            if (s == null || s.Room != cam.room) { st.Dirty.Clear(); return; }
            FineGrid grid = FineGrid.For(s.Room);
            Decorations.Update(grid, s, st.Dirty);
            var rows = new Dictionary<int, RectInt>();
            foreach (int i in st.Dirty)
            {
                RectInt r = PaintTile(grid, s, st, i % grid.TilesW, i / grid.TilesW);
                if (r.width <= 0) continue;
                int ty = i / grid.TilesW;
                if (rows.TryGetValue(ty, out RectInt u)) r.SetMinMax(Vector2Int.Min(r.min, u.min), Vector2Int.Max(r.max, u.max));
                rows[ty] = r;
            }
            st.Dirty.Clear();
            if (rows.Count == 0) return;
            Texture2D upload = null;
            if (st.Shown != null)
            {
                int maxW = 0;
                foreach (RectInt r in rows.Values) maxW = Mathf.Max(maxW, r.width);
                upload = new Texture2D(maxW, 20, TextureFormat.ARGB32, false);
            }
            foreach (RectInt r in rows.Values)
            {
                var px = new Color32[r.width * r.height];
                for (int y = 0; y < r.height; y++) System.Array.Copy(st.Current, (r.y + y) * s.W + r.x, px, y * r.width, r.width);
                if (upload == null) cam.levelTexture.SetPixels32(r.x, r.y, r.width, r.height, px);
                else
                {
                    upload.SetPixels32(0, 0, r.width, r.height, px);
                    upload.Apply(false);
                    Graphics.CopyTexture(upload, 0, 0, 0, 0, r.width, r.height, st.Shown, 0, 0, r.x, r.y);
                }
            }
            if (upload == null) cam.levelTexture.Apply(false);
            else Object.Destroy(upload);
            // 雪图由关卡图生成，雨世界只在切屏时重算
            if (cam.room.snow) cam.snowChange = true;
        }

        private static RectInt PaintTile(FineGrid grid, LevelSnapshot s, CamState st, int tx, int ty)
        {
            int x0 = tx * 20 - s.CamX, y0 = ty * 20 - s.CamY;
            int cx0 = Mathf.Max(x0, 0), cy0 = Mathf.Max(y0, 0), cx1 = Mathf.Min(x0 + 20, s.W), cy1 = Mathf.Min(y0 + 20, s.WritableH);
            if (cx0 >= cx1 || cy0 >= cy1) return default;
            if (st.Current == null) st.Current = (Color32[])s.Pixels.Clone();
            TileArt.Paint(grid, s, tx, ty, Block);
            if (s.PaletteRows != null)
                foreach (Vector3Int r in s.PaletteRows)
                    if (r.z >= y0 && r.z < y0 + 20)
                        for (int x = Mathf.Max(x0, r.x); x < Mathf.Min(x0 + 20, r.y); x++) Block[(r.z - y0) * 20 + x - x0] = s.Pixels[r.z * s.W + x];
            for (int y = cy0; y < cy1; y++)
                System.Array.Copy(Block, (y - y0) * 20 + cx0 - x0, st.Current, y * s.W + cx0, cx1 - cx0);
            st.Painted.Add(grid.Index(tx, ty));
            return new RectInt(cx0, cy0, cx1 - cx0, cy1 - cy0);
        }
    }
}
