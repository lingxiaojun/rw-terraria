using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal struct MapIcon
    {
        internal Vector2 At, Half;
        internal string Text;
        internal Pylon Pylon;
    }

    internal sealed class MapCanvas
    {
        private static readonly Color Frame = new Color(0.33f, 0.4f, 0.52f, 0.85f), Hollow = new Color(0f, 0f, 0f, 0.9f), Pick = new Color(1f, 0.85f, 0.45f, 1f);
        private readonly FContainer _c = new FContainer(), _icons = new FContainer();
        private TriangleMesh _mesh;
        private string _meshElement;
        private static readonly Vector2[] Rim = { new Vector2(-2f, 0f), new Vector2(2f, 0f), new Vector2(0f, -2f), new Vector2(0f, 2f) };
        private readonly List<FSprite> _pool = new List<FSprite>();
        private readonly List<AbstractCreature> _company = new List<AbstractCreature>();
        private int _used;

        internal Vector2 ScreenCenter, MapCenter;
        internal float Z = 2f;
        internal Rect Clip;
        internal bool Pipes;
        internal HashSet<string> Sky;
        internal int SkyHover = -1;
        internal readonly List<MapIcon> Icons = new List<MapIcon>();

        internal MapCanvas(FContainer parent)
        {
            parent.AddChild(_c);
            parent.AddChild(_icons);
        }

        internal Vector2 ToScreen(Vector2 map) => new Vector2(ScreenCenter.x + (map.x - MapCenter.x) * Z, ScreenCenter.y - (map.y - MapCenter.y) * Z);
        internal Vector2 ToMap(Vector2 screen) => new Vector2(MapCenter.x + (screen.x - ScreenCenter.x) / Z, MapCenter.y - (screen.y - ScreenCenter.y) / Z);

        internal void Hide()
        {
            _c.isVisible = false;
            _icons.isVisible = false;
            Icons.Clear();
        }

        internal void Draw(RegionMap m, Player p, float alpha, float iconScale, float fade = 1f)
        {
            _c.isVisible = _icons.isVisible = true;
            Icons.Clear();
            _used = 0;
            if (m != null) DrawMesh(m, alpha);
            else if (_mesh != null) _mesh.isVisible = false;
            if (m != null && Sky != null) DrawSky(m);
            if (m != null) DrawIcons(m, p, iconScale, Mathf.Max(alpha, 0.5f * fade));
            for (int i = _used; i < _pool.Count; i++) _pool[i].isVisible = false;
        }

        private void DrawMesh(RegionMap m, float alpha)
        {
            if (_meshElement != m.Element)
            {
                _mesh?.RemoveFromContainer();
                var tris = new[] { new TriangleMesh.Triangle(0, 1, 2), new TriangleMesh.Triangle(1, 2, 3) };
                _mesh = new TriangleMesh(m.Element, tris, false);
                _c.AddChild(_mesh);
                _meshElement = m.Element;
            }
            Vector2 a = ToMap(new Vector2(Clip.xMin, Clip.yMax)), b = ToMap(new Vector2(Clip.xMax, Clip.yMin));
            float x0 = Mathf.Clamp(a.x, 0f, m.W), y0 = Mathf.Clamp(a.y, 0f, m.H), x1 = Mathf.Clamp(b.x, 0f, m.W), y1 = Mathf.Clamp(b.y, 0f, m.H);
            if (x1 <= x0 || y1 <= y0) { _mesh.isVisible = false; return; }
            _mesh.isVisible = true;
            _mesh.alpha = alpha;
            Vector2[] corners = { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x0, y1), new Vector2(x1, y1) };
            for (int i = 0; i < 4; i++)
            {
                Vector2 s = ToScreen(corners[i]);
                _mesh.MoveVertice(i, new Vector2(s.x, Ui.H - s.y));
                _mesh.UVvertices[i] = new Vector2(corners[i].x / m.W, corners[i].y / m.H);
            }
            _mesh.Refresh();
        }

        private FSprite Next()
        {
            if (_used == _pool.Count)
            {
                FSprite s = Ui.Sprite(_icons);
                s.anchorX = s.anchorY = 0.5f;
                _pool.Add(s);
            }
            return _pool[_used++];
        }

        private bool Inside(Vector2 s, float margin) =>
            s.x >= Clip.xMin - margin && s.x <= Clip.xMax + margin && s.y >= Clip.yMin - margin && s.y <= Clip.yMax + margin;

        private bool Put(FAtlasElement e, Vector2 at, float scale, Color color, bool flipX = false)
        {
            if (!Inside(at, 0f)) return false;
            FSprite s = Next();
            if (s.element != e) s.element = e;
            s.scaleX = scale * (flipX ? -1f : 1f);
            s.scaleY = scale;
            s.rotation = 0f;
            s.x = Mathf.Round(at.x);
            s.y = Ui.H - Mathf.Round(at.y);
            s.color = color;
            s.isVisible = true;
            return true;
        }

        private void Icon(Vector2 at, Vector2 size, float scale, string text, Pylon pylon = null) =>
            Icons.Add(new MapIcon { At = at, Half = size * scale / 2f, Text = text, Pylon = pylon });

        private void Line(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 sa = ToScreen(a), sb = ToScreen(b);
            if (!Inside(sa, 0f) && !Inside(sb, 0f)) return;
            FSprite s = Next();
            s.element = Futile.atlasManager.GetElementWithName("pixel");
            Vector2 mid = (sa + sb) / 2f;
            s.x = mid.x;
            s.y = Ui.H - mid.y;
            s.scaleX = Vector2.Distance(sa, sb);
            s.scaleY = width;
            s.rotation = Mathf.Atan2(sb.y - sa.y, sb.x - sa.x) * Mathf.Rad2Deg;
            s.color = color;
            s.isVisible = true;
        }

        // 飞不进的房间画成黑底框，指着的可飞房间描金边
        private void DrawSky(RegionMap m)
        {
            for (int i = 0; i < m.RoomCount; i++)
            {
                int room = m.FirstRoom + i;
                Rect r = m.RoomRect(room);
                Vector2 a = ToScreen(new Vector2(r.xMin, r.yMax)), b = ToScreen(new Vector2(r.xMax, r.yMin));
                if (b.x < Clip.xMin || a.x > Clip.xMax || b.y < Clip.yMin || a.y > Clip.yMax) continue;
                if (Sky.Contains(m.RoomName(i)))
                {
                    if (room != SkyHover) continue;
                    Box(a.x - 2f, a.y - 2f, b.x + 2f, a.y, Pick);
                    Box(a.x - 2f, b.y, b.x + 2f, b.y + 2f, Pick);
                    Box(a.x - 2f, a.y, a.x, b.y, Pick);
                    Box(b.x, a.y, b.x + 2f, b.y, Pick);
                    continue;
                }
                Box(a.x, a.y, b.x, b.y, Frame);
                if (b.x - a.x > 2f && b.y - a.y > 2f) Box(a.x + 1f, a.y + 1f, b.x - 1f, b.y - 1f, Hollow);
            }
        }

        private void Box(float x0, float y0, float x1, float y1, Color color)
        {
            FSprite s = Next();
            s.element = Futile.atlasManager.GetElementWithName("pixel");
            s.rotation = 0f;
            s.x = (x0 + x1) / 2f;
            s.y = Ui.H - (y0 + y1) / 2f;
            s.scaleX = x1 - x0;
            s.scaleY = y1 - y0;
            s.color = color;
            s.isVisible = true;
        }

        private void DrawPipes(RegionMap m, float s, float alpha)
        {
            var mouth = new Color(1f, 0.85f, 0.4f, alpha);
            FAtlasElement dot = Futile.atlasManager.GetElementWithName("pixel");
            foreach (RegionMap.Link k in m.Links)
            {
                bool ea = m.Explored(k.AtA) > 0f, eb = m.Explored(k.AtB) > 0f;
                if (ea && eb) Line(k.AtA, k.AtB, Mathf.Max(1f, s * 1.5f), new Color(1f, 0.9f, 0.6f, alpha * 0.6f));
                for (int end = 0; end < 2; end++)
                {
                    if (!(end == 0 ? ea : eb)) continue;
                    Vector2 sc = ToScreen(end == 0 ? k.AtA : k.AtB);
                    if (!Put(dot, sc, 6f * s, mouth)) continue;
                    string name = m.RoomName((end == 0 ? k.B : k.A) - m.FirstRoom);
                    Icons.Add(new MapIcon { At = sc, Half = new Vector2(5f, 5f) * s, Text = Lang.Get("map.pipe", "room", name) });
                }
            }
        }

        private sealed class Mark
        {
            internal Vector2 Map, Size;
            internal FAtlasElement Element;
            internal Color Color;
            internal string Text;
            internal Pylon Pylon;
        }

        private const int MarksEvery = 40;
        private readonly List<Mark> _marks = new List<Mark>();
        private struct Folk { internal Resident Who; internal int Room; internal FAtlasElement Element; internal Vector2 Size; internal string Name; }
        private readonly List<Folk> _folk = new List<Folk>();
        private RegionMap _marksMap;
        private int _marksRoom = -1, _marksAt;

        private void DrawIcons(RegionMap m, Player p, float s, float alpha)
        {
            if (Pipes && Sky == null) DrawPipes(m, s, alpha);
            var white = new Color(1f, 1f, 1f, alpha);
            RainWorldGame game = p.room?.game ?? p.abstractCreature.world.game;
            int here = p.abstractCreature.Room.index;
            if (m != _marksMap || here != _marksRoom || Mathf.Abs(game.clock - _marksAt) >= MarksEvery)
            {
                BuildMarks(m, game);
                _marksMap = m;
                _marksRoom = here;
                _marksAt = game.clock;
            }
            foreach (Mark k in _marks)
            {
                Vector2 at = ToScreen(k.Map);
                if (Put(k.Element, at, s, new Color(k.Color.r, k.Color.g, k.Color.b, alpha))) Icon(at, k.Size, s, k.Text, k.Pylon);
            }
            NpcWorld w = NpcWorld.For(game);
            foreach (Folk f in _folk)
            {
                Resident r = f.Who;
                Vector2 feet;
                if (w != null && w.Live.TryGetValue(r, out TownNpc live)) feet = live.FeetRoom;
                else if (r.X >= 0f) feet = new Vector2(r.X * Core.TerraScale.Px, game.world.GetAbstractRoom(f.Room).size.y * 20f - r.Y * Core.TerraScale.Px);
                else feet = game.world.GetAbstractRoom(f.Room).size.ToVector2() * 10f;
                Vector2 at = ToScreen(m.ToMap(f.Room, feet + new Vector2(0f, 20f)));
                if (Put(f.Element, at, s, white)) Icon(at, f.Size, s, f.Name);
            }
            DrawCompany(m, p, s, alpha);
            if (p.room != null && p.room.world.region?.name == m.Region)
            {
                Vector2 at = ToScreen(m.ToMap(p.room.abstractRoom.index, p.mainBodyChunk.pos));
                if (Inside(at, 0f))
                {
                    DrawHead(p, at, s, alpha);
                    Icon(at, new Vector2(40f, 28f), s, Lang.Get("map.icon.you"));
                }
            }
        }

        private void BuildMarks(RegionMap m, RainWorldGame game)
        {
            _marks.Clear();
            _folk.Clear();
            void Add(Vector2 map, FAtlasElement e, Vector2 size, Color color, string text, Pylon pylon = null) =>
                _marks.Add(new Mark { Map = map, Element = e, Size = size, Color = color, Text = text, Pylon = pylon });
            HUD.Map.MapData data = m.Source.mapData;
            string den = (game.session as StoryGameSession)?.saveState.denPosition;
            const string bedTex = "Images/UI/SpawnBed";
            foreach (HUD.Map.MapData.ShelterData sh in data.shelterData ?? new HUD.Map.MapData.ShelterData[0])
            {
                Vector2 mp = m.ToMap(sh.roomIndex, sh.markerPos);
                if (m.Explored(mp) <= 0f) continue;
                bool isDen = m.RoomName(sh.roomIndex - m.FirstRoom) == den;
                Add(mp, Textures.Get(bedTex), Textures.Size(bedTex), isDen ? Color.white : new Color(0.75f, 0.75f, 0.75f), Lang.Get(isDen ? "map.icon.den" : "map.icon.shelter"));
            }
            if (PlayerSys.BedSleep.Spot(game, out string bedRoom, out Vector2 bedPos) && bedRoom == den && game.world?.region?.name == m.Region && game.world.GetAbstractRoom(den) is AbstractRoom bed)
            {
                Vector2 mp = m.ToMap(bed.index, bedPos);
                if (m.Explored(mp) > 0f) Add(mp, Textures.Get(bedTex), Textures.Size(bedTex), Color.white, Lang.Get("map.icon.bed"));
            }
            foreach (HUD.Map.MapData.GateData g in data.gateData ?? new HUD.Map.MapData.GateData[0])
            {
                Rect r = m.RoomRect(g.roomIndex);
                if (m.Explored(r.center) <= 0f) continue;
                string gate = m.RoomName(g.roomIndex - m.FirstRoom);
                int need = Progression.Gates.Requirement(gate, m.Region);
                if (need <= 0) continue;
                FAtlasElement e = Futile.atlasManager.GetElementWithName("smallKarmaNoRing" + Mathf.Clamp(need - 1, 0, 4));
                string other = Progression.Gates.OtherRegion(gate, m.Region);
                string name = other != null ? Region.GetRegionFullName(other, game.StoryCharacter) : gate;
                if (game.rainWorld.inGameTranslator != null) name = game.rainWorld.inGameTranslator.Translate(name);
                Add(r.center, e, new Vector2(e.sourceSize.x, e.sourceSize.y), Color.white, Lang.Get("map.icon.gate", "region", name, "karma", need));
            }
            foreach (Pylon y in Pylons.Of(m.Region))
            {
                if (!Pylons.Unlocked(game, y)) continue;
                int room = m.RoomIndex(y.Room);
                if (room < 0) continue;
                const string tex = "Images/Extra_182";
                Add(m.ToMap(room, y.Base + new Vector2(0f, 20f)), Textures.Part(tex, 0, 0, 30, (int)Textures.Size(tex).y), new Vector2(30f, Textures.Size(tex).y), Color.white,
                    Lang.Get("map.icon.pylon", "room", y.Room), y);
            }
            if (Meteorites.Mark(game, out string meteor, out Vector2 meteorPos) && m.RoomIndex(meteor) is int at && at >= 0)
            {
                const string tex = "Images/Item_116";
                Add(m.ToMap(at, meteorPos), Textures.Get(tex), Textures.Size(tex), Color.white, Lang.Get("map.icon.meteorite", "room", meteor));
            }
            NpcWorld w = NpcWorld.For(game);
            if (w == null) return;
            foreach (Resident r in w.Residents)
            {
                NpcDef def = r.Def;
                if (!r.Alive || r.Room == null || def == null || def.Head <= 0) continue;
                int room = m.RoomIndex(r.Room);
                if (room < 0) continue;
                string tex = IdStrings.Of("Images/NPC_Head_", def.Head);
                _folk.Add(new Folk { Who = r, Room = room, Element = Textures.Get(tex), Size = Textures.Size(tex), Name = r.FullName });
            }
        }

        private void DrawCompany(RegionMap m, Player p, float s, float alpha)
        {
            _company.Clear();
            PlayerSys.Followers.Company(p, _company);
            var rim = new Color(0f, 0f, 0f, alpha);
            foreach (AbstractCreature ac in _company)
            {
                AbstractRoom room = ac.Room;
                if (ac.InDen || room == null || room.offScreenDen || ac.world.region?.name != m.Region) continue;
                Creature c = ac.realizedCreature;
                Vector2 pos = c?.room?.abstractRoom == room && !c.inShortcut ? c.mainBodyChunk.pos
                    : ac.pos.x >= 0 && ac.pos.y >= 0 ? new Vector2(ac.pos.x * 20f + 10f, ac.pos.y * 20f + 10f) : room.size.ToVector2() * 10f;
                Vector2 at = ToScreen(m.ToMap(room.index, pos));
                if (!Inside(at, 0f)) continue;
                FAtlasElement e = CreatureIcon.Of(ac, out Color color);
                foreach (Vector2 o in Rim) Put(e, at + o * s, s, rim);
                color.a = alpha;
                Put(e, at, s, color);
                Icon(at, e.sourceSize, s, Combat.CreatureNames.Get(Creatures.Monsters.Of(ac)));
            }
        }

        private void DrawHead(Player p, Vector2 at, float s, float alpha)
        {
            PlayerSys.TerraAppearance look = Saves.CharacterStore.Current.Look;
            int helmet = Mathf.Max(0, PlayerInventory.For(p).LookArmor(0)?.Def?.HeadSlot ?? 0);
            var armor = new PlayerSys.ArmorLook { Head = helmet };
            bool left = PlayerSys.TerraPlayerState.For(p).Direction < 0;
            FAtlasElement Part(string tex) => Textures.Part(tex, 0, 0, 40, 28);
            Color C(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, alpha);
            FAtlasElement head = Part("Images/Player_0_0");
            Color rim = new Color(0f, 0f, 0f, alpha);
            foreach (Vector2 o in Rim) Put(head, at + o * s, s, rim, left);
            Put(head, at, s, C(look.Skin), left);
            Put(Part("Images/Player_0_1"), at, s, new Color(1f, 1f, 1f, alpha), left);
            Put(Part("Images/Player_0_2"), at, s, C(look.Eyes), left);
            if (helmet == 0 || helmet == RwItems.VultureMask)
            {
                Put(Part(look.HairPath(false)), at, s, C(look.Hair), left);
                if (helmet == RwItems.VultureMask)
                {
                    FAtlasElement mask = Textures.Get(PlayerInventory.For(p).LookArmor(0).Texture);
                    Put(mask, at + new Vector2((left ? -4f : 4f) * s, 0f), 18f * s / mask.sourcePixelSize.y, new Color(1f, 1f, 1f, alpha), left);
                }
                return;
            }
            if (armor.HatHairShown) Put(Part(look.HairPath(true)), at, s, C(look.Hair), left);
            Put(Part(PlayerSys.ArmorLook.HeadPath(helmet, PlayerSys.TerraPlayerState.For(p).CentiPlates)), at, s, new Color(1f, 1f, 1f, alpha), left);
            if (armor.FullHairShown) Put(Part(look.HairPath(false)), at, s, C(look.Hair), left);
        }

        internal bool Hover(Vector2 mouse, out MapIcon icon)
        {
            icon = default;
            bool found = false;
            for (int i = Icons.Count - 1; i >= 0; i--)
            {
                MapIcon c = Icons[i];
                if (Mathf.Abs(mouse.x - c.At.x) > Mathf.Max(c.Half.x, 6f) || Mathf.Abs(mouse.y - c.At.y) > Mathf.Max(c.Half.y, 6f)) continue;
                if (c.Pylon != null) { icon = c; return true; }
                if (!found) { icon = c; found = true; }
            }
            return found;
        }
    }
}
