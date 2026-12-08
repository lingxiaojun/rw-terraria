using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using MonoMod.RuntimeDetour;
using SBCameraScroll;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 换房时在后台读取并解码新房间各屏关卡图。
    internal static class LevelPreload
    {
        private sealed class Screen
        {
            internal string Path;
            internal byte[] File, Argb;
        }

        private sealed class Job
        {
            internal Room Room;
            internal Screen[] Screens;
            internal Vector2Int[] Offsets;
            internal int W, H;
            internal Color32[] Composite;
            internal Task Task;
        }

        private const int ScreenW = LevelSnapshot.ScreenW, ScreenH = LevelSnapshot.ScreenH;
        private static Job _job;
        private static AbstractRoom _want;
        private static readonly List<byte[]> Spare = new List<byte[]>();
        private static readonly Dictionary<string, Vector2[]> CamPositions = new Dictionary<string, Vector2[]>();
        private static Hook _loadHook, _camHook;

        internal static void Enable()
        {
            On.RoomCamera.MoveCamera_Room_int += (orig, self, room, camPos) =>
            {
                if (room != self.room) Start(room);
                orig(self, room, camPos);
            };
            On.RoomCamera.ApplyPositionChange += (orig, self) =>
            {
                Job j = _job;
                if (self.loadingRoom != null && j?.Room == self.loadingRoom && Ready(j) && j.Composite != null)
                {
                    // 拼图缺角清成底色，与 Composite 一致
                    RenderTexture prev = RenderTexture.active;
                    RenderTexture.active = self.Render_Texture();
                    GL.Clear(false, true, new Color(1f / 255f, 0f, 0f));
                    RenderTexture.active = prev;
                }
                orig(self);
            };
            On.AssetManager.PreLoadTexture += (orig, path) => Find(path) ?? orig(path);
            // 钻进通往别的房间的管道时就开始；房间还没实体化则实体化后再开始
            On.ShortcutHandler.SuckInCreature += (orig, self, creature, room, sc) =>
            {
                orig(self, creature, room, sc);
                int[] to = room.abstractRoom.connections;
                if (creature is Player && creature.abstractCreature.FollowedByCamera(0) && sc.shortCutType == ShortcutData.Type.RoomExit && sc.destNode >= 0 && sc.destNode < to.Length && to[sc.destNode] > -1)
                {
                    _want = room.world.GetAbstractRoom(to[sc.destNode]);
                    Poll();
                }
            };
            On.RoomCamera.Update += (orig, self) =>
            {
                orig(self);
                Poll();
            };
            On.RainWorldGame.ctor += (orig, self, manager) =>
            {
                lock (CamPositions) CamPositions.Clear();
                orig(self, manager);
            };
            _camHook = new Hook(typeof(AbstractRoomMod).GetMethod(nameof(AbstractRoomMod.LoadCameraPositions)), (Func<Func<string, Vector2[]>, string, Vector2[]>)LoadCameraPositions);
            _loadHook = new Hook(typeof(RoomCameraMod).GetMethod(nameof(RoomCameraMod.RoomCameraMod_LoadOneScreenImage)),
                (Action<Action<RoomCamera, string, int?, byte[]>, RoomCamera, string, int?, byte[]>)LoadOneScreenImage);
        }

        private static void Poll()
        {
            if (!(_want?.realizedRoom is Room room)) return;
            _want = null;
            Start(room);
        }

        internal static void Start(Room room)
        {
            if (_job?.Room == room) return;
            Keep(_job);
            _job = null;
            Vector2[] cams = room?.cameraPositions;
            if (cams == null || cams.Length == 0) return;
            var j = new Job { Room = room, Screens = new Screen[cams.Length], Offsets = new Vector2Int[cams.Length] };
            Vector2 min = cams[0];
            foreach (Vector2 c in cams)
            {
                if (Mathf.Abs(c.x) > 20000f || Mathf.Abs(c.y) > 20000f) return;
                min = Vector2.Min(min, c);
            }
            for (int i = 0; i < cams.Length; i++)
            {
                string path = WorldLoader.FindRoomFile(room.abstractRoom.FileName, true, $"_{i + 1}.png", true);
                if (path == null) return;
                j.Screens[i] = new Screen { Path = path, Argb = i < Spare.Count ? Spare[i] : null };
                j.Offsets[i] = new Vector2Int((int)(cams[i].x - (int)min.x), (int)(cams[i].y - (int)min.y));
                j.W = Mathf.Max(j.W, j.Offsets[i].x + ScreenW);
                j.H = Mathf.Max(j.H, j.Offsets[i].y + ScreenH);
            }
            Spare.Clear();
            j.Task = Task.Run(() =>
            {
                Parallel.ForEach(j.Screens, s =>
                {
                    s.File = System.IO.File.ReadAllBytes(s.Path.StartsWith("file:///") ? s.Path.Substring(8) : s.Path);
                    s.Argb = Decode(s.File, s.Argb);
                });
                j.Composite = Compose(j);
            });
            _job = j;
        }

        // 机位取建区域时读到的结果，不再读房间文件
        private static Vector2[] LoadCameraPositions(Func<string, Vector2[]> orig, string name)
        {
            Vector2[] v = null;
            bool known;
            lock (CamPositions) known = name != null && CamPositions.TryGetValue(name, out v);
            if (!known)
            {
                v = orig(name);
                if (name != null) lock (CamPositions) CamPositions[name] = v;
            }
            return (Vector2[])v?.Clone();
        }

        private static bool Ready(Job j)
        {
            try { return j.Task.Wait(500); }
            catch (AggregateException e) { Core.Log.Info($"level preload {j.Room.abstractRoom.name}: {e.InnerException?.Message}"); return false; }
        }

        private static byte[] Find(string path)
        {
            Job j = _job;
            if (j == null || !j.Task.IsCompleted || j.Task.IsFaulted) return null;
            foreach (Screen s in j.Screens)
                if (s.Path == path) return s.File;
            return null;
        }

        private static void LoadOneScreenImage(Action<RoomCamera, string, int?, byte[]> orig, RoomCamera cam, string roomName, int? index, byte[] bytes)
        {
            byte[] argb = Decoded(bytes ?? cam.preLoadedTexture);
            if (argb == null) { orig(cam, roomName, index, bytes); return; }
            int slot = index ?? cam.currentCameraPosition;
            Texture2D tex = MainMod.Option_ReducedMemoryUsage ? cam.levelTexture : RoomCameraMod.Get_Level_Texture(cam.cameraNumber, slot);
            if (tex.width != ScreenW || tex.height != ScreenH || tex.format != TextureFormat.ARGB32) tex.Resize(ScreenW, ScreenH, TextureFormat.ARGB32, false);
            tex.LoadRawTextureData(argb);
            tex.Apply(false);
            if (!MainMod.Option_ReducedMemoryUsage) RoomCameraMod.Set_Level_Texture_Room_Name(roomName, cam.cameraNumber, slot);
        }

        private static byte[] Decoded(byte[] file)
        {
            Job j = _job;
            if (file == null || j == null || !j.Task.IsCompleted || j.Task.IsFaulted) return null;
            foreach (Screen s in j.Screens)
                if (s.File == file || Same(s.File, file)) return s.Argb;
            return null;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        internal static Color32[] Composite(Room room, int w, int h)
        {
            Job j = _job;
            return j?.Room == room && j.W == w && j.H == h && j.Task.IsCompleted && !j.Task.IsFaulted ? j.Composite : null;
        }

        /// <summary>后台正在准备或已备好待显示的房间。</summary>
        internal static Room Upcoming => _job?.Room;

        internal static bool Busy(Room room) => _job?.Room == room && !_job.Task.IsCompleted;

        internal static void Release(Room room)
        {
            if (_job?.Room != room) return;
            Keep(_job);
            _job = null;
        }

        private static void Keep(Job j)
        {
            if (j == null || !j.Task.IsCompleted) return;
            Spare.Clear();
            foreach (Screen s in j.Screens) if (s.Argb != null) Spare.Add(s.Argb);
        }

        private static Color32[] Compose(Job j)
        {
            var px = new Color32[j.W * j.H];
            var floor = new Color32(1, 0, 0, 255);
            for (int i = 0; i < px.Length; i++) px[i] = floor;
            for (int k = 0; k < j.Screens.Length; k++)
            {
                byte[] a = j.Screens[k].Argb;
                Vector2Int o = j.Offsets[k];
                for (int y = 0; y < ScreenH; y++)
                {
                    int d = (o.y + y) * j.W + o.x, s = y * ScreenW * 4;
                    for (int x = 0; x < ScreenW; x++, s += 4)
                        px[d + x] = new Color32(a[s + 1], a[s + 2], a[s + 3], a[s]);
                }
            }
            return px;
        }

        // 只认 8 位 RGB/RGBA 非隔行 PNG，输出自下而上逐行的 ARGB32
        private static byte[] Decode(byte[] png, byte[] argb)
        {
            int pos = 8, w = 0, h = 0, channels = 0;
            var idat = new MemoryStream();
            while (pos + 8 <= png.Length)
            {
                int len = png[pos] << 24 | png[pos + 1] << 16 | png[pos + 2] << 8 | png[pos + 3];
                string type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
                int data = pos + 8;
                if (type == "IHDR")
                {
                    w = png[data] << 24 | png[data + 1] << 16 | png[data + 2] << 8 | png[data + 3];
                    h = png[data + 4] << 24 | png[data + 5] << 16 | png[data + 6] << 8 | png[data + 7];
                    channels = png[data + 9] == 2 ? 3 : png[data + 9] == 6 ? 4 : 0;
                    if (png[data + 8] != 8 || channels == 0 || png[data + 12] != 0) throw new NotSupportedException("png format");
                }
                else if (type == "IDAT") idat.Write(png, data, len);
                else if (type == "IEND") break;
                pos = data + len + 4;
            }
            if (w != ScreenW || h != ScreenH) throw new NotSupportedException("png size");
            int stride = w * channels;
            byte[] row = new byte[stride + 1], prev = new byte[stride + 1];
            if (argb?.Length != w * h * 4) argb = new byte[w * h * 4];
            idat.Position = 2;
            using (var z = new DeflateStream(idat, CompressionMode.Decompress))
                for (int y = 0; y < h; y++)
                {
                    for (int read = 0, n; read < row.Length; read += n)
                        if ((n = z.Read(row, read, row.Length - read)) <= 0) throw new InvalidDataException("png data");
                    int filter = row[0];
                    for (int i = 1; i <= stride; i++)
                    {
                        int a = i > channels ? row[i - channels] : 0, b = prev[i], c = i > channels ? prev[i - channels] : 0;
                        int p = filter == 1 ? a : filter == 2 ? b : filter == 3 ? (a + b) >> 1 : filter == 4 ? Paeth(a, b, c) : 0;
                        row[i] = (byte)(row[i] + p);
                    }
                    int d = (h - 1 - y) * w * 4;
                    for (int x = 0, s = 1; x < w; x++, d += 4, s += channels)
                    {
                        argb[d] = channels == 4 ? row[s + 3] : (byte)255;
                        argb[d + 1] = row[s];
                        argb[d + 2] = row[s + 1];
                        argb[d + 3] = row[s + 2];
                    }
                    byte[] t = prev; prev = row; row = t;
                }
            return argb;
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }
}
