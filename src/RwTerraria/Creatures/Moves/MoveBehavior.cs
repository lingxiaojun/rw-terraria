using System;
using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    // 招式宿主：蜥蜴类身体的一个行为，持有当前状态与计时、招式数据、玩家追踪、命中与打碎放置物。
    // 空闲状态（Idle）下雨世界 AI 照常；招式状态期间跳过雨世界行动与咬合（声明 AiDriven 的状态除外）；驱动方每 tick 调 Update，空闲时自己决定出什么招，招式结束经 Ended 回报。
    internal class MoveBehavior : CreatureBehavior
    {
        internal const string Idle = "Roam";

        internal string State { get; private set; } = Idle;
        internal Move Current { get; private set; }
        internal int T, Len;

        /// <summary>数据根，缺省为生物数据（Boss 设为本体怪的数据）；招式参数在 Root[招式键]，伤害击退倍率在 Root["knockback"]。</summary>
        internal Dictionary<string, object> Root
        {
            get => _root ?? Data;
            set => _root = value;
        }
        private static readonly Dictionary<string, object> NoPhase = new Dictionary<string, object>();
        /// <summary>当前战斗阶段的参数差异，递归覆盖 Root[招式键]；speed 为整阶段速度倍率。</summary>
        internal Func<Dictionary<string, object>> Phase = () => NoPhase;
        /// <summary>伤害来源前缀（死亡消息取首词），缺省为生物类型名。</summary>
        internal string Source;
        internal bool SmashPlaced;
        internal bool ChaseWhenIdle;
        internal Action<string> Noter = m => Log.Info(m);
        internal Action<Move, Move.Result> Ended;

        internal Player Target { get; private set; }

        internal float TargetVelX;

        private readonly List<Move> _moves = new List<Move>();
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

        internal void Add(Move m) => _moves.Add(m);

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

        internal bool Update(Player p)
        {
            T++;
            LizardBody.KeepInRoom(Body);
            Target = p;
            if (p != null)
            {
                TargetVelX = Mathf.Lerp(TargetVelX, TerraPlayerState.For(p).Vel.x, 0.25f);
                foreach (Move m in _moves) m.Track(p);
            }
            if (Current == null) return true;
            Current.Tick(p);
            return false;
        }


        internal bool ContactHit(Player p, string key, int dir)
        {
            Rect box = PlayerBox(p);
            foreach (BodyChunk c in Body.bodyChunks)
            {
                float r = MonsterBody.HitRadius(c) + 4f;
                float dx = Mathf.Max(box.xMin - c.pos.x, 0f, c.pos.x - box.xMax), dy = Mathf.Max(box.yMin - c.pos.y, 0f, c.pos.y - box.yMax);
                if (dx * dx + dy * dy > r * r) continue;
                HitPlayer(p, key, dir != 0 ? dir : (Center(p).x >= c.pos.x ? 1 : -1));
                return true;
            }
            return false;
        }

        internal void HitPlayer(Player p, string key, int dir)
        {
            PlayerHealth h = PlayerHealth.For(p);
            int life = h.Life;
            var a = new CreatureAttack
            {
                Key = key,
                Source = Source != null ? Source + " " + key : key + " " + Monsters.Of(Body),
                Damage = DamageTable.ForCreature(Body, key),
                Dir = dir,
                Knockback = ContentDb.Float(ContentDb.Obj(Root, "knockback"), key, 1f),
                Contact = Body,
            };
            if (a.Apply(p)) Note($"{key} hit player for {life - h.Life} (life {h.Life})");
        }

        internal int Smash(Rect r) => SmashPlaced ? PlacedSmash.Smash(Body.room, r, Note) : 0;

        internal void SmashBody(float pad)
        {
            foreach (BodyChunk c in Body.bodyChunks)
                Smash(new Rect(c.pos.x - c.rad - pad, c.pos.y - c.rad - pad, (c.rad + pad) * 2f, (c.rad + pad) * 2f));
        }

        internal float GroundShock(Player p, string key, float range, float height)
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
            if (p != null && box.Overlaps(PlayerBox(p))) HitPlayer(p, key, Center(p).x >= at.x ? 1 : -1);
            foreach (BodyChunk c in l.bodyChunks) c.vel.x *= 0.2f;
            return ground;
        }


        internal static Rect PlayerBox(Player p)
        {
            if (p == null) return new Rect(-9999f, -9999f, 0f, 0f);
            TerraPlayerState s = TerraPlayerState.For(p);
            return new Rect(s.Feet.x - s.HitboxW / 2f, s.Feet.y, s.HitboxW, s.HitboxH);
        }

        internal static Vector2 Center(Player p) => p == null ? Vector2.zero : PlayerBox(p).center;
    }
}
