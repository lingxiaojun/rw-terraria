using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 投出的雨世界武器与墨囊弹按泰拉轨迹飞行，撞到或超时后交回雨世界物理。
    internal sealed class ThrownObject : CosmeticSprite
    {
        private const int Size = 10, TimeLeft = 1200;
        private const float MaxFall = 16f;

        private const float NearMiss = 120f;
        private const int JavelinPierce = 3;

        private readonly RwItem _item;
        private readonly string _data;
        private readonly Player _by;
        private readonly int _damage;
        private readonly float _knockBack, _roomH;
        private Vector2 _center, _vel, _lastRoom, _room;
        private float _ai0, _frameAcc, _rot, _lastRot;
        private int _time;
        private bool _spin, _wet;
        private readonly List<Creature> _struck = new List<Creature>();
        private readonly List<Creature> _parried = new List<Creature>();
        private readonly Creature[] _aimed;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PhysicalObject, Creature[]> Aims = new System.Runtime.CompilerServices.ConditionalWeakTable<PhysicalObject, Creature[]>();
        private Creature _closest;
        private float _closestDist = float.MaxValue;
        private readonly PhysicalObject _obj;
        private static readonly HashSet<PhysicalObject> Flights = new HashSet<PhysicalObject>();

        /// <summary>正按轨迹飞的真实物体：不能捡、不算散放物。</summary>
        internal static bool Flying(PhysicalObject o) => Flights.Contains(o);

        internal void Shift(float dx)
        {
            _center.x += dx / TerraScale.Px;
            _room.x += dx;
            _lastRoom.x += dx;
            pos.x += dx;
            lastPos.x += dx;
            if (_obj != null)
                foreach (BodyChunk ch in _obj.bodyChunks) { ch.pos.x += dx; ch.lastPos.x += dx; ch.lastLastPos.x += dx; }
        }

        internal ThrownObject(RwItem item, string data, Player by, Vector2 centerT, Vector2 velT, int damage, float knockBack, float roomH)
        {
            _item = item;
            _data = data;
            _by = by;
            _center = centerT;
            _vel = velT;
            _damage = damage;
            _knockBack = knockBack;
            _roomH = roomH;
            _aimed = Projectiles.Targeting.AimedFriends(by);
            _rot = _lastRot = Mathf.Atan2(velT.y, velT.x) + Mathf.PI / 2f;
            _lastRoom = _room = pos = ToRoom(centerT);
            if (CritterItems.Is(item.Type) || by?.room == null) return;
            _obj = RwItems.SpawnObject(by.room, item, _room, data);
            Flights.Add(_obj);
            foreach (BodyChunk ch in _obj.bodyChunks) ch.collideWithTerrain = false;
            _obj.CollideWithObjects = false;
            if (_obj is Weapon w) w.rotationSpeed = 0f;
            Place();
        }

        private Vector2 ToRoom(Vector2 t) => TerraScale.ToRoom(t, _roomH);
        private Vector2 RoomVel => new Vector2(_vel.x, -_vel.y) * (TerraScale.Px * TerraScale.FramesPerTick);

        public override void Update(bool eu)
        {
            base.Update(eu);
            FineGrid grid = FineGrid.For(room);
            _lastRoom = _room;
            _lastRot = _rot;
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f && !slatedForDeletetion; _frameAcc -= 1f) Step(grid);
            _room = pos = ToRoom(_center);
            if (slatedForDeletetion || _obj == null) return;
            // 被生物接住、或自己变了（如水果入水胀大）就不再管它
            if (_obj.slatedForDeletetion || _obj.room != room || _obj.grabbedBy.Count > 0) { Destroy(); return; }
            Place();
        }

        // 物体先于本对象更新：这里覆盖它这一刻的位置、lastPos 记上一刻，画面插值才沿轨迹走
        private void Place()
        {
            Vector2 first = _obj.firstChunk.pos;
            foreach (BodyChunk ch in _obj.bodyChunks)
            {
                Vector2 off = ch.pos - first;
                ch.lastPos = _lastRoom + off;
                ch.pos = _room + off;
                ch.vel = _room - _lastRoom;
            }
            if (_obj is Weapon w)
            {
                w.lastRotation = Custom.DegToVec(_lastRot * Mathf.Rad2Deg);
                w.rotation = Custom.DegToVec(_rot * Mathf.Rad2Deg);
            }
        }

        private void Release()
        {
            if (!Flights.Remove(_obj)) return;
            foreach (BodyChunk ch in _obj.bodyChunks) ch.collideWithTerrain = true;
            _obj.CollideWithObjects = true;
        }

        public override void Destroy()
        {
            if (_obj != null) Release();
            base.Destroy();
        }

        private void Step(FineGrid grid)
        {
            if (_center.y > _roomH / TerraScale.Px + 200f)
            {
                if (_obj != null) RwItems.Delete(_obj);
                Destroy();
                return;
            }
            if (++_time >= TimeLeft) { Drop(); return; }
            _ai0++;
            if (_item.Throw != ThrowAi.Javelin)
            {
                _rot += (Mathf.Abs(_vel.x) + Mathf.Abs(_vel.y)) * 0.03f * (_vel.x < 0f ? -1f : 1f);
                if (_ai0 >= 20f)
                {
                    _vel.y += 0.4f;
                    _vel.x *= 0.97f;
                }
            }
            else
            {
                if (_ai0 > 60f)
                {
                    _vel.x *= 0.98f;
                    _vel.y += 0.3f;
                }
                _rot = Mathf.Atan2(_vel.y, _vel.x) + Mathf.PI / 2f;
            }
            _vel.y = Mathf.Min(_vel.y, MaxFall);

            // 半步检测，免得高速时斜穿格角
            bool wet = room.PointSubmerged(ToRoom(_center));
            if (wet && !_wet) room.PlaySound(SoundID.Small_Object_Into_Water_Fast, ToRoom(_center), 0.8f, 1f);
            _wet = wet;
            Vector2 from = _center, move = _vel * (wet ? 0.5f : 1f);
            for (int k = 1; k <= 2; k++)
            {
                Vector2 c = from + move * (k * 0.5f);
                int sx = Mathf.FloorToInt(c.x / TerraTiles.Tile), sy = grid.Height - 1 - Mathf.FloorToInt(c.y / TerraTiles.Tile);
                if (sy >= 0 && grid.Solid(sx, sy))
                {
                    if (_item.Throw == ThrowAi.Javelin && !_item.Explosive) Creatures.Moves.PlacedSmash.SpearHit(room, sx >> 1, sy >> 1);
                    Land();
                    return;
                }
                _center = c;
            }
            if (_item.Throw == ThrowAi.Toss) return;
            var box = new Rect(_center.x - Size / 2f, _center.y - Size / 2f, Size, Size);
            Vector2 at = ToRoom(_center);
            // 照雨世界武器不筛敌友，部族猫只在扔出时对准了才打
            foreach (Creature cr in Projectiles.Targeting.All(room, _by))
            {
                if (Tribes.Clans.CatOf(cr.abstractCreature) != null && System.Array.IndexOf(_aimed, cr) < 0) continue;
                float dist = Vector2.Distance(cr.mainBodyChunk.pos, at);
                if (dist < _closestDist) { _closestDist = dist; _closest = cr; }
                if (_struck.Contains(cr) || !ItemUser.Overlaps(cr, box, _roomH, _center - from)) continue;
                _struck.Add(cr);
                bool parried = Parried(cr);
                if (parried) _parried.Add(cr);
                Combat.HeadShield.Result hs = Combat.HeadShield.Check(cr, _center, _vel);
                Combat.HeadShield.Feedback(cr, hs, _center, _vel);
                bool shield = parried || hs == Combat.HeadShield.Result.Shield;
                PlayerSys.PlayerSocial.RwStrike = true;
                try
                {
                    if (_damage > 0) ItemUser.Strike(_by, cr, _damage, _knockBack * (shield ? Combat.HeadShield.ShieldKnockBack : 1f), _vel.x < 0f ? -1 : 1, _item.Name,
                        shield ? 0 : PlayerSys.PlayerStats.Of(_by).RangedCrit, Combat.HeadShield.Mult(hs), shield, at: at);
                }
                finally { PlayerSys.PlayerSocial.RwStrike = false; }
                if (shield)
                {
                    _vel = _vel * -0.5f + Custom.RNV() * (Random.Range(0.1f, 0.4f) * _vel.magnitude);
                    _spin = true;
                }
                else if (_item.Throw == ThrowAi.Javelin && !_item.Explosive && _struck.Count < JavelinPierce) continue;
                else _vel *= -0.2f;
                Drop();
                return;
            }
        }

        internal static bool AimedAt(PhysicalObject o, Creature c) => o != null && Aims.TryGetValue(o, out Creature[] a) && System.Array.IndexOf(a, c) >= 0;

        private static bool Parried(Creature c) => c is Scavenger && Projectiles.Targeting.Protected(c);

        private void Land()
        {
            room.PlaySound(SoundID.Rock_Hit_Wall, ToRoom(_center), 0.8f, 1f);
            _vel = new Vector2(-_vel.x * 0.2f, -Mathf.Abs(_vel.y) * 0.2f);
            Drop();
        }

        private void Drop()
        {
            Vector2 pos = ToRoom(_center);
            if (_item.Type == CritterItems.InkSac)
            {
                room.AddObject(new InkSpray(pos));
                Destroy();
                return;
            }
            PhysicalObject o = _obj ?? RwItems.SpawnObject(room, _item, pos, _data);
            if (_obj != null)
            {
                Release();
                foreach (BodyChunk ch in o.bodyChunks) ch.HardSetPosition(pos + (ch.pos - o.firstChunk.pos));
            }
            Aims.Add(o, System.Array.FindAll(_aimed, c => !_struck.Contains(c)));
            Weapon w = o as Weapon;
            if (w != null) w.thrownBy = _by;
            if (_by != null && w != null)
            {
                foreach (Creature c in _struck)
                    if (!_parried.Contains(c)) room.socialEventRecognizer.WeaponAttack(o, _by, c, true);
                if (_struck.Count == 0 && _closestDist < NearMiss && !Parried(_closest)) room.socialEventRecognizer.WeaponAttack(o, _by, _closest, false);
            }
            if (o is MoreSlugcats.ElectricSpear zap)
                foreach (Creature c in _struck)
                    if (!_parried.Contains(c)) zap.Electrocute(c);
            if (!Detonate(o))
            {
                foreach (BodyChunk ch in o.bodyChunks) ch.vel = RoomVel;
                if (_spin && w != null) w.SetRandomSpin();
                if (_by != null)
                {
                    room.socialEventRecognizer.CreaturePutItemOnGround(o, _by);
                    BroughtIn(o);
                }
            }
            Destroy();
        }

        internal static void BroughtIn(PhysicalObject o)
        {
            foreach (UpdatableAndDeletable u in o.room.updateList)
                if (u is ScavengerOutpost op && !op.outPostProperty.Contains(o.abstractPhysicalObject)) op.AddPlayerEnterWithItem(o.abstractPhysicalObject);
        }

        private static bool Detonate(PhysicalObject o)
        {
            switch (o)
            {
                case ExplosiveSpear es: es.Explode(); return true;
                case global::ScavengerBomb sb: sb.Explode(null); return true;
                case global::PuffBall pb: pb.Explode(); return true;
                case global::FlareBomb fb: fb.StartBurn(); return true;
                case global::FirecrackerPlant fc: fc.Ignite(); return false;
                case global::SporePlant sp: sp.BeeTrigger(); return false;
                case MoreSlugcats.SingularityBomb sg: sg.ignited = sg.activateSingularity = true; sg.CreateFear(); return false;
                default: return false;
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            if (_obj != null) { sLeaser.sprites = new FSprite[0]; AddToContainer(sLeaser, rCam, null); return; }
            string look = RwItems.Look(_item.Type);
            _look = look != null;
            _layers = _look ? new[] { (Textures.Element(look), Color.white) }
                : _item.IconAsset == null ? RwItems.LayersOf(_item, RwItems.IconOf(_item.Type, _data))
                : new[] { (Textures.Element(RwItems.Asset(_item.Type, _data)), Color.white) };
            sLeaser.sprites = new FSprite[_layers.Length];
            for (int i = 0; i < sLeaser.sprites.Length; i++)
            {
                string el = _layers[i].element;
                sLeaser.sprites[i] = new FSprite(Futile.atlasManager.DoesContainElementWithName(el) ? el : "pixel");
            }
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Items"));
        }

        private (string element, Color tint)[] _layers;
        private bool _look;

        // 石头与矛在雨世界里是调色板黑色；图标的浅色只为在背包里看得清
        private bool PaletteBlack => _item.Type == RwItems.Rock || _item.Type == RwItems.Spear;

        // 泰拉旋转与 Futile 同为屏幕顺时针。
        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null || _obj != null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            Vector2 p = Vector2.Lerp(_lastRoom, _room, timeStacker) - camPos;
            float rot = Mathf.LerpAngle(_lastRot * Mathf.Rad2Deg, _rot * Mathf.Rad2Deg, timeStacker);
            for (int i = 0; i < sLeaser.sprites.Length; i++)
            {
                FSprite s = sLeaser.sprites[i];
                s.x = p.x;
                s.y = p.y;
                s.rotation = rot;
                s.scale = _look || _item.IconAsset == null ? 1f : TerraScale.Px;
                s.color = !_look && i == 0 && (_layers.Length > 1 || PaletteBlack) ? rCam.currentPalette.blackColor : _layers[i].tint;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
