using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiType(RwItems.CentiwingMinion, RwItems.CentiwingMinion + 1, RwItems.CentiwingMinion + 2, RwItems.CentiwingMinion + 3)]
    internal sealed class CentiwingMinion : ProjAi
    {
        internal const float Gap = 16f, TailSpeed = 14f, ShockScale = 1.5f;
        private const int Size = 24, SlowFrames = 60;

        internal sealed class Grip
        {
            internal Creature Target, Chasing;
            internal int HeadChunk = -1, TailChunk = -1;
            internal Vector2 HeadOff, TailOff;
            internal CentiwingPuppet Puppet;
            internal float Flash;

            internal bool Shocking => TailChunk >= 0;
        }

        private static readonly ConditionalWeakTable<Proj, Grip> Grips = new ConditionalWeakTable<Proj, Grip>();

        internal static Grip Of(Proj head) => Grips.GetValue(head, _ => new Grip());

        internal override bool AutoDirection => false;

        internal override void AI(Proj p)
        {
            if (Ai121StardustDragon.IsHead(p.Type))
            {
                HeadAI(p);
                return;
            }
            Proj ahead = Ai121StardustDragon.Link(p);
            if (ahead == null) return;
            Proj head = Ai121StardustDragon.Head(p);
            if (head == null || Of(head).HeadChunk < 0) Ai121StardustDragon.Follow(p, ahead, Size);
        }

        private static void HeadAI(Proj p)
        {
            ProjectileHost host = p.Host;
            Vector2 center = host.Owner.Center;
            Grip g = Of(p);
            if (g.Puppet == null || g.Puppet.slatedForDeletetion || g.Puppet.room != p.Room)
            {
                g.Puppet?.Destroy();
                g.Puppet = new CentiwingPuppet(p);
                p.Room.AddObject(g.Puppet);
            }
            if (p.Alpha > 0) p.Alpha = Mathf.Max(0, p.Alpha - 42);
            if (p.Distance(center) > 2000f)
            {
                Release(g);
                p.Center = center;
            }
            if (g.Target != null && !Keep(host, g)) Release(g);
            if (g.HeadChunk >= 0)
            {
                Latched(p, g);
                return;
            }
            Creature target = Pick(p, host, center);
            if (target != null) Chase(p, host, target, g);
            else Idle(p, center);
            p.Rotation = MinionMath.ToRotation(p.Velocity) + Mathf.PI / 2f;
            p.Direction = p.SpriteDirection = p.Velocity.x > 0f ? 1 : -1;
        }

        private static void Release(Grip g)
        {
            g.Target = null;
            g.HeadChunk = g.TailChunk = -1;
        }

        private static bool Keep(ProjectileHost host, Grip g)
        {
            Creature c = g.Target, ot = host.MinionTarget;
            if (c.dead || c.room != host.Player.room || !host.Chaseable(c) || g.HeadChunk >= c.bodyChunks.Length) return false;
            return ot == null || ot == c || !host.Chaseable(ot);
        }

        private static Creature Pick(Proj p, ProjectileHost host, Vector2 center)
        {
            Creature ot = host.MinionTarget;
            if (host.Chaseable(ot) && p.Distance(Minions.Center(host, ot)) < 1400f) return ot;
            Creature best = null;
            float bd = 700f;
            foreach (Creature c in ItemUser.Targets(p.Room))
            {
                if (!host.Chaseable(c)) continue;
                Vector2 tc = Minions.Center(host, c);
                float d = p.Distance(tc);
                if (Vector2.Distance(center, tc) < 1000f && d < bd) { bd = d; best = c; }
            }
            return best;
        }

        private static void Chase(Proj p, ProjectileHost host, Creature target, Grip g)
        {
            if (g.Chasing != target) AutoTest.Runner.Trace($"centiwing minion chases {target.Template.type}");
            g.Chasing = target;
            Rect r = host.CreatureRect(target);
            Vector2 v = r.center - p.Center;
            float accel = v.magnitude < 300f ? 0.8f : v.magnitude < 600f ? 0.6f : 0.4f;
            p.Velocity += v.normalized * accel * 1.5f;
            if (Vector2.Dot(p.Velocity, v) < 0.25f) p.Velocity *= 0.8f;
            if (p.Velocity.magnitude > 30f) p.Velocity = p.Velocity.normalized * 30f;
            int i = -1;
            Vector2 at = p.Center;
            for (int s = 0; s <= 4 && i < 0; s++)
            {
                at = p.Center + p.Velocity * (s / 4f);
                i = Touching(host, target, at);
            }
            if (i < 0) return;
            p.Center = at;
            g.Target = target;
            g.HeadChunk = i;
            g.HeadOff = Offset(host, target, i, at);
            p.Room.PlaySound(SoundID.Centipede_Attach, host.ToRoom(p.Center));
            AutoTest.Runner.Trace($"centiwing minion bites {target.Template.type} chunk {i}");
        }

        private static void Idle(Proj p, Vector2 center)
        {
            Vector2 v = center - p.Center;
            float accel = v.magnitude < 140f ? 0.06f : v.magnitude < 200f ? 0.12f : 0.2f;
            if (v.magnitude > 100f)
            {
                if (Mathf.Abs(center.x - p.Center.x) > 20f) p.Velocity.x += accel * Mathf.Sign(center.x - p.Center.x);
                if (Mathf.Abs(center.y - p.Center.y) > 10f) p.Velocity.y += accel * Mathf.Sign(center.y - p.Center.y);
            }
            else if (p.Velocity.magnitude > 2f) p.Velocity *= 0.96f;
            if (Mathf.Abs(p.Velocity.y) < 1f) p.Velocity.y -= 0.1f;
            if (p.Velocity.magnitude > 15f) p.Velocity = p.Velocity.normalized * 15f;
        }

        private static void Latched(Proj p, Grip g)
        {
            ProjectileHost host = p.Host;
            Creature c = g.Target;
            Vector2 headAt = host.ToTerra(c.bodyChunks[g.HeadChunk].pos) + g.HeadOff;
            List<Proj> chain = Chain(p);
            Proj tail = chain[chain.Count - 1];
            Vector2 tailAt;
            if (g.Shocking) tailAt = host.ToTerra(c.bodyChunks[g.TailChunk].pos) + g.TailOff;
            else
            {
                int far = Farthest(c, g.HeadChunk);
                Vector2 goal = host.ToTerra(c.bodyChunks[far].pos) - (far == g.HeadChunk ? g.HeadOff : Vector2.zero);
                tailAt = tail.Center + Vector2.ClampMagnitude(goal - tail.Center, TailSpeed);
                if (chain.Count > 1 && Touching(host, c, tailAt) >= 0)
                {
                    g.TailChunk = Touching(host, c, tailAt);
                    g.TailOff = Offset(host, c, g.TailChunk, tailAt);
                    AutoTest.Runner.Trace($"centiwing minion closes on {c.Template.type}");
                }
            }
            Solve(chain, headAt, tailAt);
            p.Velocity = Vector2.zero;
            p.Direction = p.SpriteDirection = headAt.x > tailAt.x ? 1 : -1;
        }

        internal static List<Proj> Chain(Proj head)
        {
            var chain = new List<Proj> { head };
            Proj cur = head;
            for (int n = 0; n < 200; n++)
            {
                Proj next = null;
                foreach (Proj o in head.Host.All)
                    if (o.Active && o != head && Ai121StardustDragon.HeadOf(o.Type) == head.Type && (int)o.Ai[0] == cur.Serial) { next = o; break; }
                if (next == null) break;
                chain.Add(next);
                cur = next;
            }
            return chain;
        }

        private static void Solve(List<Proj> chain, Vector2 headAt, Vector2 tailAt)
        {
            int n = chain.Count;
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++) pts[i] = chain[i].Center;
            for (int k = 0; k < 3; k++)
            {
                pts[n - 1] = tailAt;
                for (int i = n - 2; i >= 0; i--) pts[i] = pts[i + 1] + Dir(pts[i] - pts[i + 1], i) * Gap;
                pts[0] = headAt;
                for (int i = 1; i < n; i++) pts[i] = pts[i - 1] + Dir(pts[i] - pts[i - 1], i) * Gap;
            }
            for (int i = 0; i < n; i++)
            {
                chain[i].Center = pts[i];
                chain[i].Velocity = Vector2.zero;
                if (i > 0) chain[i].Rotation = MinionMath.ToRotation(pts[i - 1] - pts[i]) + Mathf.PI / 2f;
            }
            if (n > 1) chain[0].Rotation = MinionMath.ToRotation(pts[0] - pts[1]) + Mathf.PI / 2f;
        }

        private static Vector2 Dir(Vector2 v, int i) => v.sqrMagnitude > 1e-4f ? v.normalized : Custom.DegToVec(i * 47f);

        private static int Touching(ProjectileHost host, Creature c, Vector2 at)
        {
            for (int i = 0; i < c.bodyChunks.Length; i++)
                if (Vector2.Distance(host.ToTerra(c.bodyChunks[i].pos), at) <= MonsterBody.HitRadius(c.bodyChunks[i]) / TerraScale.Px + 12f) return i;
            return -1;
        }

        private static Vector2 Offset(ProjectileHost host, Creature c, int i, Vector2 at) =>
            Vector2.ClampMagnitude(at - host.ToTerra(c.bodyChunks[i].pos), MonsterBody.HitRadius(c.bodyChunks[i]) / TerraScale.Px);

        private static int Farthest(Creature c, int from)
        {
            int best = from;
            float bd = 0f;
            for (int i = 0; i < c.bodyChunks.Length; i++)
            {
                float d = Vector2.Distance(c.bodyChunks[i].pos, c.bodyChunks[from].pos);
                if (d > bd) { bd = d; best = i; }
            }
            return best;
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box) => Ai121StardustDragon.SharedImmunity(p, c);

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            Proj head = Ai121StardustDragon.IsHead(p.Type) ? p : Ai121StardustDragon.Head(p);
            if (head == null) return;
            damage = Ai121StardustDragon.LengthDamage(damage, head.LocalAi[0]);
            Grip g = Of(head);
            if (g.Shocking && c == g.Target)
            {
                damage = Mathf.RoundToInt(damage * ShockScale);
                knockBack = 0f;
            }
        }

        internal override void OnHit(Proj p, Creature c)
        {
            Ai121StardustDragon.ShareHit(p, c);
            Proj head = Ai121StardustDragon.IsHead(p.Type) ? p : Ai121StardustDragon.Head(p);
            if (head == null) return;
            Grip g = Of(head);
            if (!g.Shocking || c != g.Target) return;
            CreatureHealth.For(c).AddBuff(CreatureBuffs.Slow, SlowFrames, p.Host.Player);
            g.Flash = 1f;
            Room room = p.Room;
            List<Proj> chain = Chain(head);
            room.PlaySound(SoundID.Centipede_Shock, p.Host.ToRoom(head.Center));
            foreach (Proj end in new[] { head, chain[chain.Count - 1] })
                for (int i = 0; i < 4; i++)
                    room.AddObject(new Spark(p.Host.ToRoom(end.Center), Custom.RNV() * Mathf.Lerp(4f, 14f, Random.value), new Color(0.7f, 0.7f, 1f), null, 8, 14));
        }

        internal override void Draw(Proj p, ProjDraw g) { }
    }

    internal sealed class CentiwingPuppet : UpdatableAndDeletable
    {
        private readonly Proj _head;
        private Centipede _body;

        internal CentiwingPuppet(Proj head) => _head = head;

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (!_head.Active || _head.Room != room)
            {
                Destroy();
                return;
            }
            List<Proj> chain = CentiwingMinion.Chain(_head);
            if (chain.Count < 3) return;
            if (_body == null || _body.bodyChunks.Length != chain.Count)
            {
                if (_body != null) CentipedeBody.RemovePuppet(_body);
                _body = CentipedeBody.Puppet(room, chain.Count);
                for (int i = 0; i < chain.Count; i++)
                {
                    BodyChunk ch = _body.bodyChunks[i];
                    ch.pos = ch.lastPos = ch.lastLastPos = _head.Host.ToRoom(chain[i].Center);
                }
            }
            CentiwingMinion.Grip g = CentiwingMinion.Of(_head);
            for (int i = 0; i < chain.Count; i++)
            {
                BodyChunk ch = _body.bodyChunks[i];
                Vector2 to = _head.Host.ToRoom(chain[i].Center);
                ch.lastLastPos = ch.lastPos;
                ch.lastPos = ch.pos;
                ch.vel = to - ch.pos;
                ch.pos = to;
            }
            _body.bodyDirection = true;
            _body.flying = true;
            _body.wingsStartedUp = 1f;
            _body.moving = true;
            _body.moveToPos = _body.bodyChunks[0].pos + (_body.bodyChunks[0].pos - _body.bodyChunks[1].pos);
            _body.shockCharge = g.Shocking ? 0.5f : 0f;
            if (_body.graphicsModule is CentipedeGraphics gm)
            {
                if (g.Flash > 0f) gm.lightFlash = Mathf.Max(gm.lightFlash, g.Flash);
                g.Flash = 0f;
                gm.Update();
            }
        }

        public override void Destroy()
        {
            if (_body != null) CentipedeBody.RemovePuppet(_body);
            _body = null;
            base.Destroy();
        }
    }
}
