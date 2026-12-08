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
            internal Decorations.Owners SpareOwners;
            // 已画好、还没上传到显示贴图的行
            internal readonly Dictionary<int, RectInt> Rows = new Dictionary<int, RectInt>();
            // 以下只用于预画；Redo 是换房后调色板变了要重画的格
            internal CamState Next;
            internal readonly List<int> Queue = new List<int>();
            internal readonly HashSet<int> Redo = new HashSet<int>();
            internal bool Restored;
            internal int DecalY = -1;
        }

        private const double StageMs = 3.0, PipeStageMs = 4.0;
        private const int DecalBand = 40;
        private static Color32[] _band;

        private static readonly GameTable<RoomCamera, CamState> States = new GameTable<RoomCamera, CamState>();

        internal static System.Func<Room, ICollection<int>> Uncolored;
        private static readonly Color32[] Block = new Color32[400];

        internal static void Enable()
        {
            On.RoomCamera.ApplyPositionChange += RoomCamera_ApplyPositionChange;
            On.RoomCamera.DrawUpdate += RoomCamera_DrawUpdate;
            On.RoomCamera.Update += (orig, self) =>
            {
                orig(self);
                Stage(self);
            };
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
            st.SpareOwners = Decorations.Finished(st.Snapshot) ?? st.SpareOwners;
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
            if (st.Pending)
            {
                ShootShown(self, st);
                States.TryGetValue(self, out st);
            }
            if (st.Dirty.Count > 0 || st.Rows.Count > 0) Flush(self, st);
            Stage(self);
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
            Vector2Int origin = Vector2Int.RoundToInt(room.cameraPositions[cam.currentCameraPosition]);
            List<Vector2Int> screens = null;
            bool full = rt.width != LevelSnapshot.ScreenW || rt.height != LevelSnapshot.ScreenH;
            if (full) screens = SbcsScreens(room, out origin);
            Color32[] px = LevelPreload.Composite(room, rt.width, rt.height);
            LevelPreload.Release(room);
            CamState next = st.Next;
            LevelSnapshot staged = next?.Snapshot;
            if (staged?.Room == room && staged.W == rt.width && staged.H == rt.height && (staged.PaletteRows != null) == full)
            {
                Adopt(cam, st, next, rt);
                return;
            }
            if (px == null)
            {
                RenderTexture prev = RenderTexture.active;
                var read = new Texture2D(rt.width, rt.height, TextureFormat.ARGB32, false);
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0, false);
                RenderTexture.active = prev;
                px = read.GetPixels32();
                if (full && ClearUncovered(px, rt.width, rt.height, screens))
                {
                    read.SetPixels32(px);
                    read.Apply(false);
                    Graphics.CopyTexture(read, rt);
                }
                Object.Destroy(read);
            }
            Begin(st, new LevelSnapshot(room, origin, rt.width, rt.height, px, screens) { Codes = TerraBake.CodesFor(cam) });
        }

        // 换房：预画好的状态接替当前状态，旧状态留作下次预画
        private static void Adopt(RoomCamera cam, CamState st, CamState next, RenderTexture rt)
        {
            States.Remove(cam);
            States.Add(cam, next);
            next.Next = st;
            st.Next = null;
            next.Shown = rt;
            next.Pending = false;
            TerraBake.Codes codes = TerraBake.CodesFor(cam);
            if (!next.Snapshot.Codes.Matches(codes)) next.Dirty.UnionWith(next.Redo);
            next.Snapshot.Codes = codes;
            next.Dirty.UnionWith(next.Queue);
            next.Queue.Clear();
            next.Redo.Clear();
            next.Snapshot.Restoring = next.Dirty.Count > 0;
        }

        // 预画新房间：每拍限时画一段
        private static void Stage(RoomCamera cam)
        {
            Room room = LevelPreload.Upcoming;
            if (room == null || room == cam.room || !States.TryGetValue(cam, out CamState st)) return;
            CamState n = st.Next ?? (st.Next = new CamState());
            LevelSnapshot s = n.Snapshot;
            if (s?.Room != room)
            {
                if (!Layout(cam, room, out Vector2Int origin, out List<Vector2Int> screens, out int w, out int h) || !(LevelPreload.Composite(room, w, h) is Color32[] px)) return;
                n.Dirty.Clear(); n.Painted.Clear(); n.Rows.Clear(); n.Queue.Clear(); n.Redo.Clear();
                n.Restored = false;
                n.SpareOwners = Decorations.Finished(n.Snapshot) ?? n.SpareOwners;
                Begin(n, new LevelSnapshot(room, origin, w, h, px, screens) { Codes = TerraBake.Predict(room) });
                n.Restored = n.Dirty.Count == 0;
                return;
            }
            if (n.Restored && n.Queue.Count == 0 && (n.DecalView != null || n.Current == null) || !s.DecorOwners.IsCompleted || !s.LightReady) return;
            FineGrid grid = FineGrid.For(room);
            if (!n.Restored)
            {
                Decorations.Update(grid, s, n.Dirty);
                n.Queue.AddRange(n.Dirty);
                n.Dirty.Clear();
                n.Restored = true;
                return;
            }
            double budget = cam.followAbstractCreature?.realizedCreature is Player p && p.inShortcut ? PipeStageMs : StageMs;
            long end = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(budget * System.Diagnostics.Stopwatch.Frequency / 1000);
            while (n.Queue.Count > 0 && System.Diagnostics.Stopwatch.GetTimestamp() < end)
            {
                int i = n.Queue[n.Queue.Count - 1];
                n.Queue.RemoveAt(n.Queue.Count - 1);
                s.Codes.Asked = false;
                AddRow(n.Rows, i / grid.TilesW, PaintTile(grid, s, n, i % grid.TilesW, i / grid.TilesW));
                if (s.Codes.Asked) n.Redo.Add(i);
            }
            if (n.Queue.Count == 0 && n.DecalView == null && n.Current != null) BuildDecal(grid, s, n, end);
        }

        private static Room _waitFor;
        private static float _waitSince;

        /// <summary>新房间预画完才可换镜头，最多等 1 秒。</summary>
        internal static bool Prepared(Room room)
        {
            if (room != _waitFor) { _waitFor = room; _waitSince = Time.realtimeSinceStartup; }
            bool late = Time.realtimeSinceStartup - _waitSince >= 1f;
            if (!late && Staging(room)) return false;
            if (late) Core.Log.Info("level prepaint: stopped waiting for " + room.abstractRoom.name);
            _waitFor = null;
            return true;
        }

        private static bool Staging(Room room)
        {
            RoomCamera cam = room.game.cameras[0];
            if (LevelPreload.Upcoming != room || cam.room == room || !States.TryGetValue(cam, out CamState st) || !Layout(cam, room, out _, out _, out int w, out int h)) return false;
            if (LevelPreload.Busy(room)) return true;
            if (LevelPreload.Composite(room, w, h) == null) return false;
            CamState n = st.Next;
            return !(n?.Snapshot?.Room == room && n.Restored && n.Queue.Count == 0 && (n.DecalView != null || n.Current == null));
        }

        // 换房后 SBCameraScroll 显示的拼图范围
        private static bool Layout(RoomCamera cam, Room room, out Vector2Int origin, out List<Vector2Int> screens, out int w, out int h)
        {
            origin = Vector2Int.RoundToInt(room.cameraPositions[0]);
            screens = null;
            w = LevelSnapshot.ScreenW; h = LevelSnapshot.ScreenH;
            if (room.cameraPositions.Length < 2) return true;
            if (SBCameraScroll.RoomCameraMod.IsRoomBlacklisted(cam, room.abstractRoom)) return false;
            screens = SbcsScreens(room, out origin);
            foreach (Vector2Int c in screens) { w = Mathf.Max(w, c.x + LevelSnapshot.ScreenW); h = Mathf.Max(h, c.y + LevelSnapshot.ScreenH); }
            return true;
        }

        private static void AddRow(Dictionary<int, RectInt> rows, int ty, RectInt r)
        {
            if (r.width <= 0) return;
            if (rows.TryGetValue(ty, out RectInt u)) r.SetMinMax(Vector2Int.Min(r.min, u.min), Vector2Int.Max(r.max, u.max));
            rows[ty] = r;
        }

        private static void Begin(CamState st, LevelSnapshot s)
        {
            st.Snapshot = s;
            st.Current = null;
            if (st.DecalView != null) { Object.Destroy(st.SpareDecal); st.SpareDecal = st.DecalView; }
            st.DecalView = null;
            st.DecalY = -1;
            if (FineGrid.For(s.Room).Placed.Count > 0) _ = s.Light;
            Decorations.Prepare(FineGrid.For(s.Room), s, st.SpareOwners);
            st.SpareOwners = null;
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
            foreach (CamState st in Showing(grid.Room))
            {
                MarkAround(st, grid, tx, ty);
                MarkShadow(st, grid, tx, ty);
            }
        }

        internal static void Repaint(Room room, IEnumerable<int> tiles)
        {
            foreach (CamState st in Showing(room)) st.Dirty.UnionWith(tiles);
        }

        // 正在显示或正在预画该房间的状态
        private static IEnumerable<CamState> Showing(Room room)
        {
            foreach (RoomCamera cam in room.game.cameras)
                if (States.TryGetValue(cam, out CamState st))
                {
                    if (cam.room == room && st.Snapshot?.Room == room) yield return st;
                    if (st.Next?.Snapshot?.Room == room) yield return st.Next;
                }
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
            if (s == null || s.Room != cam.room) { st.Dirty.Clear(); st.Rows.Clear(); return; }
            FineGrid grid = FineGrid.For(s.Room);
            Decorations.Update(grid, s, st.Dirty);
            s.Restoring = false;
            var rows = new Dictionary<int, RectInt>();
            foreach (int i in st.Dirty) AddRow(rows, i / grid.TilesW, PaintTile(grid, s, st, i % grid.TilesW, i / grid.TilesW));
            st.Dirty.Clear();
            if (rows.Count == 0 && st.Rows.Count == 0) return;
            if (st.DecalView == null) BuildDecal(grid, s, st, long.MaxValue);
            int maxW = 0;
            foreach (RectInt r in rows.Values) maxW = Mathf.Max(maxW, r.width);
            foreach (RectInt r in st.Rows.Values) maxW = Mathf.Max(maxW, r.width);
            var upload = new Texture2D(maxW, 20, TextureFormat.ARGB32, false);
            // 预画的行贴花图里已有，只补显示贴图
            foreach (RectInt r in st.Rows.Values) Upload(upload, Cut(st.Current, s.W, r), r, st.Shown);
            st.Rows.Clear();
            foreach (RectInt r in rows.Values)
            {
                Color32[] px = Cut(st.Current, s.W, r);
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

        private static Color32[] Cut(Color32[] from, int w, RectInt r)
        {
            var px = new Color32[r.width * r.height];
            for (int y = 0; y < r.height; y++) System.Array.Copy(from, (r.y + y) * w + r.x, px, y * r.width, r.width);
            return px;
        }

        internal static void Upload(Texture2D via, Color32[] px, RectInt r, Texture to)
        {
            via.SetPixels32(0, 0, r.width, r.height, px);
            via.Apply(false);
            Graphics.CopyTexture(via, 0, 0, 0, 0, r.width, r.height, to, 0, 0, r.x, r.y);
        }

        // 贴花图：当前画面藏掉贴花不该印的像素；到时限就停，下次接着做
        private static void BuildDecal(FineGrid grid, LevelSnapshot s, CamState st, long end)
        {
            if (st.DecalY < 0) { Copy(st.Current, ref st.DecalBuf); st.DecalY = 0; }
            for (; st.DecalY < s.H; st.DecalY += DecalBand)
            {
                if (System.Diagnostics.Stopwatch.GetTimestamp() >= end) return;
                int h = Mathf.Min(DecalBand, s.H - st.DecalY), at = st.DecalY * s.W;
                if (_band == null || _band.Length < s.W * DecalBand) _band = new Color32[s.W * DecalBand];
                System.Array.Copy(st.DecalBuf, at, _band, 0, s.W * h);
                HideDecals(grid, s, new RectInt(0, st.DecalY, s.W, h), _band);
                System.Array.Copy(_band, 0, st.DecalBuf, at, s.W * h);
            }
            Texture2D view = st.SpareDecal;
            st.SpareDecal = null;
            if (view == null || view.width != s.W || view.height != s.H)
            {
                Object.Destroy(view);
                view = new Texture2D(s.W, s.H, TextureFormat.ARGB32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            view.SetPixels32(st.DecalBuf);
            view.Apply(false);
            st.DecalView = view;
            st.DecalY = -1;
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
