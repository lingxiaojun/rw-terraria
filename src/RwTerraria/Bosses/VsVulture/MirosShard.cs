using System.Collections.Generic;
using RWCustom;
using RwTerraria.Bosses.HiVulture;
using RwTerraria.Core;
using RwTerraria.Creatures.Moves;
using UnityEngine;

namespace RwTerraria.Bosses.VsVulture
{
    // 激光爆炸迸出的滞留残片：从爆炸点往上方随机迸开、受重力落回附近，碰到地形就停住；烧红发光的金属片随寿命冷却变暗，最后 1.5 秒淡出。
    // 玩家碰到即按本体的 shard 命中（残片不消失，受伤间隔走玩家无敌时间）。参数在本体怪数据 shard：speed、life（秒）、size（px）、max（同时最多几片，超出时最早的先消失）。
    internal sealed class MirosShard : UpdatableAndDeletable, IDrawable
    {
        private static readonly List<MirosShard> Live = new List<MirosShard>();

        private readonly VultureHost _host;
        private Vector2 _pos, _lastPos, _vel;
        private readonly float _size, _rot;
        private readonly int _life;
        private int _age;
        private bool _stuck;

        private MirosShard(VultureHost host, Vector2 pos, Vector2 vel, float size, int life)
        {
            _host = host;
            Creatures.MonsterSprites.Bind(this, Creatures.Monsters.Of(host.V));
            _pos = _lastPos = pos;
            _vel = vel;
            _size = size;
            _life = life;
            _rot = Random.value * 360f;
        }

        internal static void Spawn(VultureHost host, Vector2 at)
        {
            Room room = host.V?.room;
            if (room == null) return;
            var d = ContentDb.Obj(host.Root, "shard");
            float[] sp = ContentDb.Floats(d, "speed"), lf = ContentDb.Floats(d, "life");
            float speed = sp.Length >= 2 ? Random.Range(sp[0], sp[1]) : 5f;
            int life = Move.Ticks(lf.Length >= 2 ? Random.Range(lf[0], lf[1]) : 7f);
            Vector2 dir = Custom.DegToVec(Random.Range(-70f, 70f));
            Vector2 start = at;
            for (int i = 0; i < 4 && room.GetTile(start).Solid; i++) start.y += 10f;
            var s = new MirosShard(host, start, dir * speed, ContentDb.Float(d, "size", 12f), life);
            room.AddObject(s);
            Live.RemoveAll(x => x.slatedForDeletetion || x.room != room);
            Live.Add(s);
            int max = ContentDb.Int(d, "max", 12);
            while (Live.Count > max)
            {
                Live[0].Destroy();
                Live.RemoveAt(0);
            }
        }

        internal static void Clear()
        {
            foreach (MirosShard s in Live) s.Destroy();
            Live.Clear();
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (++_age >= _life) { Destroy(); return; }
            _lastPos = _pos;
            if (!_stuck)
            {
                _vel.y -= 0.9f;
                Vector2 next = _pos + _vel;
                if (room.GetTile(next).Solid)
                {
                    _stuck = true;
                    _vel = Vector2.zero;
                }
                else _pos = next;
                if (_pos.y < -100f) { Destroy(); return; }
            }
            Player p = _host.Target;
            if (p == null || p.room != room) return;
            Rect box = MoveBehavior.PlayerBox(p);
            float r = _size * 0.5f;
            if (box.Overlaps(new Rect(_pos.x - r, _pos.y - r, _size, _size)))
                _host.HitPlayer(p, "shard", MoveBehavior.Center(p).x >= _pos.x ? 1 : -1);
        }

        public void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[2];
            sLeaser.sprites[0] = new FSprite("Futile_White") { scale = _size / 8f, shader = rCam.game.rainWorld.Shaders["FlatLight"] };
            sLeaser.sprites[1] = new FSprite("pixel") { scaleX = _size, scaleY = _size * 0.5f, rotation = _rot };
            AddToContainer(sLeaser, rCam, null);
        }

        public void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            Vector2 at = Vector2.Lerp(_lastPos, _pos, timeStacker);
            float heat = 1f - (float)_age / _life, fade = Mathf.Clamp01((_life - _age) / 60f);
            Color hot = Color.Lerp(new Color(0.45f, 0.15f, 0.08f), new Color(1f, 0.6f, 0.2f), heat);
            foreach (FSprite s in sLeaser.sprites)
            {
                s.x = at.x - camPos.x;
                s.y = at.y - camPos.y;
            }
            sLeaser.sprites[0].color = hot;
            sLeaser.sprites[0].alpha = fade * (0.35f + 0.45f * heat);
            sLeaser.sprites[1].color = Color.Lerp(hot, Color.white, 0.3f * heat);
            sLeaser.sprites[1].alpha = fade;
            if (slatedForDeletetion || room != rCam.room) sLeaser.CleanSpritesAndRemove();
        }

        public void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette) { }

        public void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContainer)
        {
            rCam.ReturnFContainer("ForegroundLights").AddChild(sLeaser.sprites[0]);
            (newContainer ?? rCam.ReturnFContainer("Items")).AddChild(sLeaser.sprites[1]);
        }
    }
}
