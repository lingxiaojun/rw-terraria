using System.Collections.Generic;
using RWCustom;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 切屏时拍原图快照，改动只把受影响的格子重画后上传到显示贴图。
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
            internal Texture2D DecalView;
            internal Color32[] CurrentBuf, DecalBuf;
            internal Texture2D SpareDecal;
        }

        private static readonly GameTable<RoomCamera, CamState> States = new GameTable<RoomCamera, CamState>();

        internal static System.Func<Room, ICollection<int>> Uncolored;
        private static readonly Color32[] Block = new Color32[400];

        internal static void Enable()
        {
            On.RoomCamera.ApplyPositionChange += RoomCamera_ApplyPositionChange;
            On.RoomCamera.DrawUpdate += RoomCamera_DrawUpdate;
            FineGrid.TileChanged += OnTileChanged;
            FineGrid.WallChanged += (g, sx, sy) => OnTileChanged(g, sx >> 1, sy >> 1);
            // 雨世界与 SBCameraScroll 改读我们画的像素；本钩子挂得晚于 SBCameraScroll，所以先于它执行。
            On.RoomCamera.PixelColorAtCoordinate += (orig, self, coord) => Painted(self, coord) is Color32 c ? PaletteColor(self, c) : orig(self, coord);
            On.RoomCamera.DepthAtCoordinate += (orig, self, coord) => Painted(self, coord) is Color32 c ? LevelPixel.Depth(c) / 30f : orig(self, coord);
            On.RoomCamera.LitAtCoordinate += (orig, self, coord) =>
                Painted(self, coord) is Color32 c ? (LevelPixel.IsSky(c) ? null : (bool?)(c.r > 90)) : orig(self, coord);
            // 贴花着色器按 _LevelTex 深度决定印不印，所以每张贴花材质改读 DecalView。
            On.Futile.LateUpdate += (orig, self) =>
            {
                orig(self);
                if (!(Custom.rainWorld?.processManager?.currentMainLoop is RainWorldGame game)) return;
                foreach (RoomCamera cam in game.cameras)
                {
                    Texture level = States.TryGetValue(cam, out CamState st) && st.DecalView != null ? st.DecalView : Shader.GetGlobalTexture(RainWorld.ShadPropLevelTex);
                    foreach (RoomCamera.SpriteLeaser l in cam.spriteLeasers)
                        if (l.drawableObject is CustomDecal) l.sprites[0]._renderLayer?._material.SetTexture(RainWorld.ShadPropLevelTex, level);
                }
            };
        }

        private static Color32? Painted(RoomCamera cam, Vector2 coord) => ShownPixel(cam, Mathf.FloorToInt(coord.x), Mathf.FloorToInt(coord.y), true);

        internal static Color Displayed(RoomCamera cam, Color32 c) => PaletteColor(cam, c);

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
            if (st.DecalView != null) { Object.Destroy(st.SpareDecal); st.SpareDecal = st.DecalView; }
            st.DecalView = null;
            Decorations.Prepare(FineGrid.For(s.Room), s);
            MarkEdited(st, s.Room);
            s.Restoring = st.Dirty.Count > 0;
        }

        // 须与 SBCameraScroll 的拼图规则一致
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

        // SBCameraScroll 不清拼图里没有机位覆盖的缺角，会留着上一间的图。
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
            foreach (int i in grid.EditedTiles)
                if (grid.Reshaped(i)) MarkAround(st, grid, i % grid.TilesW, i / grid.TilesW);
                else st.Dirty.Add(i);
            foreach (int k in grid.Walls.Keys) MarkAround(st, grid, k % grid.Width >> 1, k / grid.Width >> 1);
            foreach (int i in Uncolored?.Invoke(room) ?? new int[0]) st.Dirty.Add(i);
            var shadowFrom = new HashSet<int>();
            foreach (int k in grid.Placed.Keys)
            {
                int t = grid.Index(k % grid.Width >> 1, k / grid.Width >> 1);
                if (grid.OrigSolid(k % grid.Width, k / grid.Width)) st.Dirty.Add(t);
                if (shadowFrom.Add(t)) MarkShadow(st, grid, t % grid.TilesW, t / grid.TilesW);
            }
        }

        private static void OnTileChanged(FineGrid grid, int tx, int ty)
        {
            foreach (RoomCamera cam in grid.Room.game.cameras)
                if (cam.room == grid.Room && States.TryGetValue(cam, out CamState st) && st.Snapshot?.Room == grid.Room)
                {
                    MarkAround(st, grid, tx, ty);
                    MarkShadow(st, grid, tx, ty);
                }
        }

        internal static void Repaint(Room room, IEnumerable<int> tiles)
        {
            foreach (RoomCamera cam in room.game.cameras)
                if (cam.room == room && States.TryGetValue(cam, out CamState st) && st.Snapshot?.Room == room) st.Dirty.UnionWith(tiles);
        }

        private static void MarkShadow(CamState st, FineGrid grid, int tx, int ty)
        {
            Vector2 away = -LevelSnapshot.ToLight(grid.Room);
            int reach = LevelSnapshot.ShadowReach(grid.Room);
            for (int d = 10; d <= reach + 20; d += 10)
                MarkAround(st, grid, Mathf.FloorToInt((tx * 20 + 10 + away.x * d) / 20f), Mathf.FloorToInt((ty * 20 + 10 + away.y * d) / 20f));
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
            s.Restoring = false;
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
            if (st.DecalView == null) st.DecalView = NewDecalView(grid, s, st);
            int maxW = 0;
            foreach (RectInt r in rows.Values) maxW = Mathf.Max(maxW, r.width);
            var upload = new Texture2D(maxW, 20, TextureFormat.ARGB32, false);
            foreach (RectInt r in rows.Values)
            {
                var px = new Color32[r.width * r.height];
                for (int y = 0; y < r.height; y++) System.Array.Copy(st.Current, (r.y + y) * s.W + r.x, px, y * r.width, r.width);
                if (st.Shown == null) cam.levelTexture.SetPixels32(r.x, r.y, r.width, r.height, px);
                else Upload(upload, px, r, st.Shown);
                HideDecals(grid, s, r, px);
                Upload(upload, px, r, st.DecalView);
            }
            if (st.Shown == null) cam.levelTexture.Apply(false);
            Object.Destroy(upload);
            // 雪图由关卡图生成，雨世界只在切屏时重算
            if (cam.room.snow) cam.snowChange = true;
        }

        private static void Upload(Texture2D via, Color32[] px, RectInt r, Texture to)
        {
            via.SetPixels32(0, 0, r.width, r.height, px);
            via.Apply(false);
            Graphics.CopyTexture(via, 0, 0, 0, 0, r.width, r.height, to, 0, 0, r.x, r.y);
        }

        private static Texture2D NewDecalView(FineGrid grid, LevelSnapshot s, CamState st)
        {
            Texture2D view = st.SpareDecal;
            st.SpareDecal = null;
            if (view == null || view.width != s.W || view.height != s.H)
            {
                Object.Destroy(view);
                view = new Texture2D(s.W, s.H, TextureFormat.ARGB32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            Color32[] px = Copy(st.Current, ref st.DecalBuf);
            HideDecals(grid, s, new RectInt(0, 0, s.W, s.H), px);
            view.SetPixels32(px);
            view.Apply(false);
            return view;
        }

        private static void HideDecals(FineGrid grid, LevelSnapshot s, RectInt r, Color32[] px)
        {
            City.Structures.HideFromDecals(grid, s, r, px);
            Decorations.HideDecals(grid, s, r, px);
        }

        private static Color32[] Copy(Color32[] from, ref Color32[] into)
        {
            if (into == null || into.Length != from.Length) into = new Color32[from.Length];
            System.Array.Copy(from, into, from.Length);
            return into;
        }

        private static RectInt PaintTile(FineGrid grid, LevelSnapshot s, CamState st, int tx, int ty)
        {
            int x0 = tx * 20 - s.CamX, y0 = ty * 20 - s.CamY;
            int cx0 = Mathf.Max(x0, 0), cy0 = Mathf.Max(y0, 0), cx1 = Mathf.Min(x0 + 20, s.W), cy1 = Mathf.Min(y0 + 20, s.WritableH);
            if (cx0 >= cx1 || cy0 >= cy1) return default;
            if (st.Current == null) st.Current = Copy(s.Pixels, ref st.CurrentBuf);
            TileArt.Paint(grid, s, tx, ty, Block);
            if (Uncolored?.Invoke(grid.Room)?.Contains(grid.Index(tx, ty)) == true)
                for (int k = 0; k < Block.Length; k++)
                    if (Block[k].g % 4 == 2 && !LevelPixel.IsSky(Block[k])) { Block[k].g -= 2; Block[k].b = 0; }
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
