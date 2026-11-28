using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 同行的族过业力门：开门、关中门改成判全族，等族人时在头像栏显示族猫。
    internal static class ClanGate
    {
        private static readonly GameTable<RegionGate, Waiting> waits = new GameTable<RegionGate, Waiting>();
        private sealed class Waiting { internal long At = -1; internal readonly HashSet<Cat> Missing = new HashSet<Cat>(); }

        internal static bool With(Clan clan, RainWorldGame game) => Roster.Of(game).Following == clan.Id;

        internal static void Enable()
        {
            On.RegionGate.PlayersInZone += (orig, self) =>
            {
                int zone = orig(self);
                if (zone < 1 || zone > 2) return zone;
                Waiting w = waits.GetOrCreateValue(self);
                w.Missing.Clear();
                foreach (Cat cat in Cats(self)) if (!Inside(self, cat, zone) && (cat.Body.pos.room == self.room.abstractRoom.index || cat.Clan.Life.Coming(cat, self.room.abstractRoom))) w.Missing.Add(cat);
                if (w.Missing.Count == 0) return zone;
                w.At = self.room.game.clock;
                return -1;
            };
            On.RegionGate.AllPlayersThroughToOtherSide += (orig, self) =>
            {
                bool through = orig(self);
                if (through && ClanRooms.Barred(self.room.abstractRoom)) Roster.Of(self.room.game).Following = -1;
                return through && Cats(self).All(c => Through(self, c));
            };
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                orig(self, cam);
                if (self.owner is Player && self.jollyMeter == null) self.AddPart(new Roll(self, self.fContainers[1]));
            };
        }

        private static IEnumerable<Cat> Cats(RegionGate gate)
        {
            RainWorldGame game = gate.room.game;
            if (!Clans.Eligible(game.world) || ClanRooms.Barred(gate.room.abstractRoom)) return Enumerable.Empty<Cat>();
            return Clans.Present(game).Where(c => With(c, game)).SelectMany(c => c.Cats)
                .Where(c => c.Living && c.Body != null && !(c.Body.realizedCreature is Player p && p.onBack != null));
        }

        private static IEnumerable<IntVector2> Tiles(Room room, AbstractCreature body) =>
            body.realizedCreature is Creature c && c.room == room && !c.inShortcut ? c.bodyChunks.Select(b => room.GetTilePosition(b.pos)) : new[] { body.pos.Tile };

        private static int Zone(Room room, int x) => x < room.TileWidth / 2 - 8 ? 0 : x < room.TileWidth / 2 ? 1 : x < room.TileWidth / 2 + 8 ? 2 : 3;
        private static bool OnDoor(IntVector2 t) => t.y >= 8 && t.y <= 16 && t.x >= 14 && t.x <= 33 && (t.x - 14) % 9 <= 1;

        internal static WorldCoordinate? Station(MoreSlugcats.SlugNPCAI ai, Cat cat)
        {
            Room room = ai.cat.room;
            if (room?.regionGate == null || !With(cat.Clan, room.game) || !(room.game.Players.FirstOrDefault()?.realizedCreature is Player you) || you.room != room) return null;
            IntVector2 at = room.GetTilePosition(you.mainBodyChunk.pos);
            int zone = Zone(room, at.x);
            if (zone != 1 && zone != 2) return null;
            int slot = cat.Clan.Cats.IndexOf(cat), lo = zone == 1 ? room.TileWidth / 2 - 8 : room.TileWidth / 2;
            for (int k = 0; k < 8; k++)
            {
                IntVector2 t = new IntVector2(lo + (2 * slot + k) % 8, at.y);
                WorldCoordinate w = PlayerSys.Followers.Reachable(ai.cat, t);
                if (Zone(room, w.x) == zone && !OnDoor(w.Tile)) return w;
            }
            return null;
        }

        private static bool Inside(RegionGate gate, Cat cat, int zone)
        {
            Room room = gate.room;
            if (cat.Body.pos.room != room.abstractRoom.index || cat.Body.realizedCreature?.inShortcut == true) return false;
            return Tiles(room, cat.Body).All(t => Zone(room, t.x) == zone && !OnDoor(t));
        }

        private static bool Through(RegionGate gate, Cat cat)
        {
            Room room = gate.room;
            if (cat.Body.pos.room != room.abstractRoom.index) return true;
            if (cat.Body.realizedCreature?.inShortcut == true) return false;
            return Tiles(room, cat.Body).All(t => gate.letThroughDir ? t.x >= room.TileWidth / 2 + 3 : t.x <= room.TileWidth / 2 - 4);
        }

        private sealed class Roll : HUD.HudPart
        {
            private readonly FContainer _container;
            private readonly Dictionary<Cat, Icon> _icons = new Dictionary<Cat, Icon>();
            private Vector2 _pos;
            private float _fade, _lastFade;
            private int _counter;

            private sealed class Icon
            {
                internal FSprite Sprite, Gradient;
                internal Vector2 Pos, LastPos;
                internal float Rad = 1f;
                internal int BlinkRed;
                internal Color Color;
            }

            internal Roll(HUD.HUD hud, FContainer container) : base(hud)
            {
                _container = container;
                _pos = new Vector2(Custom.rainWorld.options.ScreenSize.x - 90f, 100f);
            }

            public override void Update()
            {
                base.Update();
                _lastFade = _fade;
                Player owner = hud.owner as Player;
                RegionGate gate = owner?.room?.regionGate;
                Waiting w = gate != null && waits.TryGetValue(gate, out Waiting got) && owner.room.game.clock - got.At <= 1 ? got : null;
                if (hud.foodMeter != null) _pos = new Vector2(Custom.rainWorld.options.ScreenSize.x - hud.foodMeter.pos.x - 75f + 2f * 30f, hud.foodMeter.pos.y);
                _fade = w != null ? 1f : Mathf.Max(0f, _fade - 0.05f);
                _counter = _fade > 0f ? _counter + 1 : 0;
                List<Cat> cats = gate == null ? new List<Cat>() : Cats(gate).ToList();
                foreach (Cat gone in _icons.Keys.Where(c => !cats.Contains(c)).ToList()) { Remove(_icons[gone]); _icons.Remove(gone); }
                for (int i = 0; i < cats.Count; i++)
                {
                    if (!_icons.TryGetValue(cats[i], out Icon icon)) _icons[cats[i]] = icon = Add(cats[i]);
                    icon.LastPos = icon.Pos;
                    icon.Pos = _pos - new Vector2(i * 30f, 0f);
                    icon.Color = ColorOf(cats[i]);
                    if (w != null && w.Missing.Contains(cats[i])) icon.BlinkRed = 20;
                    icon.Rad = Custom.LerpAndTick(icon.Rad, Custom.LerpMap(_fade, 0f, 0.79f, 0.79f, 1f, 1.3f), 0.12f, 0.1f);
                    if (icon.BlinkRed > 0)
                    {
                        icon.BlinkRed--;
                        icon.Rad *= Mathf.SmoothStep(1.1f, 0.85f, _counter % 20 / 20f);
                        icon.Color = Color.Lerp(icon.Color, JollyCoop.JollyCustom.GenerateClippedInverseColor(icon.Color), icon.Rad / 4f);
                    }
                    icon.Sprite.scale = icon.Rad;
                    icon.Gradient.scale = 3.75f * icon.Rad;
                }
            }

            public override void Draw(float timeStacker)
            {
                base.Draw(timeStacker);
                float fade = Mathf.Lerp(_lastFade, _fade, timeStacker);
                foreach (Icon icon in _icons.Values)
                {
                    Vector2 at = Vector2.Lerp(icon.LastPos, icon.Pos, timeStacker);
                    icon.Sprite.SetPosition(at);
                    icon.Gradient.SetPosition(at);
                    icon.Sprite.alpha = fade;
                    icon.Gradient.alpha = Mathf.SmoothStep(0f, 1f, fade) * 0.45f;
                    icon.Sprite.color = icon.Color;
                }
            }

            public override void ClearSprites()
            {
                base.ClearSprites();
                foreach (Icon icon in _icons.Values) Remove(icon);
                _icons.Clear();
            }

            private Icon Add(Cat cat)
            {
                Color color = ColorOf(cat);
                var icon = new Icon { Sprite = new FSprite("Kill_Slugcat"), Gradient = new FSprite("Futile_White") { shader = hud.rainWorld.Shaders["FlatLight"], alpha = 0f }, Color = color };
                icon.Gradient.color = JollyCoop.JollyCustom.ColorClamp(color, -1f, 360f, 60f);
                icon.Sprite.alpha = 0f;
                _container.AddChild(icon.Gradient);
                _container.AddChild(icon.Sprite);
                icon.Pos = icon.LastPos = _pos;
                return icon;
            }

            private static void Remove(Icon icon)
            {
                icon.Sprite.RemoveFromContainer();
                icon.Gradient.RemoveFromContainer();
            }

            private static Color ColorOf(Cat cat) => cat.Body?.realizedCreature is Player p && Slugcats.Adult(p) ? Slugcats.ColorOf(p) : PlayerGraphics.SlugcatColor(new SlugcatStats.Name(cat.Class));
        }
    }
}
