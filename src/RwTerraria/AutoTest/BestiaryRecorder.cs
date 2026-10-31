using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using RWCustom;
using RwTerraria.Core;
using MonoMod.RuntimeDetour;
using UnityEngine;
using Entry = RwTerraria.Developer.MonsterCatalog.Entry;

namespace RwTerraria.AutoTest
{
    // 图鉴动图录制（bestiaryRecord）：驱动生物行走，逐帧黑白底渲染抠像后横排存为 base/monsters/<怪 id>/bestiary.png。
    internal static class BestiaryRecorder
    {
        private const int WarmUp = 40, Frames = UI.BestiaryView.StripFrames, Grab = 512;

        internal static bool Busy => _target != null;
        internal static string SourceContent = null;

        private static Entry _entry;
        private static AbstractCreature _target;
        private static float _floorY;
        private static int _start, _lastShot, _flat;
        private static bool _shoot;
        private static readonly List<Color32[]> _shots = new List<Color32[]>();
        private static readonly List<FNode> _hidden = new List<FNode>();
        private static Hook _safariHook;
        private static readonly Player.InputPackage Left = new Player.InputPackage(false, Options.ControlSetup.Preset.None, -1, 0, false, false, false, false, false);

        internal static void Enable()
        {
            if (_safariHook != null) return;
            _safariHook = new Hook(typeof(Creature).GetProperty("safariControlled").GetGetMethod(),
                (Func<Func<Creature, bool>, Creature, bool>)((orig, self) => orig(self) || (_target != null && self.abstractCreature == _target)));
            Core.GameplayHooks.Track(_safariHook);
            On.Creature.SafariControlInputUpdate += (orig, self, playerIndex) =>
            {
                orig(self, playerIndex);
                if (_target != null && self.abstractCreature == _target) self.inputWithDiagonals = self.inputWithoutDiagonals = Left;
            };
            On.RoomCamera.DrawUpdate += (orig, self, timeStacker, timeSpeed) =>
            {
                Creature c = _target?.realizedCreature;
                if (c != null && c.room == self.room)
                {
                    self.freeMoveRect = new Rect(-100000f, -100000f, 200000f, 200000f);
                    self.pos = self.lastPos = new Vector2(c.mainBodyChunk.pos.x, _floorY) - self.sSize / 2f;
                }
                orig(self, timeStacker, timeSpeed);
                if (c != null) Isolate(self, c);
            };
        }

        internal static void Start(Entry e)
        {
            if (Busy) return;
            Room room = Runner.Room;
            Creatures.MonsterBody body = Combat.MonsterDefs.Get(e.Id)?.Body;
            if (body?.Terra != null) { Chat($"{e.Label} 是泰拉怪，图鉴直接用帧图"); return; }
            if (body?.Template == null) { Chat($"{e.Label} 没有身体，录不了"); return; }
            IntVector2? spot = FlatEnd(room);
            if (spot == null) { Chat("这个房间没有够长的平地"); return; }
            Developer.DeveloperSpawns.Clear(room, false);
            Player player = Runner.Player;
            Vector2 position = room.MiddleOfTile(spot.Value + new IntVector2(1, 0));
            player.SuperHardSetPosition(position);
            foreach (BodyChunk chunk in player.bodyChunks) chunk.vel = Vector2.zero;
            player.abstractCreature.pos.Tile = room.GetTilePosition(position);
            room.game.cameras[0].MoveCamera(room, WorldSys.RoomWarp.NearestCamera(room, position));
            var at = room.GetWorldCoordinate(spot.Value + new IntVector2(-3, 0));
            AbstractCreature ac = Creatures.Monsters.Create(e.Id, room.world, at, room.game.GetNewID());
            if (ac == null) { Chat($"刷不出 {e.Label}"); return; }
            ac.controlled = true;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            _entry = e;
            _target = ac;
            _floorY = room.MiddleOfTile(at.Tile).y;
            _start = _lastShot = TerraInput.Ticks;
            _shots.Clear();
            Futile.instance.StartCoroutine(Shoot());
            Chat($"录制 {e.Label}（平地 {_flat} 格）……");
        }

        // 最长一段“脚下实心、本格与上方两格空”的平地，返回其右端
        private static IntVector2? FlatEnd(Room room)
        {
            IntVector2? best = null;
            int bestLen = 5;
            for (int y = 1; y < room.TileHeight - 3; y++)
            {
                int run = 0;
                for (int x = 1; x < room.TileWidth - 1; x++)
                {
                    bool ok = room.GetTile(x, y - 1).Solid && !room.GetTile(x, y).Solid && !room.GetTile(x, y + 1).Solid && !room.GetTile(x, y + 2).Solid;
                    run = ok ? run + 1 : 0;
                    if (run > bestLen) { bestLen = run; best = new IntVector2(x, y); }
                    _flat = bestLen;
                }
            }
            return best;
        }

