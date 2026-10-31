using System;
using System.Reflection;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 画面检查：关卡图随机挖放后与整张重画逐像素一致（levelFuzz），切机位（toCam），摆出界面状态以便截图（uiSetup）。
    internal static class RenderSteps
    {
        private static readonly int[] Kinds = { 0, 1, 30, 38 }, Walls = { 1, 4, 5 };
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static object State(RoomCamera cam)
        {
            object table = typeof(LevelPainter).GetField("States", Any).GetValue(null);
            var args = new object[] { cam, null };
            return (bool)table.GetType().GetMethod("TryGetValue").Invoke(table, args) ? args[1] : null;
        }

        private static T Get<T>(object st, string field) => (T)st.GetType().GetField(field, Any).GetValue(st);

        private static Color32[] Shown(RoomCamera cam, object st)
        {
            var rt = Get<RenderTexture>(st, "Shown");
            if (rt == null) return cam.levelTexture.GetPixels32();
            var read = new Texture2D(rt.width, rt.height, TextureFormat.ARGB32, false);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            read.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            RenderTexture.active = prev;
            Color32[] px = read.GetPixels32();
            UnityEngine.Object.Destroy(read);
            return px;
        }

        private static int Diff(Color32[] a, Color32[] b, int w, int writableH, out string first)
        {
            int n = 0;
            first = null;
            for (int y = 0; y < writableH; y++)
                for (int x = 0; x < w; x++)
                {
                    Color32 p = a[y * w + x], q = b[y * w + x];
                    if (p.r == q.r && p.g == q.g && p.b == q.b) continue;
                    if (n++ == 0) first = $"({x},{y}) {p.r},{p.g},{p.b} vs {q.r},{q.g},{q.b}";
                }
            return n;
        }

        internal static void Register()
        {
            Steps.Register("toCam", a =>
            {
                Player pl = Runner.Player;
                int idx = a.Int("index", 1);
                Vector2 c = pl.room.cameraPositions[idx] + new Vector2(700f, 400f);
                foreach (BodyChunk ch in pl.bodyChunks) { ch.HardSetPosition(c); ch.vel = Vector2.zero; }
                int t = 0;
                return () => ++t > 40 && Runner.Game.cameras[0].currentCameraPosition == idx || t > 200;
            });
            Steps.Register("uiSetup", a =>
            {
                Player pl = Runner.Player;
                var inv = Items.PlayerInventory.For(pl);
                if (a.Bool("demonHeart")) Saves.CharacterStore.Current.ExtraAccessory = true;
                if (a.Has("open")) inv.Open = a.Bool("open");
                if (a.Has("misc")) UI.TerraHud.MiscPage = a.Bool("misc");
                if (a.Has("held")) inv.Mouse = new Items.ItemStack(a.Int("held", 0), 1, 0);
                if (a.Has("buffs")) foreach (object b in a.List("buffs")) PlayerSys.PlayerBuffs.For(pl).Add(Convert.ToInt32(b), 60 * 600);
                if (a.Has("spawn"))
                    foreach (object o in a.List("spawn"))
                    {
                        var l = (System.Collections.Generic.List<object>)o;
                        Items.WorldItem.Spawn(pl.room, PlayerSys.TerraBody.Of(pl).Box.center, new Items.ItemStack(Convert.ToInt32(l[0]), Convert.ToInt32(l[1]), 0));
                    }
                if (a.Has("menu"))
                {
                    Runner.KeepPauseMenu = a.Bool("menu");
                    if (a.Bool("menu")) UI.PauseMenu.OpenFromInventory(Runner.Game);
                    else UI.PauseMenu.Close();
                }
                if (a.Has("mouse"))
                {
                    var ml = a.List("mouse");
                    Core.TerraInput.MouseScreenOverride = new Vector2(Convert.ToSingle(ml[0]), UI.Ui.H - Convert.ToSingle(ml[1]));
                }
                return () => true;
            });
            // levelFuzz edits [perTick] [seed] [radius]：在镜头图内随机整格挖或放 edits 次（每 tick perTick 次，同帧多处改动），
            // 结束后断言 显示图 == 当前画面，且 当前画面 == 从原图整张重画的结果
            Steps.Register("levelFuzz", a =>
            {
                int edits = a.Int("edits", 200), perTick = a.Int("perTick", 3), radius = a.Int("radius", 0), done = 0, settle = -1;
                var rng = new System.Random(a.Int("seed", 1));
                return () =>
                {
                    Player p = Runner.Player;
                    RoomCamera cam = Runner.Game.cameras[0];
                    Room room = p.room;
                    object st = State(cam);
                    var s = st == null ? null : Get<LevelSnapshot>(st, "Snapshot");
                    if (s == null && !(radius > 0 && done < edits)) return false;
                    FineGrid g = FineGrid.For(room);
                    RWCustom.IntVector2 me = room.GetTilePosition(p.mainBodyChunk.pos);
                    if (done < edits)
                    {
                        for (int k = 0; k < perTick && done < edits; k++, done++)
                        {
                            int tx, ty;
                            if (radius > 0) { tx = me.x + rng.Next(-radius, radius + 1); ty = me.y + rng.Next(-radius, radius + 1); }
                            else { tx = (s.CamX + rng.Next(s.W)) / 20; ty = (s.CamY + rng.Next(s.WritableH)) / 20; }
                            if (!g.InTiles(tx, ty) || Math.Abs(tx - me.x) <= 1 && Math.Abs(ty - me.y) <= 2) continue;
                            if (g.Choppable(tx * 2, ty * 2) && rng.Next(2) == 0) { g.RemoveBeam(tx, ty); continue; }
                            int cx = tx * 2 + rng.Next(2), cy = ty * 2 + rng.Next(2);
                            switch (rng.Next(4))
                            {
                                case 0:
                                    if (!g.IsProtected(cx, cy)) g.SetWall(cx, cy, g.Walls.ContainsKey(g.SubIndex(cx, cy)) ? 0 : Walls[rng.Next(Walls.Length)]);
                                    break;
                                case 1:
                                    if (!g.Solid(cx, cy)) g.SetRope(cx, cy, g.Rope(cx, cy) ? 0 : 213);
                                    break;
                                default:
                                    bool place = !g.Solid(tx * 2, ty * 2);
                                    int kind = Kinds[rng.Next(Kinds.Length)];
                                    for (int sx = tx * 2; sx <= tx * 2 + 1; sx++)
                                        for (int sy = ty * 2; sy <= ty * 2 + 1; sy++)
                                        {
                                            if (!place) g.Dig(sx, sy);
                                            else if (g.Place(sx, sy) == EditResult.Changed || g.Solid(sx, sy) && !g.OrigSolid(sx, sy)) g.SetPlaced(sx, sy, kind);
                                        }
                                    break;
                            }
                        }
                        return false;
                    }
                    if (settle < 0) settle = 3;
                    if (--settle > 0) return false;
                    var current = (Color32[])(Get<Color32[]>(st, "Current") ?? s.Pixels).Clone();
                    int gpu = Diff(Shown(cam, st), current, s.W, s.WritableH, out string gpuFirst);
                    // 不经脏格：把图内每一格从原图重画一遍
                    st.GetType().GetField("Current", Any).SetValue(st, null);
                    MethodInfo paint = typeof(LevelPainter).GetMethod("PaintTile", Any);
                    for (int ty = Math.Max(0, s.CamY / 20); ty <= (s.CamY + s.H) / 20 && ty < g.TilesH; ty++)
                        for (int tx = Math.Max(0, s.CamX / 20); tx <= (s.CamX + s.W) / 20 && tx < g.TilesW; tx++)
                            paint.Invoke(null, new object[] { g, s, st, tx, ty });
                    int full = Diff(Get<Color32[]>(st, "Current"), current, s.W, s.WritableH, out string fullFirst);
                    Runner.Write($"levelFuzz {room.abstractRoom.name} {s.W}x{s.H} shown {(Get<RenderTexture>(st, "Shown") != null ? "RT" : "levelTexture")}: {edits} edits, gpu vs current {gpu} px {gpuFirst}, current vs full repaint {full} px {fullFirst}");
                    if (gpu > 0) Runner.Fail($"levelFuzz: shown image differs from back buffer in {gpu} px, first {gpuFirst}");
                    if (full > 0) Runner.Fail($"levelFuzz: incremental differs from full repaint in {full} px, first {fullFirst}");
                    return true;
                };
            });
        }
    }
}
