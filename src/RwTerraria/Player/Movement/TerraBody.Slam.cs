using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 蜥掌重锤下砸：右键地上跳砸、空中直落，落地出震波；失重时不能下砸。
    internal sealed partial class TerraBody
    {
        private enum SlamPhase { None, Rise, Hang, Fall, Plant }

        private const int SlamMinTiles = 8, SlamMaxFrames = 120, SlamStuckFrames = 5, SlamHang = 4, SlamPlant = 12, SlamHopCooldown = 90, SlamStun = 32, SetSlamStun = 48;
        private const float SlamSpeed = 14f, SlamHop = 5.5f, SlamRange = 96f, SetSlamRange = 144f, SlamReach = 48f, SlamShockMult = 2f, SlamShockKb = 1.2f;
        private static readonly Color SlamColor = new Color(1f, 0.35f, 0.8f);
        private SlamPhase _slam;
        private int _slamFrames, _slamStuck, _slamDamage, _slamCrit, _slamDir, _slamCd;
        private float _slamKb;
        private bool _slamJumpHeld;
        private Vector2 _slamLast;
        private Room _slamRoom;
        private readonly List<Creature> _slamHit = new List<Creature>();

        internal bool Slamming => _slam != SlamPhase.None;

        /// <summary>damage、knockBack 已计入近战加成；alt 为右键。</summary>
        internal bool Slam(int damage, float knockBack, int crit, int dir, bool alt)
        {
            bool hop = Supported();
            if (Slamming || Lunging || _wet || _floating || _mirrored || _gravDir < 0 || _steed != null || _sitting || Crawling || _pulley || _cling
                || Projectiles.Grapples.Latched(_p, out _, out _) || alt && _slamCd > 0 || !alt && (hop || GroundWithin(SlamMinTiles))) return false;
            _slam = hop ? SlamPhase.Rise : SlamPhase.Hang;
            _slamFrames = hop ? SlamMaxFrames : SlamHang;
            if (alt) _slamCd = SlamHopCooldown;
            if (hop) _vel.y = -SlamHop;
            _slamStuck = 0;
            _slamJumpHeld = true;
            _slamLast = _pos;
            _slamRoom = _p.room;
            _slamDamage = damage;
            _slamKb = knockBack;
            _slamCrit = crit;
            _slamDir = dir;
            _slamHit.Clear();
            _jump = 0;
            return true;
        }

        internal bool SlamPose(out Vector2 handle, out float rot, out int dir)
        {
            dir = _slamDir;
            bool raised = _slam == SlamPhase.Rise || _slam == SlamPhase.Hang;
            handle = new Vector2(W * 0.5f + (raised ? -2f : 2f) * dir, raised ? 10f : 4f);
            rot = (raised ? -1.4f : 1.35f) * dir;
            return Slamming;
        }

        private Vector2 SlamHead()
        {
            SlamPose(out Vector2 handle, out float rot, out int dir);
            VanillaDataSys.ItemDef def = VanillaDataSys.ItemDef.Get(RwItems.QuakeHammer);
            Vector2 size = Textures.Size(def.Texture) * _stats.ItemScale(def);
            return _pos + handle + Projectiles.Geom.Rotate(new Vector2(size.x * 0.75f * dir, -size.y * 0.7f), rot);
        }

        private Rect[] SlamHammer()
        {
            SlamPose(out Vector2 handle, out float rot, out int dir);
            VanillaDataSys.ItemDef def = VanillaDataSys.ItemDef.Get(RwItems.QuakeHammer);
            Vector2 size = Textures.Size(def.Texture) * _stats.ItemScale(def);
            Vector2 At(float fx, float fy) => _pos + handle + Projectiles.Geom.Rotate(new Vector2(size.x * fx * dir, -size.y * fy), rot);
            Vector2 head = At(0.66f, 0.59f), a = At(0.1f, 0.15f), b = At(0.33f, 0.5f);
            float r = size.x * 0.28f + 4f;
            return new[]
            {
                new Rect(head.x - r, head.y - r, 2f * r, 2f * r + SlamSpeed),
                Rect.MinMaxRect(Mathf.Min(a.x, b.x) - 3f, Mathf.Min(a.y, b.y) - 3f, Mathf.Max(a.x, b.x) + 3f, Mathf.Max(a.y, b.y) + 3f + SlamSpeed),
            };
        }

        private bool GroundWithin(int tiles)
        {
            int j0 = TerraCollision.Cell(_pos.y + H);
            for (int j = j0; j <= j0 + tiles; j++)
                for (int i = TerraCollision.Cell(_pos.x); i <= TerraCollision.Cell(_pos.x + W - 0.01f); i++)
                    if (_t.Solid(i, j) || _t.Platform(i, j)) return true;
            return false;
        }

        private void SlamFrame(ref Controls c)
        {
            if (_slamCd > 0) _slamCd--;
            if (_slam == SlamPhase.None) return;
            bool grabbed = PlayerHold.Grabbed(_p);
            if (_p.room != _slamRoom || _wet || _floating || grabbed || PlayerInventory.For(_p).Held?.Type != RwItems.QuakeHammer)
            {
                EndSlam(_wet ? "water" : _floating ? "zero gravity" : _p.room != _slamRoom ? "left the room" : grabbed ? "grabbed" : "switched item");
                return;
            }
            bool jumpPressed = c.Jump && !_slamJumpHeld;
            _slamJumpHeld = c.Jump;
            if (jumpPressed && _slam != SlamPhase.Plant)
            {
                EndSlam("cancelled");
                return;
            }
            c = default;
            _dir = _slamDir;
            switch (_slam)
            {
                case SlamPhase.Rise:
                    _vel.x *= 0.9f;
                    if (_vel.y >= 0f) Next(SlamPhase.Hang, SlamHang);
                    else if (--_slamFrames == 0) EndSlam("timed out");
                    return;
                case SlamPhase.Hang:
                    _vel = Vector2.zero;
                    if (--_slamFrames == 0) Next(SlamPhase.Fall, SlamMaxFrames);
                    return;
                case SlamPhase.Plant:
                    _vel = Vector2.zero;
                    if (--_slamFrames == 0) EndSlam("recovered");
                    return;
            }
            if (--_slamFrames == 0)
            {
                EndSlam("timed out");
                return;
            }
            if (_vel.y == 0f && Supported())
            {
                SlamLand();
                return;
            }
            _slamStuck = _pos == _slamLast ? _slamStuck + 1 : 0;
            _slamLast = _pos;
            if (_slamStuck >= SlamStuckFrames)
            {
                EndSlam("stuck");
                return;
            }
            _vel.x *= 0.9f;
            _vel.y = SlamSpeed;
            SlamWind();
            foreach (Rect box in SlamHammer()) SlamStrike(box, _slamDamage, _slamKb, false, "Quake hammer slam", _slamHit);
        }

        private void Next(SlamPhase phase, int frames)
        {
            _slam = phase;
            _slamFrames = frames;
            _slamLast = _pos;
            _slamStuck = 0;
        }

        private void EndSlam(string why)
        {
            _slam = SlamPhase.None;
            _slamFrames = 0;
        }

        private void SlamWind()
        {
            Vector2 head = SlamHead();
            Room room = _p.room;
            float roomH = _t.HeightPx * TerraScale.Px;
            for (int i = 0; i < 2; i++)
            {
                Vector2 at = head + new Vector2(Random.Range(-10f, 10f), Random.Range(-4f, 4f));
                room.AddObject(new Spark(TerraScale.ToRoom(at, roomH), new Vector2(0f, Random.Range(6f, 10f)), new Color(1f, 1f, 1f, 0.6f), null, 4, 7));
            }
            TerraDust d = Fx.NewDustPerfect(head, 31, new Vector2(0f, -1f), 150, default, 1.1f);
            d.NoGravity = true;
        }

        private void SlamLand()
        {
            Room room = _p.room;
            float roomH = _t.HeightPx * TerraScale.Px, feetY = _pos.y + H;
            Vector2 head = SlamHead(), at = TerraScale.ToRoom(new Vector2(head.x, feetY), roomH);
            float range = _stats.Flag("lizardSet") ? SetSlamRange : SlamRange;
            Next(SlamPhase.Plant, SlamPlant);
            room.PlaySound(SoundID.Lizard_Heavy_Terrain_Impact, at, 1.2f, 0.9f);
            room.ScreenMovement(at, new Vector2(0f, -4f), 0.3f);
            room.AddObject(new ShockWave(at, range * TerraScale.Px * 1.6f, 0.05f, 8));
            for (int i = 0; i < 12; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                room.AddObject(new Spark(at + new Vector2(side * Random.Range(4f, 14f), 3f), new Vector2(side * Random.Range(5f, 12f), Random.Range(1f, 4f)), SlamColor, null, 8, 16));
            }
            SlamStrike(new Rect(head.x - range, feetY - SlamReach, range * 2f, SlamReach + 8f),
                Mathf.RoundToInt(_slamDamage * SlamShockMult), _slamKb, true, "Quake hammer shock", new List<Creature>(), head.x);
        }

        private int SlamStrike(Rect box, int damage, float kb, bool shock, string what, List<Creature> hit, float? fromX = null)
        {
            Room room = _p.room;
            float roomH = FineGrid.For(room).Height * 10f, x = fromX.HasValue ? TerraScale.ToRoom(new Vector2(fromX.Value, 0f), roomH).x : _t.ToFeet(_pos, W, H).x;
            var targets = new List<Creature>();
            foreach (Creature cr in ItemUser.Targets(room, Projectiles.Targeting.AimedFriends(_p)))
                if (!hit.Contains(cr) && ItemUser.Overlaps(cr, box, roomH)) targets.Add(cr);
            foreach (Creature cr in targets)
            {
                hit.Add(cr);
                bool boss = Combat.CreatureHealth.For(cr).Boss;
                if (shock && !boss) cr.Stun(_stats.Flag("lizardSet") ? SetSlamStun : SlamStun);
                ItemUser.Strike(_p, cr, damage, shock && !boss ? kb * SlamShockKb : kb, cr.mainBodyChunk.pos.x < x ? -1 : 1, what, _slamCrit, weapon: VanillaDataSys.ItemDef.Get(RwItems.QuakeHammer), at: _p.mainBodyChunk.pos);
            }
            return targets.Count;
        }
    }
}