        private static void Isolate(RoomCamera cam, Creature c)
        {
            c.inputWithDiagonals = c.inputWithoutDiagonals = Left;
            var keep = new HashSet<FNode>();
            foreach (RoomCamera.SpriteLeaser s in cam.spriteLeasers)
                if (s.drawableObject == c.graphicsModule || s.drawableObject == c)
                    foreach (FSprite sp in s.sprites) keep.Add(sp);
            Hide(Futile.stage, keep);
            if (TerraInput.Ticks - _start >= WarmUp && TerraInput.Ticks - _lastShot >= 2 && _shots.Count < Frames)
            {
                _lastShot = TerraInput.Ticks;
                _shoot = true;
            }
        }

        private static void Hide(FContainer c, HashSet<FNode> keep)
        {
            foreach (FNode n in c._childNodes)
            {
                if (n is FContainer sub) { Hide(sub, keep); continue; }
                if (!n.isVisible || keep.Contains(n)) continue;
                n.isVisible = false;
                _hidden.Add(n);
            }
        }

        private static IEnumerator Shoot()
        {
            while (_target != null)
            {
                yield return new WaitForEndOfFrame();
                if (_target?.realizedCreature == null || _target.realizedCreature.room == null) { Finish(false); yield break; }
                if (!_shoot) continue;
                _shoot = false;
                _shots.Add(Matte());
                if (_shots.Count >= Frames) Finish(true);
            }
        }

        // 黑底、白底各渲染一次：a = 1 - (白 - 黑)，颜色 = 黑底 / a
        private static Color32[] Matte()
        {
            Camera cam = Futile.instance.camera;
            RenderTexture rt = Futile.screen.renderTexture;
            Color bg = cam.backgroundColor;
            var rect = new Rect(rt.width / 2 - Grab / 2, rt.height / 2 - Grab / 2, Grab, Grab);
            Color32[] black = Render(cam, rt, rect, Color.black), white = Render(cam, rt, rect, Color.white);
            cam.backgroundColor = bg;
            var o = new Color32[black.Length];
            for (int i = 0; i < o.Length; i++)
            {
                Color32 b = black[i], w = white[i];
                int a = 255 - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3;
                if (a <= 0) continue;
                a = Mathf.Min(255, a);
                o[i] = new Color32((byte)Mathf.Min(255, b.r * 255 / a), (byte)Mathf.Min(255, b.g * 255 / a), (byte)Mathf.Min(255, b.b * 255 / a), (byte)a);
            }
            return o;
        }

        private static Color32[] Render(Camera cam, RenderTexture rt, Rect rect, Color bg)
        {
            cam.backgroundColor = bg;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Grab, Grab, TextureFormat.RGBA32, false);
            tex.ReadPixels(rect, 0, 0);
            RenderTexture.active = prev;
            Color32[] px = tex.GetPixels32();
            UnityEngine.Object.Destroy(tex);
            return px;
        }

        private static void Finish(bool ok)
        {
            foreach (FNode node in _hidden) node.isVisible = true;
            _hidden.Clear();
            foreach (RoomCamera cam in Runner.Game.cameras) cam.freeMoveRect = null;
            AbstractCreature ac = _target;
            _target = null;
            if (ac != null)
            {
                ac.realizedCreature?.Destroy();
                ac.Room?.RemoveEntity(ac);
                ac.Destroy();
            }
            if (!ok) { Chat($"录制 {_entry.Label} 中断（走出了房间？换个平地更长的房间）"); return; }
            byte[] png = Strip();
            if (png == null) { Chat($"录制 {_entry.Label} 失败：画面里没有生物"); return; }
            string rel = Creatures.Bestiary.StripPath(_entry.Id);
            var paths = new List<string> { ContentDb.PathOf(rel) };
            if (SourceContent != null) paths.Add(Path.Combine(SourceContent, rel.Replace('/', Path.DirectorySeparatorChar)));
            foreach (string p in paths)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.WriteAllBytes(p, png);
            }
            UI.BestiaryView.Forget(_entry.Id);
            Chat($"已录制 {_entry.Label}（{Frames} 帧）→ {string.Join("、", paths.ToArray())}");
        }

        private static byte[] Strip()
        {
            int x0 = Grab, y0 = Grab, x1 = -1, y1 = -1;
            foreach (Color32[] f in _shots)
                for (int i = 0; i < f.Length; i++)
                    if (f[i].a > 8)
                    {
                        int x = i % Grab, y = i / Grab;
                        if (x < x0) x0 = x;
                        if (x > x1) x1 = x;
                        if (y < y0) y0 = y;
                        if (y > y1) y1 = y;
                    }
            if (x1 < 0) return null;
            int sx = Mathf.Max(0, x0 - 2), sy = Mathf.Max(0, y0 - 2);
            int w = Mathf.Min(Grab, x1 + 3) - sx, h = Mathf.Min(Grab, y1 + 3) - sy;
            var tex = new Texture2D(w * _shots.Count, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int k = 0; k < _shots.Count; k++)
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        px[y * w + x] = _shots[k][(sy + y) * Grab + sx + x];
                tex.SetPixels32(k * w, 0, w, h, px);
            }
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.Destroy(tex);
            _shots.Clear();
            return png;
        }

        private static void Chat(string s)
        {
            UI.TerraChat.Add(s, new Color(0.6f, 1f, 0.6f));
            Runner.Write("recorder: " + s);
        }
    }
}
