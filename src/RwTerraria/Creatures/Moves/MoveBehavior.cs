using System;
using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    // 招式宿主：招式状态期间跳过雨世界行动与咬合，空闲时雨世界 AI 照常。
    internal class MoveBehavior : CreatureBehavior
    {
        internal const string Idle = "Roam";

        internal string State { get; private set; } = Idle;
        internal Move Current { get; private set; }
        internal int T, Len;

        internal Dictionary<string, object> Root
        {
            get => _root ?? Data;
            set => _root = value;
        }
        private static readonly Dictionary<string, object> NoPhase = new Dictionary<string, object>();
        internal Func<Dictionary<string, object>> Phase = () => NoPhase;
        internal string Source;
        internal bool SmashPlaced;
        internal bool ChaseWhenIdle;
        internal Action<string> Noter = m => Log.Info(m);
        internal Action<Move, Move.Result> Ended;

        internal Creature Target { get; private set; }

        internal float TargetVelX;

        private readonly HashSet<string> _struck = new HashSet<string>();
        private Dictionary<string, object> _root;
        private Dictionary<string, object> _parameterRoot, _parameterPhase;
        private readonly Dictionary<string, Dictionary<string, object>> _parameters = new Dictionary<string, Dictionary<string, object>>();

        internal Lizard Liz => Body as Lizard;

        internal override bool SuspendAI => State != Idle && !(Current?.AiDriven ?? false);

        internal override void AfterAI()
        {
            if (Liz?.AI == null) return;
            if (Current != null && Current.AiDriven) Current.SteerAI(Liz.AI);
            else if (State == Idle && ChaseWhenIdle) LizardBody.Chase(Liz.AI);
        }

        internal Dictionary<string, object> Parameters(string key)
        {
            Dictionary<string, object> root = Root, phase = Phase();
            if (root != _parameterRoot || phase != _parameterPhase)
            {
                _parameterRoot = root; _parameterPhase = phase; _parameters.Clear();
            }
            if (_parameters.TryGetValue(key, out Dictionary<string, object> data)) return data;
            data = new Dictionary<string, object>();
            ContentLayers.Merge(data, ContentDb.Obj(root, key));
            ContentLayers.Merge(data, ContentDb.Obj(phase, key));
            return _parameters[key] = data;
        }

        internal float Speed => ContentDb.Float(Phase(), "speed", 1f);

        internal void Note(string msg) => Noter?.Invoke(msg);

        internal void Reset()
        {
            State = Idle;
            Current = null;
        }

        internal void Enter(Move m, string state, int len)
        {
            if (m != Current) _struck.Clear();
            Note($"{State} -> {state} after {T} ticks ({len} ticks){(State == Idle && Liz != null ? ", ai " + Liz.AI.behavior : "")}");
            if (Liz != null && ((Current == null) != (m == null) || (Current?.AiDriven ?? false))) LizardBody.ClearMotion(Liz);
            Current = m;
            State = state;
            T = 0;
            Len = len;
        }

        internal void Rest(int len) => Enter(null, Idle, len);

        internal void End(Move m, Move.Result r)
        {
            if (Ended != null) Ended(m, r);
            else Rest(0);
        }

        internal bool Update(Creature p)
        {
            T++;
            LizardBody.KeepInRoom(Body);
            Target = p;
            if (p != null) TargetVelX = Mathf.Lerp(TargetVelX, Vel(p).x, 0.25f);
            if (Current == null) return true;
            Current.Tick(p);
            return false;
        }

        internal bool ContactHit(Creature p, string key, int dir)
        {
            Rect box = Box(p);
            foreach (BodyChunk c in Body.bodyChunks)
            {
                float r = MonsterBody.HitRadius(c) + 4f;
                float dx = Mathf.Max(box.xMin - c.pos.x, 0f, c.pos.x - box.xMax), dy = Mathf.Max(box.yMin - c.pos.y, 0f, c.pos.y - box.yMax);
                if (dx * dx + dy * dy > r * r) continue;
                Hit(p, key, dir != 0 ? dir : (Center(p).x >= c.pos.x ? 1 : -1));
                return true;
            }
            return false;
        }

        internal void Hit(Creature t, string key, int dir)
        {
            // 本体已脱战（行为解绑）时，还在飞的招式不再结算
            if (Body == null) return;
            var a = new CreatureAttack
            {
                Key = key,
                Source = Source != null ? Source + " " + key : key + " " + Monsters.Of(Body),
                Damage = DamageTable.ForCreature(Body, key),
                Dir = dir,
                Knockback = ContentDb.Float(ContentDb.Obj(Root, "knockback"), key, 1f),
                Contact = Body,
            };
            if (t is Player p)
            {
                PlayerHealth h = PlayerHealth.For(p);
                int life = h.Life;
                if (a.Apply(p)) Note($"{key} hit player for {life - h.Life} (life {h.Life})");
                return;
            }
            if (Current != null && !_struck.Add(key)) return;
            BodyChunk near = t.mainBodyChunk;
            foreach (BodyChunk c in t.bodyChunks)
                if ((c.pos - Body.mainBodyChunk.pos).sqrMagnitude < (near.pos - Body.mainBodyChunk.pos).sqrMagnitude) near = c;
            t.Violence(Body.mainBodyChunk, new Vector2(dir, 0.3f) * 4f * a.Knockback, near, null, Creature.DamageType.Blunt, a.Damage / CreatureFights.LifePerResist, 0f);
        }

        internal int Smash(Rect r) => SmashPlaced ? PlacedSmash.Smash(Body.room, r) : 0;

        internal void SmashBody(float pad)
        {
            foreach (BodyChunk c in Body.bodyChunks)
                Smash(new Rect(c.pos.x - c.rad - pad, c.pos.y - c.rad - pad, (c.rad + pad) * 2f, (c.rad + pad) * 2f));
        }

        internal float GroundShock(Creature p, string key, float range, float height)
        {
            Lizard l = Liz;
            Vector2 at = l.mainBodyChunk.pos;
            float ground = LizardBody.Bottom(l);
            l.room.PlaySound(SoundID.Lizard_Heavy_Terrain_Impact, l.mainBodyChunk, false, 1.5f, 0.7f);
            l.room.ScreenMovement(at, new Vector2(0f, -6f), 0.4f);
            l.room.AddObject(new ShockWave(new Vector2(at.x, ground), range * 1.6f, 0.06f, 10));
            for (int i = 0; i < 14; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                l.room.AddObject(new Spark(new Vector2(at.x + side * UnityEngine.Random.Range(5f, 20f), ground + 3f), new Vector2(side * UnityEngine.Random.Range(6f, 14f), UnityEngine.Random.Range(1f, 4f)), l.effectColor, null, 8, 18));
            }
            var box = new Rect(at.x - range, ground - 5f, range * 2f, height + 5f);
            SmashBody(6f);
            Smash(new Rect(box.x, ground - 12f, box.width, height + 12f));
            if (p != null && box.Overlaps(Box(p))) Hit(p, key, Center(p).x >= at.x ? 1 : -1);
            foreach (BodyChunk c in l.bodyChunks) c.vel.x *= 0.2f;
            return ground;
        }

        internal static Rect Box(Creature t)
        {
            if (t == null) return new Rect(-9999f, -9999f, 0f, 0f);
            if (TerraPlayers.IsTerra(t))
            {
                TerraPlayerState s = TerraPlayerState.For((Player)t);
                return new Rect(s.Feet.x - s.HitboxW / 2f, s.Feet.y, s.HitboxW, s.HitboxH);
            }
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var (pos, rad) in MonsterBody.HitCircles(t))
            {
                x0 = Mathf.Min(x0, pos.x - rad); y0 = Mathf.Min(y0, pos.y - rad);
                x1 = Mathf.Max(x1, pos.x + rad); y1 = Mathf.Max(y1, pos.y + rad);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        internal static Vector2 Center(Creature t) => t == null ? Vector2.zero : Box(t).center;

        internal static Vector2 Feet(Creature t)
        {
            Rect b = Box(t);
            return new Vector2(b.center.x, b.yMin);
        }

        internal static Vector2 Vel(Creature t) => TerraPlayers.IsTerra(t) ? TerraPlayerState.For((Player)t).Vel : t.mainBodyChunk.pos - t.mainBodyChunk.lastPos;

        internal static bool Grounded(Creature t) => TerraPlayers.IsTerra(t) ? TerraPlayerState.For((Player)t).Grounded : LizardBody.Grounded(t);

        internal static bool Busy(Creature c) => CreatureBehaviors.Get(c) is MoveBehavior m && m.Current != null;
    }
}
