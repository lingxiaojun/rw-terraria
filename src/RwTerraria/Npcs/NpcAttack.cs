using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Npcs
{
    // 城镇 NPC 对射程内的敌人躲开并投掷或射击。
    internal sealed class NpcAttack
    {
        private sealed class Style
        {
            internal bool Shoot;
            internal int Time, Chance, Range, Frames, Proj, Damage, Cooldown, CooldownRand, PrettySafe = -1;
            internal float Speed, KnockBack, Lift, Spread;
            internal int[] FireAt;
        }

        private static Style Throw(int time, int chance, int range, int proj, float speed, int damage, int cooldown, int rand, float kb) => new Style
        {
            Time = time, Chance = chance, Range = range, Frames = 4, Proj = proj, Speed = speed, Damage = damage,
            Cooldown = cooldown, CooldownRand = rand, KnockBack = kb, Lift = 16f, FireAt = new[] { 10 },
        };

        private static Style Shoot(int time, int chance, int range, int frames, int proj, float speed, int damage, int cooldown, int rand, float kb, float lift, float spread, params int[] fireAt) => new Style
        {
            Shoot = true, Time = time, Chance = chance, Range = range, Frames = frames, Proj = proj, Speed = speed, Damage = damage,
            Cooldown = cooldown, CooldownRand = rand, KnockBack = kb, Lift = lift, Spread = spread, FireAt = fireAt,
        };

        private static readonly Dictionary<int, Style> Styles = new Dictionary<int, Style>
        {
            [17] = Throw(34, 30, 320, 48, 9f, 12, 60, 60, 1.5f),
            [38] = Throw(34, 40, 300, 30, 6f, 20, 180, 120, 7f),
            [107] = Throw(60, 60, 300, 24, 5f, 15, 60, 60, 1f),
            [22] = Safe(Shoot(30, 30, 700, 5, 1, 10f, 12, 30, 20, 2.75f, 4f, 0.7f, 1), 200),
            [178] = Safe(Shoot(24, 50, 900, 4, 242, 13f, 11, 10, 1, 2f, 0f, 0.3f, 1, 8, 16), 300),
            [368] = Safe(Shoot(60, 40, 900, 5, 14, 13f, 24, 12, 5, 2f, 0f, 0.2f, 1), 200),
        };

        private static Style Safe(Style s, int prettySafe)
        {
            s.PrettySafe = prettySafe;
            return s;
        }

        private readonly Style _s;
        private int _left, _t, _cool;
        private float _aimY;
        private Creature _target;

        internal NpcAttack(int npc) { Styles.TryGetValue(npc, out _s); }

        internal int Frames => _s?.Frames ?? 0;

        internal bool Tick(TownNpc n, System.Random rng, bool grounded, bool canStart)
        {
            if (_s == null) return false;
            if (_cool > 0) _cool--;
            if (_left > 0)
            {
                Swing(n, rng);
                return true;
            }
            if (!canStart || _cool > 0 || !grounded || rng.Next(Mathf.Max(1, (int)(_s.Chance * (n.Talking ? 1.6f : 2f)))) != 0) return false;
            Seen s = Scan(n);
            Creature foe = (s.Side == 1 ? s.Right : s.Left) ?? (s.Side == 1 ? s.Left : s.Right);
            if (!s.Danger || foe == null) return false;
            Vector2 d = (Center(foe) - n.Center).normalized;
            if (_s.Shoot && Mathf.Abs(d.y) > 0.5f) return false;
            _target = foe;
            _left = _s.Time;
            _t = 0;
            _aimY = d.y;
            n.Dir = d.x >= 0f ? 1 : -1;
            return true;
        }

        internal void Cancel() { _left = 0; _target = null; }

        internal int Flee(TownNpc n)
        {
            if (_s == null || _left > 0) return 0;
            Seen s = Scan(n);
            if (!s.Danger || _s.PrettySafe >= 0 && _s.PrettySafe < s.Dist) return 0;
            return -s.Side;
        }

        internal int? Frame(TownNpc n)
        {
            if (_s == null || _left <= 0) return null;
            int first = n.Def.Frames - _s.Frames;
            if (_s.Shoot) return first + ShootingFrame(n.Def.Npc, _aimY);
            return _t < 10 ? 0 : _t < 16 ? first : _t < 22 ? first + 1 : _t < 28 ? first + 2 : _t < 34 ? first + 3 : 0;
        }

        private void Swing(TownNpc n, System.Random rng)
        {
            n.Vel.x *= 0.8f;
            _left--;
            _t++;
            if (System.Array.IndexOf(_s.FireAt, _t) >= 0) Fire(n);
            if (_left > 0) return;
            _target = null;
            _cool = _s.Cooldown / 2 + rng.Next(_s.CooldownRand);
            n.Rest(_s.Cooldown + rng.Next(_s.CooldownRand), _cool);
        }

        private void Fire(TownNpc n)
        {
            Player owner = PlayerSys.TerraPlayers.Local(n.room);
            if (owner == null) return;
            Vector2 from = n.Center;
            bool live = _target != null && !_target.dead && _target.room == n.room;
            Vector2 v = _s.Shoot ? Vector2.zero : new Vector2(0f, -1f);
            if (live)
            {
                Vector2 at = Center(_target);
                float lift = _s.Shoot ? _s.Lift : _s.Lift * Mathf.Clamp01(Vector2.Distance(from, at) / _s.Range);
                v = (at - new Vector2(0f, lift) - from).normalized;
                if (_s.FireAt.Length > 1 && _t > _s.FireAt[0] && Mathf.Abs(v.y) <= 0.5f) _aimY = v.y;
            }
            if (Mathf.Sign(v.x) != n.Dir || v.x == 0f) v = new Vector2(n.Dir, _s.Shoot ? 0f : -1f);
            v = v * _s.Speed + new Vector2(Random.Range(-_s.Spread, _s.Spread), Random.Range(-_s.Spread, _s.Spread));
            Proj p = ProjectileHost.For(owner).Spawn(_s.Proj, from + new Vector2(n.Dir * 16f, -2f), v, _s.Damage, _s.KnockBack, null);
            if (p == null) return;
            p.Friendly = true;
            p.Hostile = false;
            p.NpcProj = true;
            p.Aimed = new Creature[0];
        }

        private struct Seen
        {
            internal bool Danger;
            internal int Side;
            internal float Dist;
            internal Creature Left, Right;
        }

        private Seen Scan(TownNpc n)
        {
            var s = new Seen();
            float left = -1f, right = -1f;
            var t = new TerraTiles(FineGrid.For(n.room));
            foreach (Creature x in Targeting.All(n.room))
            {
                if (Targeting.IsFriendly(x) || CreatureHealth.IsCritter(x) || CreatureHealth.For(x).Damage == null) continue;
                Vector2 at = Center(x);
                if (Vector2.Distance(at, n.Center) >= _s.Range || !TerraCollision.CanHit(t, n.Center, at)) continue;
                s.Danger = true;
                float dx = at.x - n.CenterX;
                bool chase = Targeting.CanBeChasedBy(x, n.room);
                if (dx < 0f && (left < 0f || -dx < left)) { left = -dx; if (chase) s.Left = x; }
                if (dx >= 0f && (right < 0f || dx < right)) { right = dx; if (chase) s.Right = x; }
            }
            s.Side = left < 0f ? 1 : right < 0f ? -1 : right < left ? 1 : -1;
            s.Dist = s.Side == 1 ? right : left;
            return s;
        }

        private static Vector2 Center(Creature c) => CreatureHealth.For(c).TerraRect().center;

        private static int ShootingFrame(int npc, float y)
        {
            int f = -4;
            if (y < -0.3f) f = 1;
            if (y < -0.1f) f = 0;
            if (y > 0.1f) f = 2;
            if (y > 0.3f) f = 3;
            if (npc == 22 || npc == 368)
            {
                if (f == -4) f = 1;
                if (y >= -0.1f) f++;
            }
            return f;
        }
    }
}
