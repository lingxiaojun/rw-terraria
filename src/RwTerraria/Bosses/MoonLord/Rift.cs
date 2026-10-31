using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.Bosses.MoonLord
{
    // 裂缝（boss.json 的 rift）：月亮领主出场前悬在虚空流体上方的竖直裂口，深处偶尔睁眼盯着玩家；被玩家打中 hits 次即撕开、残影从中出场，
    // 战斗中留作背景，打败时（全屏白光最亮）消失。
    internal sealed class Rift : CosmeticSprite
    {
        private const int Rim = 28, Stars = 16, Motes = 48, Cooldown = 20;
        private const int Body = 0, Star0 = 1, Iris = Star0 + Stars, Pupil = Iris + 1, Mote0 = Pupil + 1, Count = Mote0 + Motes;
        private static readonly ConditionalWeakTable<Room, Rift> InRoom = new ConditionalWeakTable<Room, Rift>();
        private static readonly Color Deep = new Color(0.01f, 0.05f, 0.08f), Edge = new Color(0.4f, 1f, 0.85f), IrisColor = new Color(0.35f, 0.95f, 0.5f);

        private sealed class Mote
        {
            internal Vector2 Pos, LastPos, Vel;
            internal float Life;
        }

        internal readonly Vector2 Center;
        private readonly Boss _boss;
        private readonly float _halfW, _halfH;
        private readonly int _need;
        private readonly Vector2[] _stars = new Vector2[Stars];
        private readonly Mote[] _motes = new Mote[Motes];
        private LightSource _light;
        private int _hits, _cd, _eyeTimer = 200;
        private float _time, _flinch, _eye, _lastEye, _eyeWant;
        private Vector2 _look, _lastLook;

        private Rift(Room room, Boss boss, Vector2 center, float halfW, float halfH, int need)
        {
            this.room = room;
            _boss = boss;
            Center = pos = lastPos = center;
            _halfW = halfW;
            _halfH = halfH;
            _need = need;
            for (int i = 0; i < Stars; i++) _stars[i] = new Vector2(Random.Range(-0.6f, 0.6f), Random.Range(-0.8f, 0.8f));
            for (int i = 0; i < Motes; i++) _motes[i] = new Mote();
        }

        internal static Rift In(Room room) => room != null && InRoom.TryGetValue(room, out Rift r) && !r.slatedForDeletetion ? r : null;

        internal static void Ensure(Room room, Boss boss)
        {
            if (In(room) != null || Aftermath.Closed(room.game)) return;
            var cfg = ContentDb.Obj(boss.Def.Raw, "rift");
            int[] at = ContentDb.Ints(cfg, "at");
            if (at.Length != 2) return;
            var r = new Rift(room, boss, new Vector2(at[0] * 20f + 10f, at[1] * 20f + 10f), ContentDb.Float(cfg, "width", 4f) * 10f, ContentDb.Float(cfg, "height", 10f) * 10f, ContentDb.Int(cfg, "hits", 6));
            InRoom.Remove(room);
            InRoom.Add(room, r);
            room.AddObject(r);
            Log.Info($"rift: in {room.abstractRoom.name} at tile {at[0]},{at[1]} (room {room.TileWidth}x{room.TileHeight}, water level {room.defaultWaterLevel})");
        }

        /// <summary>玩家近战或友方弹幕的判定框（泰拉 px）：Boss 空闲时打中裂缝计一次，够数即开战。</summary>
        internal static void Hit(Room room, Rect box, float roomH)
        {
            Rift r = In(room);
            if (r == null || r._cd > 0 || r._boss.State != BossState.Idle) return;
            Vector2 c = TerraScale.ToTerra(r.Center, roomH);
            var mine = new Rect(c.x - r._halfW / TerraScale.Px, c.y - r._halfH / TerraScale.Px, 2f * r._halfW / TerraScale.Px, 2f * r._halfH / TerraScale.Px);
            if (!mine.Overlaps(box)) return;
            r._cd = Cooldown;
            r._flinch = 1f;
            r._eyeWant = 0f;
            Audio.TerraSound.Play(Audio.TerraSoundID.NPCHitN(1), room, r.Center, -0.4f);
            if (++r._hits < r._need) return;
            Log.Info($"rift: torn open after {r._hits} hits");
            r._boss.Trigger();
        }

        private float Tear => _boss.State == BossState.Idle ? (float)_hits / Mathf.Max(1, _need) : 1f;

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (room == null) return;
            if (Aftermath.Closed(room.game)) { Destroy(); return; }
            _time += 1f / 40f;
            if (_cd > 0) _cd--;
            _flinch = Mathf.Max(0f, _flinch - 1f / 20f);
            _lastEye = _eye;
            _lastLook = _look;
            if (--_eyeTimer <= 0)
            {
                _eyeWant = _eyeWant > 0f ? 0f : 1f;
                _eyeTimer = _eyeWant > 0f ? Random.Range(80, 160) : Random.Range(160, 400);
            }
            _eye = Mathf.MoveTowards(_eye, _flinch > 0f || _boss.State != BossState.Idle ? 0f : _eyeWant, 1f / 12f);
            Player p = PlayerSys.TerraPlayers.Nearest(room, Center);
            Vector2 want = p != null ? Vector2.ClampMagnitude((p.mainBodyChunk.pos - Center) / 300f, 1f) : Vector2.zero;
            _look = Vector2.Lerp(_look, want, 0.08f);
            foreach (Mote m in _motes)
            {
                m.LastPos = m.Pos;
                if (m.Life <= 0f)
                {
                    if (Random.value > 0.08f * (1f + 2f * Tear)) continue;
                    float a = Random.value * Mathf.PI * 2f;
                    m.Pos = m.LastPos = Center + Shape(a, 1f);
                    m.Vel = new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(-1.2f, -0.4f));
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
            _light.setRad = 220f + 120f * Tear;
            _light.setAlpha = 0.6f + 0.4f * _flinch;
        }

        private Vector2 Shape(float a, float k)
        {
            float s = Mathf.Sin(a), jag = 1f + 0.12f * Mathf.Sin(a * 7f + _time * 1.7f) * Mathf.Sin(a * 3f - _time * 1.1f);
            float w = _halfW * (1f + 1.5f * Tear + 0.5f * _flinch) * (1f + 0.06f * Mathf.Sin(_time * 1.3f));
            return new Vector2(w * s * Mathf.Pow(Mathf.Abs(s), 0.6f), _halfH * Mathf.Cos(a)) * jag * k;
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
            sLeaser.sprites[Iris] = new FSprite("Circle20") { color = IrisColor };
            sLeaser.sprites[Pupil] = new FSprite("Circle20") { color = Deep };
            for (int i = 0; i < Motes; i++) sLeaser.sprites[Mote0 + i] = new FSprite("pixel") { scale = 3f, color = Edge };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer back = rCam.ReturnFContainer("Background");
            foreach (FSprite s in sLeaser.sprites)
            {
                s.RemoveFromContainer();
                back.AddChild(s);
            }
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            Vector2 c = Center - camPos;
            var body = (TriangleMesh)sLeaser.sprites[Body];
            body.MoveVertice(0, c);
            body.verticeColors[0] = Deep;
            Color rim = Color.Lerp(Edge, Color.white, _flinch * 0.7f);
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
                s.alpha = 0.3f + 0.7f * Mathf.Abs(Mathf.Sin(_time * (0.7f + i * 0.13f) + i));
            }
            float eye = Mathf.Lerp(_lastEye, _eye, timeStacker);
            Vector2 look = Vector2.Lerp(_lastLook, _look, timeStacker);
            FSprite iris = sLeaser.sprites[Iris], pupil = sLeaser.sprites[Pupil];
            iris.isVisible = pupil.isVisible = eye > 0.01f;
            iris.SetPosition(c + look * _halfW * 0.4f);
            iris.scaleX = _halfW * 1.4f / 10f;
            iris.scaleY = _halfW * 1.4f * eye / 10f;
            pupil.SetPosition(c + look * _halfW * 0.7f);
            pupil.scaleX = _halfW * 0.55f / 10f;
            pupil.scaleY = _halfW * 0.55f * eye / 10f;
            for (int i = 0; i < Motes; i++)
            {
                Mote m = _motes[i];
                FSprite s = sLeaser.sprites[Mote0 + i];
                s.isVisible = m.Life > 0f;
                s.SetPosition(Vector2.Lerp(m.LastPos, m.Pos, timeStacker) - camPos);
                s.alpha = m.Life;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
