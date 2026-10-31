using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Bosses.SsRot
{
    /// <summary>突刺用的原版腐化小腿；只用来让 RwHolds 认出它（拖拽改由 Thrust 按固定速度）。</summary>
    internal sealed class ThrustLeg : DaddyCorruption.LittleLeg
    {
        internal ThrustLeg(DaddyCorruption.Bulb bulb, DaddyCorruption dc, int firstSprite, Vector2 root, Vector2 tip) : base(bulb, dc, firstSprite, root, tip) { }
    }

    // 腐化 Boss 的一次突刺：几根原版腐化小腿从球面菌球射出（抓取、跟随照原版），抓住玩家后按固定速度拖向根部，拖到球面即原版吞食（EatenCreature）；
    // 没抓到过 hold 后、被喷或被武器打中即松开收回。小腿由本对象更新与绘制。
    internal sealed class Thrust : UpdatableAndDeletable, IDrawable
    {
        private const int ShootTicks = 6, RetractTicks = 10;

        private readonly DaddyCorruption _dc;
        private readonly RotSphere.Body _sphere;
        private readonly List<ThrustLeg> _legs = new List<ThrustLeg>();
        private readonly List<Vector2> _tips = new List<Vector2>();
        private readonly float _drag;
        private readonly int _hold;
        private int _t, _retract = -1;

        internal Thrust(RotSphere.Body sphere, List<DaddyCorruption.Bulb> roots, Vector2 target, float reach, float fan, float drag, int hold)
        {
            _sphere = sphere;
            _dc = sphere.Dc;
            room = _dc.room;
            _drag = drag;
            _hold = hold;
            int sprites = 0;
            for (int k = 0; k < roots.Count; k++)
            {
                Vector2 root = roots[k].stuckPos;
                float ang = roots.Count > 1 ? (k / (roots.Count - 1f) - 0.5f) * fan : 0f;
                Vector2 dir = Custom.rotateVectorDeg((target - root).normalized, ang);
                float len = Clear(root, dir, reach);
                if (ang == 0f) len = Mathf.Min(len, Vector2.Distance(root, target) + 5f);
                Vector2 tip = root + dir * Mathf.Max(30f, len);
                var leg = new ThrustLeg(roots[k], _dc, sprites, root, tip);
                sprites += leg.graphic.sprites;
                _legs.Add(leg);
                _tips.Add(tip);
            }
            Extend(0f);
        }

        private float Clear(Vector2 root, Vector2 dir, float reach)
        {
            for (float d = 20f; d <= reach; d += 10f)
                if (room.GetTile(root + dir * d).Solid) return d - 10f;
            return reach;
        }

        // 各小腿沿出射线伸出 k（0 收在根部，1 全长）
        private void Extend(float k)
        {
            for (int j = 0; j < _legs.Count; j++)
            {
                ThrustLeg leg = _legs[j];
                Vector2 root = leg.stuckPosA.Value;
                int n = leg.segments.GetLength(0);
                for (int i = 0; i < n; i++)
                {
                    Vector2 full = _retract < 0 ? Vector2.Lerp(root, _tips[j], i / (float)Mathf.Max(1, n - 1)) : leg.segments[i, 0];
                    leg.segments[i, 0] = leg.segments[i, 1] = Vector2.Lerp(root, full, k);
                    leg.segments[i, 2] = Vector2.zero;
                }
            }
        }

        internal ThrustLeg Holder()
        {
            foreach (ThrustLeg leg in _legs)
                if (leg.grabChunk?.owner is Player p && p.AI == null) return leg;
            return null;
        }

        internal void Retract()
        {
            if (_retract >= 0) return;
            foreach (ThrustLeg leg in _legs)
            {
                if (leg.grabChunk?.owner is Creature c) c.GrabbedByDaddyCorruption = false;
                leg.grabChunk = null;
            }
            _retract = 0;
            AutoTest.Runner.Trace("rot thrust: retract");
        }

        internal void Sprayed(Vector2 at)
        {
            if (_retract >= 0) return;
            foreach (ThrustLeg leg in _legs)
                for (int i = 0; i < leg.segments.GetLength(0); i++)
                    if (Custom.DistLess(leg.segments[i, 0], at, 15f)) { AutoTest.Runner.Trace("rot thrust: sprayed"); Retract(); return; }
        }

        internal void Hit(Rect box, float roomH)
        {
            if (_retract >= 0) return;
            foreach (ThrustLeg leg in _legs)
                for (int i = 0; i < leg.segments.GetLength(0); i++)
                {
                    Vector2 t = TerraScale.ToTerra(leg.segments[i, 0], roomH);
                    float r = 5f / TerraScale.Px;
                    if ((t - new Vector2(Mathf.Clamp(t.x, box.xMin, box.xMax), Mathf.Clamp(t.y, box.yMin, box.yMax))).sqrMagnitude <= r * r) { AutoTest.Runner.Trace("rot thrust: hit by weapon"); Retract(); return; }
                }
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (_retract >= 0)
            {
                if (++_retract > RetractTicks) { Destroy(); return; }
                Extend(1f - _retract / (float)RetractTicks);
                return;
            }
            _t++;
            foreach (ThrustLeg leg in _legs) leg.Update(eu);
            if (_t <= ShootTicks) Extend(_t / (float)ShootTicks);
            ThrustLeg held = Holder();
            if (held == null)
            {
                if (_t > ShootTicks + _hold) Retract();
                return;
            }
            var p = (Player)held.grabChunk.owner;
            Vector2 root = held.stuckPosA.Value, at = p.mainBodyChunk.pos;
            PlayerHold.For(p).Push(Vector2.ClampMagnitude(root - at, _drag), -p.mainBodyChunk.vel);
            if (_sphere.SurfaceDistance(at) > 20f && !Custom.DistLess(at, root, 30f)) return;
            AutoTest.Runner.Trace($"rot thrust: devoured at {room.GetTilePosition(at)}");
            _dc.eatCreatures.Add(new DaddyCorruption.EatenCreature(p, root, held.myBulb.rad) { wait = 12001f });
            Retract();
        }

        public void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            int n = 0;
            foreach (ThrustLeg leg in _legs) n += leg.graphic.sprites;
            sLeaser.sprites = new FSprite[n];
            foreach (ThrustLeg leg in _legs) leg.graphic.InitiateSprites(sLeaser, rCam);
            AddToContainer(sLeaser, rCam, null);
        }

        public void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            foreach (ThrustLeg leg in _legs) leg.graphic.DrawSprite(sLeaser, rCam, timeStacker, camPos);
            if (slatedForDeletetion || room != rCam.room) sLeaser.CleanSpritesAndRemove();
        }

        public void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette)
        {
            foreach (ThrustLeg leg in _legs) leg.graphic.ApplyPalette(sLeaser, rCam, palette);
        }

        public void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer mid = rCam.ReturnFContainer("Midground");
            foreach (FSprite s in sLeaser.sprites)
            {
                s.RemoveFromContainer();
                mid.AddChild(s);
            }
        }
    }
}
