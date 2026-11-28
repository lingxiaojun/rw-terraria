using System;
using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Saves
{
    // 离屏画出雨世界物品在 tml 里地上、手上的样子存成图；渲染期间物品对房间、声音、震屏的影响都拦掉，不影响游戏与联机。
    internal static class TmlRenders
    {
        internal static string Dir => Path.Combine(TerraSession.Root, "tml-world");

        private static string Stamp => $"{BuildInfo.Version}|{ModManager.MSC}|{ModManager.Watcher}|2";

        private static string StampFile => Path.Combine(Dir, "stamp.txt");

        internal static string Done => File.Exists(StampFile) ? File.ReadAllText(StampFile) : null;

        private const int Size = 256, Settle = 80;
        private static Queue<(string name, RwItem r, int variant)> _todo;
        private static readonly List<(string name, RwItem r, int variant)> Retry = new List<(string, RwItem, int)>();
        private static readonly Dictionary<string, int> Tries = new Dictionary<string, int>();
        private static string _failedIn;
        private static bool _checked, _sandbox;
        private static FStage _stage;
        private static Camera _cam;
        private static int _layer = -1;

        internal static void Enable()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                try { Step(self); }
                catch (Exception e) { Log.Error("tml renders: " + e); _todo = null; _checked = true; }
            };
            On.Room.AddObject += (orig, self, obj) => { if (!_sandbox) orig(self, obj); };
            On.Room.PlaySound_SoundID_float_float_float += (orig, self, id, pan, vol, pitch) => { if (!_sandbox) orig(self, id, pan, vol, pitch); };
            On.Room.PlaySound_SoundID_Vector2_float_float += (orig, self, id, pos, vol, pitch) => { if (!_sandbox) orig(self, id, pos, vol, pitch); };
            On.Room.PlaySound_SoundID_PositionedSoundEmitter_bool_float_float_bool += (orig, self, id, em, loop, vol, pitch, rnd) => { if (!_sandbox) orig(self, id, em, loop, vol, pitch, rnd); };
            On.Room.InGameNoise += (orig, self, noise) => { if (!_sandbox) orig(self, noise); };
            On.Room.ScreenMovement += (orig, self, pos, bump, shake) => { if (!_sandbox) orig(self, pos, bump, shake); };
        }

        private static void Step(RainWorldGame game)
        {
            RoomCamera rCam = game.cameras[0];
            if (_checked || rCam.room == null || !rCam.room.ReadyForPlayer || game.GamePaused) return;
            if (_todo == null)
            {
                if (Done == Stamp) { _checked = true; return; }
                _todo = Jobs();
                if (Directory.Exists(Dir + ".tmp")) Directory.Delete(Dir + ".tmp", true);
                Directory.CreateDirectory(Dir + ".tmp");
            }
            if (_todo.Count > 0)
            {
                if (Air(rCam.room) == null) return;
                var (name, r, variant) = _todo.Dequeue();
                if (!Render(rCam, r, variant, Path.Combine(Dir + ".tmp", name + ".png")))
                {
                    Tries[name] = Tries.TryGetValue(name, out int n) ? n + 1 : 1;
                    if (Tries[name] < 3) Retry.Add((name, r, variant));
                    _failedIn = rCam.room.abstractRoom.name;
                }
                return;
            }
            if (Retry.Count > 0)
            {
                if (rCam.room.abstractRoom.name == _failedIn) return;
                foreach (var job in Retry) _todo.Enqueue(job);
                Retry.Clear();
                return;
            }
            File.WriteAllText(Path.Combine(Dir + ".tmp", "stamp.txt"), Stamp);
            if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
            Directory.Move(Dir + ".tmp", Dir);
            _todo = null;
            _checked = true;
            Log.Info("tml renders: done -> " + Dir);
            TmlExport.Refresh();
        }

        private static Queue<(string, RwItem, int)> Jobs()
        {
            var q = new Queue<(string, RwItem, int)>();
            foreach (KeyValuePair<string, object> kv in RwItems.Entries)
            {
                if (ContentDb.Str(kv.Value as Dictionary<string, object>, "sprite") != null || !(RwItems.Get(RwItems.Keys[kv.Key]) is RwItem r) || r.Object == null) continue;
                q.Enqueue((kv.Key, r, 0));
                if (r.Type == RwItems.VultureMask)
                {
                    q.Enqueue((kv.Key + "_1", r, 1));
                    if (ModManager.MSC) q.Enqueue((kv.Key + "_2", r, 2));
                }
            }
            return q;
        }

        private static bool Render(RoomCamera rCam, RwItem r, int variant, string path)
        {
            Setup();
            Room room = rCam.room;
            Vector2 at = Air(room).Value;
            AbstractPhysicalObject a = RwItems.NewAbstract(room, r, room.GetWorldCoordinate(at), new EntityID(-1, 0));
            if (a is VultureMask.AbstractVultureMask m) { m.king = variant == 1; m.scavKing = variant == 2; }
            if (a is global::OverseerCarcass.AbstractOverseerCarcass oc && r.Type == RwItems.OverseerCarcass) oc.color = Color.white;
            if (a is AbstractConsumable c) c.isConsumed = true;
            a.Realize();
            PhysicalObject o = a.realizedObject;
            o.room = room;
            _sandbox = true;
            RoomCamera.SpriteLeaser sl = null;
            try
            {
                o.PlaceInRoom(room);
                // 正常进房间时 RealizeInRoom 会调 NewRoom 把挂件（如胀气球的茎）摆到本体旁边
                foreach (BodyChunk ch in o.bodyChunks) ch.HardSetPosition(at);
                o.NewRoom(room);
                for (int t = 0; t <= Settle; t++)
                {
                    foreach (BodyChunk ch in o.bodyChunks) { ch.HardSetPosition(at); ch.vel = Vector2.zero; }
                    if (o is Weapon w) w.rotation = w.lastRotation = Vector2.up;
                    if (t < Settle && (!(o is Weapon) || o is PuffBall || o is FirecrackerPlant)) o.Update(t % 2 == 0);
                }
                sl = new RoomCamera.SpriteLeaser((IDrawable)o, rCam);
                sl.drawableObject.ApplyPalette(sl, rCam, Palette(rCam));
                return Draw(rCam, o, sl, variant, at, path);
            }
            finally
            {
                _sandbox = false;
                _stage.RemoveAllChildren();
                Draw();
                sl?.CleanSpritesAndRemove();
                o.Destroy();
            }
        }

        private static bool Draw(RoomCamera rCam, PhysicalObject o, RoomCamera.SpriteLeaser sl, int variant, Vector2 at, string path)
        {
            foreach (FSprite s in sl.sprites)
            {
                s.RemoveFromContainer();
                _stage.AddChild(s);
            }
            sl.drawableObject.DrawSprites(sl, rCam, 1f, at - new Vector2(Size / 2f, Size / 2f));
            // 不要光晕；“BehindTerrain”的还会按关卡贴图遮挡，离屏画出来是一片花屏
            foreach (FSprite s in sl.sprites)
            {
                string shader = s.shader?.name ?? "";
                if (shader.Contains("Light") || shader.Contains("Glow") || shader == "FlareBomb") s.RemoveFromContainer();
            }
            // tml 按个体颜色给普通、魔王面具上色，渲染图要白色
            if (variant < 2 && o is VultureMask)
                foreach (FSprite s in sl.sprites) if (s.color.grayscale > 0.1f) s.color = Color.white;
            if (variant != 1) return Save(Draw(), path);
            Color32[] all = Draw();
            FSprite mark = sl.sprites[3];
            mark.color = Color.white;
            mark.isVisible = false;
            Color32[] shell = Draw();
            foreach (FSprite s in sl.sprites) s.isVisible = s == mark;
            return Save(shell, path, all) && Save(Draw(), path.Replace(".png", "_mark.png"), all);
        }

        private static RoomPalette? _palette;

        // 雨世界默认调色板 palette0（摄像机用的是图里第 8～15 行，第 15 行是各项颜色）
        private static RoomPalette Palette(RoomCamera rCam)
        {
            if (_palette is RoomPalette p) return p;
            Texture2D file = null;
            rCam.LoadPalette(0, ref file);
            var tex = new Texture2D(32, 8, TextureFormat.ARGB32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(file.GetPixels(0, 8, 32, 8));
            tex.Apply();
            UnityEngine.Object.Destroy(file);
            Color P(int x) => tex.GetPixel(x, 7);
            return (_palette = new RoomPalette(tex, 1f - P(9).r, 1f - P(30).r, P(2), P(4), P(5), P(6), P(7), P(8), P(1), P(0), P(10), P(11), P(12), P(13))).Value;
        }

        private static string _airRoom;
        private static readonly List<Vector2> Open = new List<Vector2>();

        // 上下都空、离所有生物都远（水母触须会缠人放电）的一格，挂件往下垂不碰地形
        private static Vector2? Air(Room room)
        {
            if (room.abstractRoom.name != _airRoom)
            {
                _airRoom = room.abstractRoom.name;
                Open.Clear();
                for (int x = 2; x < room.TileWidth - 2; x++)
                    for (int y = 8; y < room.TileHeight - 4; y++)
                    {
                        bool open = true;
                        for (int k = -6; k <= 2 && open; k++) open = !room.GetTile(x, y + k).Solid && !room.GetTile(x - 1, y + k).Solid && !room.GetTile(x + 1, y + k).Solid;
                        if (open) Open.Add(room.MiddleOfTile(x, y));
                    }
            }
            Vector2? best = null;
            float far = 300f;
            foreach (Vector2 p in Open)
            {
                float near = float.MaxValue;
                foreach (AbstractCreature c in room.abstractRoom.creatures)
                    if (c.realizedCreature != null) near = Mathf.Min(near, Vector2.Distance(p, c.realizedCreature.mainBodyChunk.pos));
                if (near > far) { far = near; best = p; }
            }
            return best;
        }

        private static void Setup()
        {
            if (_stage != null) return;
            for (int i = 31; i >= 8 && _layer < 0; i--) if (LayerMask.LayerToName(i) == "") _layer = i;
            _stage = new FStage("rwterraria tml renders") { layer = _layer };
            _stage.HandleAddedToFutile();
            var go = new GameObject("rwterraria tml renders");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _cam = go.AddComponent<Camera>();
            _cam.enabled = false;
            _cam.orthographic = true;
            _cam.orthographicSize = Size / 2f;
            _cam.transform.position = new Vector3(Size / 2f, Size / 2f, -10f);
            _cam.nearClipPlane = 0f;
            _cam.farClipPlane = 500f;
            _cam.clearFlags = CameraClearFlags.Color;
            _cam.cullingMask = 1 << _layer;
            _cam.targetTexture = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
        }

        private static Color32[] Draw()
        {
            foreach (Camera c in Camera.allCameras) if (c != _cam) c.cullingMask &= ~(1 << _layer);
            _stage.Redraw(true, true);
            _stage.LateUpdate();
            return Textures.Matte(_cam, _cam.targetTexture, new RectInt(0, 0, Size, Size));
        }

        private static bool Save(Color32[] px, string path, Color32[] frame = null)
        {
            frame = frame ?? px;
            int left = Size, right = -1, bottom = Size, top = -1;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    if (frame[y * Size + x].a > 0) { left = Mathf.Min(left, x); right = Mathf.Max(right, x); bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y); }
            if (right < left) { Log.Warn("tml renders: nothing drawn for " + path); return false; }
            int w = right - left + 1, h = top - bottom + 1;
            var crop = new Color32[w * h];
            for (int y = 0; y < h; y++) Array.Copy(px, (y + bottom) * Size + left, crop, y * w, w);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(crop);
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
            return true;
        }
    }
}
