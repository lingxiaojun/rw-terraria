using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    internal sealed class Pylon
    {
        internal string Region, Room;
        internal IntVector2 Hint;
        internal int Style;
        internal int Sx = -1, Sy = -1;
        internal bool Placed => Sx >= 0;

        internal Vector2 Base => Placed ? new Vector2((Sx + 1.5f) * 10f, Sy * 10f) : new Vector2(Hint.x * 20f + 10f, Hint.y * 20f);

        public override string ToString() => $"{Room}@{(Placed ? $"({Sx},{Sy})" : Hint.ToString())}";
    }

    // 晶塔：到过所在房间即解锁，随冬眠存档；Boss 房的晶塔在打败该 Boss 前不存在。
    internal static class Pylons
    {
        internal const int W = 3, H = 4, Reach = 60;
        private const string FlagPrefix = "pylon:";
        private static readonly Dictionary<string, List<Pylon>> ByRegion = new Dictionary<string, List<Pylon>>();
        private static readonly ConditionalWeakTable<Room, PylonView> Views = new ConditionalWeakTable<Room, PylonView>();

        internal static List<Pylon> Of(string region)
        {
            if (region == null) return new List<Pylon>();
            if (ByRegion.TryGetValue(region, out List<Pylon> l)) return l;
            ByRegion[region] = l = new List<Pylon>();
            foreach (object o in ContentDb.List(Stages.Region(region), "pylons"))
            {
                if (!(o is Dictionary<string, object> d)) continue;
                int[] t = ContentDb.Ints(d, "tile");
                l.Add(new Pylon { Region = region, Room = ContentDb.Str(d, "room", ""), Hint = t.Length == 2 ? new IntVector2(t[0], t[1]) : new IntVector2(-1, -1), Style = ContentDb.Int(d, "style", 0) });
            }
            return l;
        }

        internal static Pylon Find(string room)
        {
            int u = room?.IndexOf('_') ?? -1;
            return u <= 0 ? null : Of(room.Substring(0, u)).Find(y => y.Room == room);
        }

        internal static IEnumerable<Pylon> InRoom(Room room)
        {
            foreach (Pylon p in Of(room?.world?.region?.name))
                if (p.Room == room.abstractRoom.name) yield return p;
        }

        internal static bool Unlocked(RainWorldGame game, Pylon p) => game != null && Exists(game, p) && SaveFlags.Has(game, FlagPrefix + p.Room);

        internal static bool Exists(RainWorldGame game, Pylon p) => p != null
            && WorldMapData.LocationError(game, p.Region, p.Room) == null && BlockingBoss(game, p) == null;

        internal static void Unlock(RainWorldGame game, Pylon p)
        {
            if (game == null || SaveFlags.Has(game, FlagPrefix + p.Room)) return;
            SaveFlags.Set(game, FlagPrefix + p.Room);
            Log.Info($"pylon unlocked: {p}");
        }

        internal static string BlockingBoss(RainWorldGame game, Pylon p)
        {
            foreach (Bosses.BossDef d in Bosses.BossDirector.Defs)
                if (d.Room == p.Room && Bosses.BossDirector.Unavailable(game, d) == null && !Bosses.BossDirector.Defeated(game, d.Id)) return d.Id;
            return null;
        }

        private static Player _arriving;
        private static int _arriveTicks;

        internal static void DepartSound(Player p) => PlayerSys.PlayerSound.AtCenter(p, Audio.TerraSoundID.ItemN(6));

        internal static void ArriveSound(Player p)
        {
            _arriving = p;
            _arriveTicks = 0;
        }

        internal static void Tick(Player p)
        {
            if (p != _arriving) return;
            if (p.room != null && p.room.game.cameras[0].room == p.room) PlayerSys.PlayerSound.AtCenter(p, Audio.TerraSoundID.ItemN(6));
            else if (++_arriveTicks < 200) return;
            _arriving = null;
        }

        internal static void Visit(Player p)
        {
            if (p.dead || p.inShortcut || !(p.room.game.session is StoryGameSession)) return;
            foreach (Pylon y in InRoom(p.room))
                if (!Unlocked(p.room.game, y) && BlockingBoss(p.room.game, y) == null) Unlock(p.room.game, y);
        }

        internal static void OnRoomLoaded(Room room)
        {
            foreach (Pylon p in InRoom(room))
            {
                if (!p.Placed)
                {
                    Vector2Int? s = FindSpot(FineGrid.For(room), p.Hint);
                    if (!s.HasValue) { Log.Warn($"pylon: no spot near {p}"); continue; }
                    p.Sx = s.Value.x;
                    p.Sy = s.Value.y;
                    Log.Info($"pylon: {p}");
                }
                var v = new PylonView(p);
                Views.Remove(room);
                Views.Add(room, v);
                room.AddObject(v);
            }
        }

        private static Vector2Int? FindSpot(FineGrid g, IntVector2 hint)
        {
            int hx = hint.x < 0 ? g.Width / 2 : hint.x * 2, hy = hint.y < 0 ? g.Height / 2 : hint.y * 2;
            Vector2Int? best = null;
            int bestD = int.MaxValue;
            for (int sx = 2; sx < g.Width - W - 2; sx++)
                for (int sy = 2; sy < g.Height - H - 2; sy++)
                {
                    int d = Mathf.Abs(sx - hx) + Mathf.Abs(sy - hy);
                    if (d >= bestD || !Fits(g, sx, sy)) continue;
                    bestD = d;
                    best = new Vector2Int(sx, sy);
                }
            return best;
        }

        private static bool Fits(FineGrid g, int sx, int sy)
        {
            for (int a = 0; a < W; a++)
            {
                if (!g.OrigSolid(sx + a, sy - 1)) return false;
                for (int b = 0; b < H; b++)
                    if (g.OrigSolid(sx + a, sy + b) || g.IsProtectedTile(sx + a, sy + b)) return false;
            }
            return true;
        }

        internal static bool Covers(Pylon y, Vector2 pos) =>
            y.Placed && pos.x >= y.Sx * 10f && pos.x <= (y.Sx + W) * 10f && pos.y >= y.Sy * 10f && pos.y <= (y.Sy + H) * 10f;

        internal static Pylon Near(Player p)
        {
            if (p?.room == null) return null;
            Vector2 c = p.mainBodyChunk.pos;
            foreach (Pylon y in InRoom(p.room))
            {
                if (!y.Placed || !Unlocked(p.room.game, y)) continue;
                float dx = Mathf.Max(0f, Mathf.Max(y.Sx * 10f - c.x, c.x - (y.Sx + W) * 10f));
                float dy = Mathf.Max(0f, Mathf.Max(y.Sy * 10f - c.y, c.y - (y.Sy + H) * 10f));
                if (dx <= Reach * 10f && dy <= Reach * 10f) return y;
            }
            return null;
        }

        internal static Vector2 Feet(Pylon y) => new Vector2((y.Sx + 1.5f) * 10f, y.Sy * 10f + 5f);

        internal static string Teleport(Player p, Pylon target)
        {
            if (p?.room == null || p.dead || p.inShortcut) return "no player";
            if (RoomWarp.Busy || RegionWarp.Busy) return "busy";
            Pylon from = Near(p);
            if (from == null) return "not near a pylon";
            if (from == target) return "already here";
            if (!Unlocked(p.room.game, target)) return "target locked";
            Log.Info($"pylon teleport {from} -> {target}");
            if (target.Region != p.room.world.region?.name)
            {
                string why = RegionWarp.Start(p, target);
                if (why == null) DepartSound(p);
                return why;
            }
            if (p.room.world.GetAbstractRoom(target.Room) == null) return "no such room";
            return RoomWarp.Start(p, target.Room, room =>
            {
                if (!target.Placed) OnRoomLoaded(room);
                if (!target.Placed) return null;
                DepartSound(p);
                ArriveSound(p);
                return Feet(target);
            });
        }
    }

    internal sealed class PylonView : CosmeticSprite
    {
        private static readonly Color[] Lights =
        {
            new Color(0.05f, 0.8f, 0.3f), new Color(0.7f, 0.8f, 0.05f), new Color(0.7f, 0.5f, 0.9f), new Color(0.6f, 0.6f, 0.8f),
            new Color(0.4f, 0.4f, 1.15f), new Color(0.85f, 0.45f, 0.1f), new Color(0.8f, 0.8f, 1f), new Color(0.5f, 0.8f, 1.2f),
            new Color(0.95f, 0.92f, 0.62f),
        };

        internal readonly Pylon P;
        internal bool Shown;
        private LightSource _light;
        private float _frames;

        internal PylonView(Pylon p) { P = p; }

        private Color LightColor => Lights[Mathf.Clamp(P.Style, 0, Lights.Length - 1)];

        public override void Update(bool eu)
        {
            base.Update(eu);
            _frames += TerraScale.FramesPerTick;
            Shown = Pylons.Exists(room?.game, P);
            if (!Shown && _light != null)
            {
                _light.Destroy();
                _light = null;
            }
            if (Shown && _light == null && room != null)
            {
                Color c = LightColor;
                _light = new LightSource(new Vector2((P.Sx + 1.5f) * 10f, (P.Sy + 2.5f) * 10f), false, new Color(Mathf.Min(1f, c.r), Mathf.Min(1f, c.g), Mathf.Min(1f, c.b)), this) { setRad = 120f, setAlpha = 0.7f };
                room.AddObject(_light);
            }
        }

        public override void Destroy()
        {
            _light?.Destroy();
            base.Destroy();
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Pylons.W * Pylons.H + 1];
            for (int i = 0; i < sLeaser.sprites.Length; i++)
                sLeaser.sprites[i] = new FSprite("pixel") { anchorX = i < Pylons.W * Pylons.H ? 0f : 0.5f, anchorY = i < Pylons.W * Pylons.H ? 1f : 0.5f, scale = TerraScale.Px };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer c = newContatiner ?? rCam.ReturnFContainer("Midground");
            for (int i = sLeaser.sprites.Length - 1; i >= 0; i--)
            {
                sLeaser.sprites[i].RemoveFromContainer();
                c.AddChildAtIndex(sLeaser.sprites[i], 0);
            }
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (!Shown)
            {
                foreach (FSprite s in sLeaser.sprites) s.isVisible = false;
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
                return;
            }
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            Vector2 mid = new Vector2((P.Sx + 1.5f) * 10f, (P.Sy + 2f) * 10f);
            Color tint = room == null ? Color.white : TerraLight.Tint(room, rCam, mid);
            for (int a = 0; a < Pylons.W; a++)
                for (int b = 0; b < Pylons.H; b++)
                {
                    FSprite sp = sLeaser.sprites[a * Pylons.H + b];
                    string el = Core.Textures.Element("Images/Tiles_597", new RectInt(P.Style * 54 + a * 18, b * 18, 16, 16));
                    if (el == null) { sp.isVisible = false; continue; }
                    sp.element = Futile.atlasManager.GetElementWithName(el);
                    sp.SetPosition(new Vector2((P.Sx + a) * 10f, (P.Sy + Pylons.H - b) * 10f - 2f * TerraScale.Px) - cam);
                    sp.color = tint;
                    sp.isVisible = true;
                }
            FSprite cr = sLeaser.sprites[Pylons.W * Pylons.H];
            int frame = ((int)_frames + P.Sx + P.Sy) % 64 / 8;
            string ce = Core.Textures.Element("Images/Extra_181", new RectInt((3 + P.Style) * 30, frame * 46, 30, 46));
            if (ce != null)
            {
                float bob = Mathf.Sin(_frames / 60f * 2f * Mathf.PI / 5f);
                cr.element = Futile.atlasManager.GetElementWithName(ce);
                cr.SetPosition(new Vector2((P.Sx + 1.5f) * 10f, (P.Sy + Pylons.H) * 10f - (24f - bob * 4f) * TerraScale.Px) - cam);
                cr.color = new Color(0.86f, 0.86f, 0.9f, 0.7f);
                cr.isVisible = true;
            }
            else cr.isVisible = false;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
