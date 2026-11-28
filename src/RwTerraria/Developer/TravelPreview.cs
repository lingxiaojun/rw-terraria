using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Developer
{
    // 传送预览图：后台一次只读一个文件，建贴图与释放图集只在主线程。
    internal sealed class TravelPreview : IDisposable
    {
        internal sealed class Image
        {
            internal MapGeometry Geometry;
            internal string Element;
            internal Texture2D Texture;
            internal bool Detailed;
            internal Room Snapshot;
        }
        private readonly Dictionary<(string Region, string Room, string File), Image> _images = new Dictionary<(string, string, string), Image>();
        private readonly Queue<(string Region, string Room, string File)> _order = new Queue<(string, string, string)>();
        private Task<MapGeometry> _read;
        private MapRoom _reading;
        private int _frame = -1, _liveFrame = -1;
        private readonly Dictionary<string, Room> _live = new Dictionary<string, Room>();
        private readonly HashSet<string> _dirty = new HashSet<string>();
        internal TravelPreview() { FineGrid.TileChanged += Changed; }
        private void Changed(FineGrid grid, int x, int y) => _dirty.Add(grid.Room.abstractRoom.name);
        internal bool Busy => _read != null;

        internal Image Get(MapRoom room, bool detailed = false)
        {
            var key = (room.Region, room.Name, room.FileName);
            if (_images.TryGetValue(key, out Image image))
            {
                RainWorldGame game = DeveloperModule.Game;
                Room live = game?.world.region?.name == room.Region ? Live(game.world, room.Name) : null;
                if (live != null && live.ReadyForPlayer && (image.Snapshot != live || _dirty.Remove(room.Name)))
                {
                    image.Geometry = MapGeometry.FromRoom(live); image.Snapshot = live;
                    Paint(image.Texture, image.Geometry);
                }
                if (detailed && !image.Detailed)
                {
                    var settings = new RoomSettings(room.FileName, game.overWorld.GetRegion(room.Region), false, false, game.TimelinePoint, game);
                    image.Geometry.LethalWater = settings.GetEffectAmount(RoomSettings.RoomEffect.Type.LethalWater) > 0 || settings.GetEffectAmount(RoomSettings.RoomEffect.Type.VoidSea) > 0;
                    room.FakeGate = settings.GetEffectAmount(RoomSettings.RoomEffect.Type.FakeGate) > 0;
                    image.Detailed = true;
                }
                return image;
            }
            if (_read != null || room.Error != null || _frame == Time.frameCount) return null;
            _frame = Time.frameCount; _reading = room;
            if (room.FilePath == null) room.FilePath = WorldLoader.FindRoomFile(room.FileName, false, ".txt", false);
            if (room.FilePath == null) { room.Error = "missing"; _reading = null; return null; }
            string path = room.FilePath;
            _read = Task.Run(() => MapGeometry.Read(path));
            return null;
        }

        // 地图上每间房每帧都要问一次是否已载入，按名字查世界会分配，改成每帧建一次已载入房间的表
        private Room Live(World world, string name)
        {
            if (_liveFrame != Time.frameCount)
            {
                _liveFrame = Time.frameCount;
                _live.Clear();
                foreach (Room r in world.activeRooms) _live[r.abstractRoom.name] = r;
            }
            return _live.TryGetValue(name, out Room live) ? live : null;
        }

        internal void Tick()
        {
            if (_read == null || !_read.IsCompleted) return;
            if (_read.IsFaulted) { _reading.Error = "mapInvalid"; Log.Error("room preview " + _reading.Name + ": " + _read.Exception?.GetBaseException()); }
            else
            {
                MapGeometry g = _read.Result;
                _reading.Size = new Vector2(g.Width, g.Height);
                if (_reading.Gate && g.Entrances.Count <= _reading.Exits.Length)
                    for (int i = g.Entrances.Count - 1; i >= 0; i--) if (_reading.Exits[i] == "DISCONNECTED") g.Entrances.RemoveAt(i);
                var texture = new Texture2D(g.Width, g.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                Paint(texture, g);
                string name = "developer_room_" + GetHashCode() + "_" + _reading.Region + "_" + _reading.Name;
                Futile.atlasManager.LoadAtlasFromTexture(name, texture, false);
                var key = (_reading.Region, _reading.Name, _reading.FileName);
                _images[key] = new Image { Geometry = g, Texture = texture, Element = name }; _order.Enqueue(key);
                while (_order.Count > 128) { var old = _order.Dequeue(); Release(_images[old]); _images.Remove(old); }
            }
            _read = null; _reading = null;
        }

        private static void Paint(Texture2D texture, MapGeometry g)
        {
            var pixels = new Color32[g.Width * g.Height];
            for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++)
            {
                byte tile = g.At(x, y);
                pixels[x + y * g.Width] = tile == 1 ? new Color32(66, 74, 80, 255) : tile == 4 ? new Color32(90, 200, 210, 255) : g.Wet(y) ? new Color32(37, 91, 139, 255) : tile == 2 || tile == 3 ? new Color32(119, 128, 131, 255) : new Color32(24, 33, 40, 255);
            }
            if (texture.width != g.Width || texture.height != g.Height) texture.Resize(g.Width, g.Height);
            texture.SetPixels32(pixels); texture.Apply(false, false);
        }

        internal static void Draw(DeveloperHud h, string id, Image image, Rect area, Rect clip, Color color)
        {
            float x0 = Mathf.Max(area.xMin, clip.xMin), x1 = Mathf.Min(area.xMax, clip.xMax), y0 = Mathf.Max(area.yMin, clip.yMin), y1 = Mathf.Min(area.yMax, clip.yMax);
            if (x0 >= x1 || y0 >= y1) return;
            TriangleMesh mesh = h.Ui.Mesh(id, image.Element);
            mesh.color = color;
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? x0 : x1, y = i < 2 ? y1 : y0;
                mesh.MoveVertice(i, new Vector2(x, UI.Ui.H - y));
                mesh.UVvertices[i] = new Vector2((x - area.x) / area.width, 1f - (y - area.y) / area.height);
            }
            mesh.Refresh();
        }

        private static void Release(Image image) { Futile.atlasManager.UnloadAtlas(image.Element); UnityEngine.Object.Destroy(image.Texture); }
        public void Dispose()
        {
            FineGrid.TileChanged -= Changed;
            // An unfinished task owns only strings/arrays, never a Unity object or a callback into the HUD.
            foreach (Image image in _images.Values) Release(image);
            _images.Clear(); _order.Clear(); _read = null; _reading = null;
        }
    }
}
