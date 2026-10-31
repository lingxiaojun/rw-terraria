using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 投出的雨世界武器（矛照标枪，其余旋转）与墨囊弹（轻抛，不伤生物），泰拉空间模拟；其余实物按 T 照雨世界轻抛（见 ItemUser.DropHeld）。
    /// 撞到实心、生物（矛照标枪穿过 3 个）或飞行超时后变回雨世界实物交给雨世界物理；爆炸物就地引爆，算玩家扔的；墨囊弹就地喷墨。
    /// 发攻击事件（命中，或 120 内擦过最近的生物算未遂），落下的算玩家放在地上的东西（送礼、喂蜥蜴、付过路费）。
    /// </summary>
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
        private Creature _closest;
        private float _closestDist = float.MaxValue;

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
            _rot = _lastRot = Mathf.Atan2(velT.y, velT.x) + Mathf.PI / 2f;
            _lastRoom = _room = pos = ToRoom(centerT);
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
        }

        private void Step(FineGrid grid)
        {
            if (_center.y > _roomH / TerraScale.Px + 200f) { Destroy(); return; }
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

            // 同泰拉：水里位移减半；半步检测，避免高速时斜穿一个小格的角
            bool wet = room.PointSubmerged(ToRoom(_center));
            if (wet && !_wet) room.PlaySound(SoundID.Small_Object_Into_Water_Fast, ToRoom(_center), 0.8f, 1f);
            _wet = wet;
            Vector2 from = _center, move = _vel * (wet ? 0.5f : 1f);
            for (int k = 1; k <= 2; k++)
            {
                Vector2 c = from + move * (k * 0.5f);
                int sx = Mathf.FloorToInt(c.x / 16f), sy = grid.Height - 1 - Mathf.FloorToInt(c.y / 16f);
                if (sy >= 0 && grid.Solid(sx, sy))
                {
                    Land();
                    return;
                }
                _center = c;
            }
            if (_item.Throw == ThrowAi.Toss) return;
            var box = new Rect(_center.x - Size / 2f, _center.y - Size / 2f, Size, Size);
            Vector2 at = ToRoom(_center);
            // 目标判定同雨世界 Weapon：不筛敌友，只排除扔的人自己
            foreach (Creature cr in Projectiles.Targeting.All(room, _by))
            {
                float dist = Vector2.Distance(cr.mainBodyChunk.pos, at);
                if (dist < _closestDist) { _closestDist = dist; _closest = cr; }
                if (_struck.Contains(cr) || !ItemUser.Overlaps(cr, box, _roomH)) continue;
                _struck.Add(cr);
                Combat.HeadShield.Result hs = Combat.HeadShield.Check(cr, _center, _vel);
                Combat.HeadShield.Feedback(cr, hs, _center, _vel);
                bool shield = hs == Combat.HeadShield.Result.Shield;
                PlayerSys.PlayerSocial.Quiet = true;
                try
                {
                    ItemUser.Strike(_by, cr, _damage, _knockBack * (shield ? Combat.HeadShield.ShieldKnockBack : 1f), _vel.x < 0f ? -1 : 1, _item.Name,
                        shield ? 0 : 4, Combat.HeadShield.Mult(hs), shield);
                }
                finally { PlayerSys.PlayerSocial.Quiet = false; }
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
            PhysicalObject o = RwItems.SpawnObject(room, _item, pos, _data);
            Weapon w = o as Weapon;
            if (w != null) w.thrownBy = _by;
            if (_by != null && w != null)
            {
                foreach (Creature c in _struck) room.socialEventRecognizer.WeaponAttack(o, _by, c, true);
                if (_struck.Count == 0 && _closestDist < NearMiss) room.socialEventRecognizer.WeaponAttack(o, _by, _closest, false);
            }
            if (Detonate(o)) AutoTest.Runner.Trace($"thrown {_item.Name} went off at {pos}");
            else
            {
                foreach (BodyChunk ch in o.bodyChunks) ch.vel = RoomVel;
                if (_spin && w != null) w.SetRandomSpin();
                if (_by != null)
                {
                    room.socialEventRecognizer.CreaturePutItemOnGround(o, _by);
                    BroughtIn(o);
                }
                AutoTest.Runner.Trace($"thrown {_item.Name} landed at {pos}{(_struck.Count > 0 ? $", hit {string.Join(", ", _struck.ConvertAll(c => c.Template.type.value))}" : "")}");
            }
            Destroy();
        }

        /// <summary>玩家扔出、放下的东西在拾荒者哨站房间里记作玩家带进来的（不是哨站自己的财物时），拾荒者捡走算过路费。</summary>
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
                default: return false;
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            _layers = _item.IconAsset == null ? RwItems.LayersOf(_item, RwItems.IconData(_data))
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

        // 石头与矛在雨世界里是调色板黑色；图标的浅色只为在背包里看得清
        private bool PaletteBlack => _item.Type == RwItems.Rock || _item.Type == RwItems.Spear;

        // 多层图标底层用调色板黑色，其余层（与单层的物品符号）用图标染色；泰拉旋转与 Futile 同为屏幕顺时针
        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            Vector2 p = Vector2.Lerp(_lastRoom, _room, timeStacker) - camPos;
            float rot = Mathf.LerpAngle(_lastRot * Mathf.Rad2Deg, _rot * Mathf.Rad2Deg, timeStacker);
            for (int i = 0; i < sLeaser.sprites.Length; i++)
            {
                FSprite s = sLeaser.sprites[i];
                s.x = p.x;
                s.y = p.y;
                s.rotation = rot;
                s.scale = _item.IconAsset == null ? 1f : TerraScale.Px;
                s.color = i == 0 && (_layers.Length > 1 || PaletteBlack) ? rCam.currentPalette.blackColor : _layers[i].tint;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
