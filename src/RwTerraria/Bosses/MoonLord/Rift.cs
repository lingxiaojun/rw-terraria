using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.Saves;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Bosses.MoonLord
{
    // 裂缝：虚空海上方的裂口，碰到就把玩家吸进裂隙空间（Boss 房），崩塌后弹回岸边。
    internal sealed class Rift : CosmeticSprite
    {
        private const int Rim = 28, Stars = 16, Motes = 48, SuckTicks = 50, HoldTicks = 90, SpitTicks = 20, FlyTicks = 45, CooldownTicks = 120;
        private const float Reach = 260f;
        private const int Body = 0, Star0 = 1, Mote0 = Star0 + Stars, Flash = Mote0 + Motes, Count = Flash + 1;
        private static readonly GameTable<Room, Rift> InRoom = new GameTable<Room, Rift>();
        private static readonly Color Deep = new Color(0.01f, 0.05f, 0.08f), Edge = new Color(0.4f, 1f, 0.85f);

        private sealed class Mote
        {
            internal Vector2 Pos, LastPos, Vel;
            internal float Life;
        }

        internal readonly Vector2 Center;
        private readonly Vector2 _landing;
        private readonly float _halfW, _halfH;
        private readonly Vector2[] _stars = new Vector2[Stars];
        private readonly Mote[] _motes = new Mote[Motes];
        private LightSource _light;
        private static bool _bounce;
        private Player _sucking, _held;
        private bool _ending;
        private int _suck, _hold, _spit, _fly, _cooldown;
        private float _time, _hover, _flash, _lastFlash;

        private Rift(Room room, Vector2 center, Vector2 landing, float halfW, float halfH)
        {
            this.room = room;
            _closed = Aftermath.Closed(room.game);
            Center = pos = lastPos = center;
            _landing = landing;
            _halfW = halfW;
            _halfH = halfH;
            for (int i = 0; i < Stars; i++) _stars[i] = new Vector2(Random.Range(-0.6f, 0.6f), Random.Range(-0.8f, 0.8f));
            for (int i = 0; i < Motes; i++) _motes[i] = new Mote();
        }

        internal static void Enable()
        {
            // 裂隙空间没有出口，预处理房间时按第 0 个出口取连通表会越界。
            On.RoomPreprocessor.ConnMapToString += (orig, gen, map) => map.Length == 0 ? gen + "|0|0|" : orig(gen, map);
            // 房间载入时泰拉存档可能还没接上，每拍补建。
            On.Room.Update += (orig, self) =>
            {
                orig(self);
                if (!TerraSession.Active || self.game == null) return;
                Ensure(self);
                RiftSpace.Ensure(self);
            };
            UI.NpcUi.HostAt.Add((p, mouse) => InRoom.TryGetValue(p.room, out Rift r) && r._closed && r.Near(p) && r.Over(mouse) ? r.ReturnHost(p) : null);
        }

        internal static void Return(Player p)
        {
            var cfg = ContentDb.Obj(BossDirector.Get("moon_lord")?.Def.Raw, "rift");
            int[] at = ContentDb.Ints(cfg, "at");
            Vector2 spot = new Vector2(at[0] * 20f + 10f, at[1] * 20f + 10f);
            TerraPlayerVisual.Hidden.Add(p);
            string err = RoomWarp.Start(p, ContentDb.Str(cfg, "room", ""), r => spot);
            if (err != null) TerraPlayerVisual.Hidden.Remove(p);
            _bounce = err == null;
            Log.Info($"rift: bounced back{(err != null ? " failed: " + err : "")}");
        }

        private UI.NpcUi.ChatHost ReturnHost(Player p)
        {
            var host = new UI.NpcUi.ChatHost
            {
                Id = "rift",
                Lines = { Lang.Get("msg.rift.returnAsk") },
                InReach = Near,
                Buttons = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("return", Lang.Get("msg.rift.returnYes")), new KeyValuePair<string, string>("close", VanillaDataSys.TerraLang.Interface(52)) },
            };
            host.OnPress = (id, who) =>
            {
                if (id == "return")
                {
                    UI.NpcUi.ChatText = Lang.Get("msg.rift.returnWarn");
                    host.Buttons = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("confirm", Lang.Get("msg.rift.returnConfirm")), new KeyValuePair<string, string>("cancel", Lang.Get("menu.cancel")) };
                    Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                    return;
                }
                UI.NpcUi.Close(who, id == "cancel");
                if (id == "cancel") return;
                _ending = true;
                _sucking = who;
            };
            return host;
        }

        private static void Ensure(Room room)
        {
            if (InRoom.TryGetValue(room, out Rift old) && !old.slatedForDeletetion) return;
            var cfg = ContentDb.Obj(BossDirector.Get("moon_lord")?.Def.Raw, "rift");
            if (room.abstractRoom.name != ContentDb.Str(cfg, "room", "")) return;
            int[] at = ContentDb.Ints(cfg, "at");
            if (at.Length != 2) return;
            int[] land = ContentDb.Ints(cfg, "landing");
            Vector2 center = new Vector2(at[0] * 20f + 10f, at[1] * 20f + 10f);
            Vector2 landing = land.Length == 2 ? room.MiddleOfTile(land[0], land[1]) + new Vector2(0f, 10f) : center + new Vector2(-200f, 0f);
            var r = new Rift(room, center, landing, ContentDb.Float(cfg, "width", 4f) * 10f, ContentDb.Float(cfg, "height", 10f) * 10f);
            InRoom.Remove(room);
            InRoom.Add(room, r);
            room.AddObject(r);
            Log.Info($"rift: in {room.abstractRoom.name} at {at[0]},{at[1]}");
        }

        private bool _closed;
        private float Size => _closed ? 0.3f : 1f;
        private float Open => Mathf.Max(_suck / (float)SuckTicks, _spit / (float)SpitTicks);

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (room == null) return;
            _closed = Aftermath.Closed(room.game);
            _time += 1f / 40f;
            _lastFlash = _flash;
            _flash = Mathf.Max(0f, _flash - 1f / 50f);
            Player p = TerraPlayers.Local(room);
            if (_bounce && p != null && !RoomWarp.Busy)
            {
                _bounce = false;
                _flash = 1f;
                _held = p;
                _hold = 0;
            }
            if (_held != null) Hold();
            else if (_fly > 0) Fly(p);
            if (_spit > 0) _spit--;
            bool hovered = p != null && Near(p) && Over(TerraInput.MouseRoom(room.game.cameras[0]));
            _hover = Mathf.MoveTowards(_hover, hovered ? 1f : 0f, 1f / 10f);
            if (UI.NpcUi.Host?.Id == "rift") _cooldown = CooldownTicks;
            else if (_cooldown > 0) _cooldown--;
            if (p != null && _sucking == null && _held == null && _fly == 0 && _cooldown == 0 && !RoomWarp.Busy && Near(p) && Touching(p))
            {
                if (_closed) UI.NpcUi.OpenHost(ReturnHost(p), p);
                else _sucking = p;
            }
            if (_sucking != null) Suck();
            foreach (Mote m in _motes)
            {
                m.LastPos = m.Pos;
                if (m.Life <= 0f)
                {
                    if (Random.value > 0.08f * Size * (1f + 2f * Open + _hover)) continue;
                    float a = Random.value * Mathf.PI * 2f;
                    m.Pos = m.LastPos = Center + Shape(a, 1f);
                    m.Vel = _sucking != null ? (Center - m.Pos) * 0.04f : new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(-1.2f, -0.4f));
                    m.Life = 1f;
                }
                m.Pos += m.Vel;
                m.Life -= 1f / 120f;
            }
            if (_light == null || _light.slatedForDeletetion)
            {
                _light = new LightSource(Center, false, Edge, this) { requireUpKeep = true };
                room.AddObject(_light);
            }
            _light.stayAlive = true;
            _light.setPos = Center;
            _light.setRad = (220f + 160f * Open) * Size + 60f * _hover;
            _light.setAlpha = 0.6f + 0.4f * Mathf.Max(_hover, Open);
        }

        private void Hold()
        {
            Player p = _held;
            if (p.dead || p.room != room) { Release(p); return; }
            p.SuperHardSetPosition(Center);
            foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
            if (++_hold < HoldTicks) return;
            Release(p);
            _spit = SpitTicks;
            _fly = 1;
            Audio.TerraSound.Play(Audio.TerraSoundID.ItemN(8), room, Center, 0.3f);
            Log.Info("rift: player ejected");
        }

        private void Fly(Player p)
        {
            if (p == null || p.dead || p.room != room) { _fly = 0; return; }
            float t = (float)_fly / FlyTicks;
            p.SuperHardSetPosition(Vector2.Lerp(Center, _landing, t) + new Vector2(0f, 160f * 4f * t * (1f - t)));
            foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
            if (++_fly <= FlyTicks) return;
            _fly = 0;
            foreach (BodyChunk c in p.bodyChunks) c.vel = new Vector2(Mathf.Sign(_landing.x - Center.x) * 2f, 0f);
        }

        private void Release(Player p)
        {
            TerraPlayerVisual.Hidden.Remove(p);
            _held = null;
        }

        private bool Near(Player p) => !p.dead && !PlayerSys.EchoPowers.Lingering(p) && p.room == room && (p.mainBodyChunk.pos - Center).magnitude < Reach;

        private bool Touching(Player p)
        {
            Vector2 d = p.mainBodyChunk.pos - Center;
            float w = _halfW * Size + 10f, h = _halfH * Size + 10f;
            return d.x * d.x / (w * w) + d.y * d.y / (h * h) < 1f;
        }

        private bool Over(Vector2 mouse)
        {
            if (TerraInput.UiCapturesMouse || room.game.cameras[0].room != room) return false;
            Vector2 d = mouse - Center;
            float w = Mathf.Max(_halfW * 1.5f, 30f) * Size + 20f, h = _halfH * Size + 20f;
            return d.x * d.x / (w * w) + d.y * d.y / (h * h) < 1f;
        }

        private void Suck()
        {
            Player p = _sucking;
            if (p.dead || p.room != room) { _sucking = null; _suck = 0; return; }
            if (_suck < SuckTicks)
            {
                _suck++;
                Vector2 to = Vector2.Lerp(p.mainBodyChunk.pos, Center, 0.02f + 0.1f * Open * Open);
                p.SuperHardSetPosition(to);
                foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
                if (_suck == 1) Audio.TerraSound.Play(Audio.TerraSoundID.ItemN(8), room, Center, -0.6f);
                if (_suck == SuckTicks && _ending) Aftermath.End(room.game);
                else if (_suck == SuckTicks)
                {
                    Boss boss = BossDirector.Get("moon_lord");
                    string err = RoomWarp.Start(p, boss.Def.Room, RiftSpace.Landing);
                    Log.Info($"rift: entering {boss.Def.Room}{(err != null ? " failed: " + err : "")}");
                }
                return;
            }
            if (!RoomWarp.Busy) { _sucking = null; _suck = 0; }
        }

        private Vector2 Shape(float a, float k)
        {
            float s = Mathf.Sin(a), jag = 1f + 0.12f * Mathf.Sin(a * 7f + _time * 1.7f) * Mathf.Sin(a * 3f - _time * 1.1f);
            float w = _halfW * Size * (1f + 2f * Open + 0.4f * _hover) * (1f + 0.06f * Mathf.Sin(_time * 1.3f));
            return new Vector2(w * s * Mathf.Pow(Mathf.Abs(s), 0.6f), _halfH * Size * (1f + 0.3f * Open) * Mathf.Cos(a)) * jag * k;
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Count];
            var tris = new TriangleMesh.Triangle[Rim * 3];
            for (int i = 0; i < Rim; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % Rim;
                tris[i * 3] = new TriangleMesh.Triangle(0, a, b);
                tris[i * 3 + 1] = new TriangleMesh.Triangle(a, b, a + Rim);
                tris[i * 3 + 2] = new TriangleMesh.Triangle(b, b + Rim, a + Rim);
            }
            sLeaser.sprites[Body] = new TriangleMesh("Futile_White", tris, true);
            for (int i = 0; i < Stars; i++) sLeaser.sprites[Star0 + i] = new FSprite("pixel") { scale = 2f, color = Color.white };
            for (int i = 0; i < Motes; i++) sLeaser.sprites[Mote0 + i] = new FSprite("pixel") { scale = 3f, color = Edge };
            sLeaser.sprites[Flash] = new FSprite("Futile_White") { anchorX = 0f, anchorY = 0f, color = Color.Lerp(Edge, Color.white, 0.7f) };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer back = rCam.ReturnFContainer("Background");
            for (int i = 0; i < Count; i++)
            {
                sLeaser.sprites[i].RemoveFromContainer();
                (i == Flash ? rCam.ReturnFContainer("Bloom") : back).AddChild(sLeaser.sprites[i]);
            }
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            Vector2 c = Center - camPos;
            var body = (TriangleMesh)sLeaser.sprites[Body];
            body.MoveVertice(0, c);
            body.verticeColors[0] = Deep;
            Color rim = Color.Lerp(Edge, Color.white, Mathf.Max(_hover * 0.5f, Open * 0.7f));
            for (int i = 0; i < Rim; i++)
            {
                float a = i * Mathf.PI * 2f / Rim;
                body.MoveVertice(1 + i, c + Shape(a, 0.8f));
                body.verticeColors[1 + i] = Deep;
                body.MoveVertice(1 + Rim + i, c + Shape(a, 1f));
                body.verticeColors[1 + Rim + i] = rim;
            }
            for (int i = 0; i < Stars; i++)
            {
                FSprite s = sLeaser.sprites[Star0 + i];
                Vector2 at = Shape(Mathf.Atan2(_stars[i].x, _stars[i].y), 1f);
                s.SetPosition(c + new Vector2(at.x * Mathf.Abs(_stars[i].x), at.y * Mathf.Abs(_stars[i].y)));
                s.isVisible = !_closed || i % 4 == 0;
                s.alpha = 0.3f + 0.7f * Mathf.Abs(Mathf.Sin(_time * (0.7f + i * 0.13f) + i));
            }
            for (int i = 0; i < Motes; i++)
            {
                Mote m = _motes[i];
                FSprite s = sLeaser.sprites[Mote0 + i];
                s.isVisible = m.Life > 0f;
                s.SetPosition(Vector2.Lerp(m.LastPos, m.Pos, timeStacker) - camPos);
                s.alpha = m.Life;
            }
            FSprite flash = sLeaser.sprites[Flash];
            float f = Mathf.Lerp(_lastFlash, _flash, timeStacker);
            flash.isVisible = f > 0.001f;
            flash.alpha = f;
            flash.SetPosition(-20f, -20f);
            flash.scaleX = (rCam.sSize.x + 40f) / 16f;
            flash.scaleY = (rCam.sSize.y + 40f) / 16f;
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
