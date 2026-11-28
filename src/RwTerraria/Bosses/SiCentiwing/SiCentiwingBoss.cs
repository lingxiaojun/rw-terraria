using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Creatures.Moves;
using UnityEngine;

namespace RwTerraria.Bosses.SiCentiwing
{
    [BossBehavior("si_centiwing")]
    internal sealed class SiCentiwingBoss : Boss
    {
        private readonly Host _host;

        internal SiCentiwingBoss() => _host = new Host(this);

        internal override CreatureBehavior Behavior => _host;

        internal override string Move => _host.State;

        internal static void Enable()
        {
            On.Centipede.Collide += (orig, self, other, myChunk, otherChunk) => { if (!(CreatureBehaviors.Get(self) is Host)) orig(self, other, myChunk, otherChunk); };
            On.CentipedeAI.DoIWantToShockCreature += (orig, self, critter) => CreatureBehaviors.Get(self.centipede) is Host || orig(self, critter);
            On.CentipedeAI.Update += (orig, self) =>
            {
                orig(self);
                if (CreatureBehaviors.Get(self.centipede) is Host h) h.Pathing();
            };
        }

        internal override Creature Spawn(Room room)
        {
            IntVector2 at = Open(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
            Creature c = SpawnFromExitOr(room, at);
            if (!(c is Centipede cp)) return c;
            cp.abstractCreature.saveCreature = false;
            Vector2 start = room.MiddleOfTile(at);
            float dir = FigureEight.Clearance(room, start + new Vector2(-200f, 0f)) >= FigureEight.Clearance(room, start + new Vector2(200f, 0f)) ? -1f : 1f;
            for (int i = 0; i < cp.bodyChunks.Length; i++) cp.bodyChunks[i].HardSetPosition(start + new Vector2(dir * 8f * i, 0f));
            _host.Reset();
            return c;
        }

        private static IntVector2 Open(Room room, IntVector2 tile)
        {
            IntVector2 best = tile;
            int bestClear = -1;
            for (int dx = -15; dx <= 15; dx++)
                for (int dy = -15; dy <= 15; dy++)
                {
                    var t = new IntVector2(tile.x + dx, tile.y + dy);
                    int clear = FigureEight.Clearance(room, room.MiddleOfTile(t)) * 4 - Mathf.Abs(dx) - Mathf.Abs(dy);
                    if (clear > bestClear) { bestClear = clear; best = t; }
                }
            return best;
        }

        internal override bool ForceMove(string key, Player player) => _host.Force(key, player);

        private sealed class Host : CreatureBehavior
        {
            private enum Mode { Chase, Approach, Windup, Dive, Daze, Recover, Grab, Eight }

            private static readonly Color SparkColor = new Color(0.7f, 0.7f, 1f);
            private static readonly string[] EightSteps = { "enter", "settle", "charge", "exit" };

            private readonly SiCentiwingBoss _boss;
            /// <summary>断节：只追击和抓电，不俯冲、不放 8 字、不再断。</summary>
            private readonly bool _piece;
            private Mode _mode;
            private Creature _target;
            private int _t, _chase, _diveCd, _eightCd, _grabCd, _cuts;
            private float[] _cutAt;
            private int[] _cutKeep;
            private bool _hold, _shocked, _forceCut;
            private Vector2 _from, _to;
            private Vector2 _center, _aim, _exit;
            private float _a, _u;
            private int _step, _charge, _chargeTicks, _strikes, _lastCross;
            private bool _atCross;

            internal Host(SiCentiwingBoss boss, bool piece = false)
            {
                _boss = boss;
                _piece = piece;
            }

            internal string State => _mode == Mode.Eight ? "Eight/" + EightSteps[_step] : _mode.ToString();

            private float Num(string block, string key, float def) => ContentDb.Float(ContentDb.Obj(Data, block), key, def);

            private float[] Pair(string block, string key, float lo, float hi)
            {
                float[] r = ContentDb.Floats(ContentDb.Obj(Data, block), key);
                return r.Length < 2 ? new[] { lo, hi } : r;
            }

            internal void Reset()
            {
                _mode = Mode.Chase;
                _t = _cuts = _grabCd = 0;
                _cutAt = null;
                _hold = _shocked = _forceCut = false;
                _chase = Boss.Ticks(1.5f);
                _diveCd = Boss.Ticks(1f);
                _eightCd = Boss.Ticks(4f);
            }

            internal bool Force(string key, Player p)
            {
                if (key == "hold" || key == "free") { _hold = key == "hold"; return true; }
                if (key == "cut") { _forceCut = true; return true; }
                if (!(Body is Centipede c) || c.room == null || p == null) return false;
                if (c.grasps[0] != null || c.grasps[1] != null) c.LoseAllGrasps();
                if (key == "dive") return TryDive(c, p);
                if (key == "eight") return TryEight(c, p);
                return false;
            }

            private Creature Target(Centipede c)
            {
                if (_mode != Mode.Chase && _target != null && !_target.dead && !_target.inShortcut && _target.room == c.room) return _target;
                Player p = PlayerSys.TerraPlayers.Nearest(c.room, c.mainBodyChunk.pos);
                return _target = p != null && !p.inShortcut && !p.dead ? _boss.FightTarget(p) : null;
            }

            private void Enter(Mode m)
            {
                if (m != _mode) AutoTest.Runner.Trace($"si_centiwing: {_mode} -> {m}");
                _mode = m;
                _t = 0;
            }

            internal void Pathing()
            {
                if (_mode != Mode.Chase || !(Body is Centipede c) || c.room == null) return;
                Creature p = Target(c);
                if (p != null) c.abstractCreature.abstractAI.SetDestination(p.abstractCreature.pos);
            }

            internal override CreatureAttack OnShock(Creature attacker, Player p)
            {
                _shocked = true;
                return base.OnShock(attacker, p);
            }

            internal override void PreUpdate()
            {
                if (!(Body is Centipede c) || c.room == null || c.dead) return;
                c.wantToFly = true;
                c.flyModeCounter = 100;
                c.flying = true;
                c.wingsStartedUp = 1f;
                CentipedeBody.Control k = CentipedeBody.Of(c);
                Creature p = Target(c);
                _t++;
                if (_diveCd > 0) _diveCd--;
                if (_eightCd > 0) _eightCd--;
                if (_grabCd > 0) _grabCd--;
                if (!_piece && _mode != Mode.Grab && _mode != Mode.Eight) Autotomy(c);
                if (p == null) { k.Target = null; k.Speed = 1f; if (_mode != Mode.Grab) Enter(Mode.Chase); return; }
                Vector2 me = MoveBehavior.Center(p);
                switch (_mode)
                {
                    case Mode.Chase:
                        k.Speed = 1f;
                        k.Target = c.room.VisualContact(c.HeadChunk.pos, me) ? me : (Vector2?)null;
                        if (!_hold && --_chase <= 0) Decide(c, p);
                        break;
                    case Mode.Approach:
                        k.Target = _from;
                        if (Vector2.Distance(c.HeadChunk.pos, _from) < 60f || _t > Boss.Ticks(2f)) Enter(Mode.Windup);
                        break;
                    case Mode.Windup:
                        k.Speed = 0.5f;
                        k.Target = _from + (_from - me).normalized * 30f;
                        foreach (BodyChunk ch in c.bodyChunks) ch.vel += Custom.RNV() * 0.6f;
                        if (_t >= Boss.Ticks(Num("dive", "windup", 0.5f)))
                        {
                            _from = c.HeadChunk.pos;
                            _to = _from + (me - _from).normalized * Num("dive", "far", 40f) * 20f;
                            c.room.PlaySound(SoundID.Centipede_Attach, c.HeadChunk, false, 1f, 0.6f);
                            Enter(Mode.Dive);
                        }
                        break;
                    case Mode.Dive:
                        k.Speed = Num("dive", "speed", 1.6f);
                        k.Target = _to;
                        Dive(c, me);
                        break;
                    case Mode.Daze:
                        k.Speed = 0.35f;
                        if (_t % 12 == 1) k.Target = c.HeadChunk.pos + Custom.RNV() * 40f;
                        if (_t % 6 == 0) c.room.AddObject(new Spark(c.HeadChunk.pos, Custom.RNV() * 2f, Color.white, null, 6, 10));
                        if (_t >= Boss.Ticks(Num("dive", "daze", 1.4f))) Recover(c, me);
                        break;
                    case Mode.Recover:
                        k.Speed = 1f;
                        k.Target = _to;
                        if (_t >= Boss.Ticks(Num("grab", "recover", 1f))) Chase(1f);
                        break;
                    case Mode.Grab:
                        Grabbing(c, p, me);
                        break;
                    case Mode.Eight:
                        Eight(c, p, me);
                        break;
                }
            }

            internal override void PostUpdate()
            {
                if (!(Body is Centipede c) || c.room == null || c.dead || !c.Consious) return;
                if ((_mode != Mode.Chase && _mode != Mode.Dive) || _grabCd > 0 || c.grasps[0] != null || c.grasps[1] != null) return;
                Creature p = Target(c);
                if (p == null) return;
                BodyChunk head = c.HeadChunk;
                float reach = Num("grab", "reach", 14f);
                for (int j = 0; j < p.bodyChunks.Length; j++)
                {
                    if (!Custom.DistLess(head.pos, p.bodyChunks[j].pos, head.rad + p.bodyChunks[j].rad + reach)) continue;
                    CreatureFights.MoveGrab = true;
                    try { c.Grab(p, c.HeadIndex == 0 ? 0 : 1, j, Creature.Grasp.Shareability.NonExclusive, 1f, false, false); }
                    finally { CreatureFights.MoveGrab = false; }
                    c.room.PlaySound(SoundID.Centipede_Attach, head);
                    CentipedeBody.Of(c).Target = null;
                    Enter(Mode.Grab);
                    return;
                }
            }

            private void Decide(Centipede c, Creature p)
            {
                float d = Vector2.Distance(c.HeadChunk.pos, MoveBehavior.Center(p));
                if (_piece) { _chase = Boss.Ticks(0.5f); return; }
                if (_eightCd == 0 && d < Num("eight", "range", 18f) * 20f && TryEight(c, p)) return;
                if (_diveCd == 0 && TryDive(c, p)) return;
                _chase = Boss.Ticks(0.5f);
            }

            private void Chase(float scale)
            {
                float[] r = Pair("chase", "time", 1.5f, 2.5f);
                Enter(Mode.Chase);
                _chase = Boss.Ticks(Random.Range(r[0], r[1]) * scale);
            }

            private bool TryDive(Centipede c, Creature p)
            {
                Room room = c.room;
                Vector2 me = MoveBehavior.Center(p);
                float[] range = Pair("dive", "range", 12f, 22f);
                Vector2? best = null;
                float bestScore = float.MinValue;
                for (float r = range[0]; r <= range[1]; r += 4f)
                    for (int i = 0; i < 24; i++)
                    {
                        Vector2 dir = Custom.DegToVec(i * 15f), s = me + dir * r * 20f;
                        if (FigureEight.Clearance(room, s) < 3 || !Clear(room, s, me) || FallsOut(room, me, -dir)) continue;
                        float score = dir.y * 2f - Vector2.Distance(s, c.HeadChunk.pos) / 400f;
                        if (score > bestScore) { bestScore = score; best = s; }
                    }
                if (!best.HasValue) { _diveCd = Boss.Ticks(1f); return false; }
                _from = best.Value;
                _diveCd = Boss.Ticks(Num("dive", "cooldown", 4f));
                Enter(Mode.Approach);
                return true;
            }

            private static bool Clear(Room room, Vector2 a, Vector2 b)
            {
                float len = Vector2.Distance(a, b);
                for (float s = 0f; s < len; s += 10f)
                {
                    Vector2 q = Vector2.Lerp(a, b, s / len);
                    if (FigureEight.Clearance(room, q) < (len - s < 40f ? 1 : 2)) return false;
                }
                return true;
            }

            private static bool FallsOut(Room room, Vector2 from, Vector2 dir)
            {
                for (float s = 0f; s < 300f; s += 10f)
                {
                    Vector2 q = from + dir * s;
                    if (q.y < 20f) return true;
                    if (room.GetTile(q).Solid) return false;
                }
                return false;
            }

            private void Dive(Centipede c, Vector2 me)
            {
                BodyChunk head = c.HeadChunk;
                if (_t > 3 && (head.contactPoint.x != 0 || head.contactPoint.y != 0 || c.room.GetTile(head.pos + head.vel.normalized * 10f).Solid))
                {
                    c.room.PlaySound(SoundID.Rock_Bounce_Off_Creature_Shell, head, false, 1f, 0.7f);
                    foreach (BodyChunk ch in c.bodyChunks) ch.vel *= 0.3f;
                    Enter(Mode.Daze);
                    return;
                }
                if (head.pos.y < 60f || Vector2.Distance(head.pos, _from) > Vector2.Distance(_from, _to) * 0.9f || _t > Boss.Ticks(3f)) Recover(c, me);
            }

            private void Recover(Centipede c, Vector2 me)
            {
                _to = FigureEight.Away(c.room, c.HeadChunk.pos, me, 200f);
                Enter(Mode.Recover);
            }

            private void Grabbing(Centipede c, Creature p, Vector2 me)
            {
                Creature.Grasp g = c.grasps[0] ?? c.grasps[1];
                if (_shocked || g == null || _t > Boss.Ticks(1.5f))
                {
                    if (g != null) c.LoseAllGrasps();
                    if (_shocked)
                        foreach (BodyChunk ch in c.bodyChunks) ch.vel += (ch.pos - me).normalized * Num("grab", "repel", 12f) + new Vector2(0f, 4f);
                    _shocked = false;
                    _grabCd = Boss.Ticks(Num("grab", "cooldown", 2f));
                    Recover(c, me);
                    return;
                }
                // 抓着时雨世界不飞，抵掉重力免得整条坠下去。
                foreach (BodyChunk ch in c.bodyChunks) ch.vel.y += c.gravity * 0.9f;
                BodyChunk free = c.HeadChunk, held = g.grabbedChunk;
                free.vel += (held.pos - free.pos).normalized * Num("grab", "pull", 6f);
                if (!Custom.DistLess(free.pos, held.pos, free.rad + held.rad + 10f)) return;
                if (p is Player) { c.Shock(p); return; }
                // 雨世界电击会电死较轻的生物，朋友改为一次折算伤害
                c.room.PlaySound(SoundID.Centipede_Shock, held.pos);
                p.Violence(c.HeadChunk, null, held, null, Creature.DamageType.Electric, DamageTable.ForCreature(c, "shock") / CreatureFights.LifePerResist, 60f);
                if (!p.dead) c.room.AddObject(new CreatureSpasmer(p, false, p.stun));
                _shocked = true;
            }

            private float Size(Centipede c)
            {
                Dictionary<string, object> sizes = ContentDb.Obj(ContentDb.Obj(Data, "eight"), "sizes");
                int n = c.bodyChunks.Length, bestN = -1;
                if (sizes != null)
                    foreach (string key in sizes.Keys)
                        if (int.TryParse(key, out int s) && (bestN < 0 || Mathf.Abs(s - n) < Mathf.Abs(bestN - n))) bestN = s;
                return bestN < 0 ? n * 5.2f : ContentDb.Float(sizes, bestN.ToString(), n * 5.2f);
            }

            private bool TryEight(Centipede c, Creature p)
            {
                float a = Size(c);
                Vector2 me = MoveBehavior.Center(p);
                Vector2? center = FigureEight.FindCenter(c.room, me, a, 160f, Num("eight", "reach", 16f) * 20f);
                _eightCd = Boss.Ticks(center.HasValue ? Num("eight", "cooldown", 6f) : 1.5f);
                if (!center.HasValue) return false;
                _center = center.Value;
                _a = a;
                _exit = FigureEight.Away(c.room, _center, me, 240f);
                _step = 0;
                _strikes = 0;
                _lastCross = -1;
                Enter(Mode.Eight);
                return true;
            }

            private void Eight(Centipede c, Creature p, Vector2 me)
            {
                CentipedeBody.Control k = CentipedeBody.Of(c);
                k.Speed = 1f;
                BodyChunk head = c.HeadChunk, tail = CentipedeBody.Tail(c);
                if (_step == 0)
                {
                    k.Target = FigureEight.Point(_center, _a, 0f);
                    if (Vector2.Distance(head.pos, k.Target.Value) < 60f) EightStep(1);
                    else if (_t > Boss.Ticks(3f)) EightStep(3);
                    return;
                }
                if (_step == 3)
                {
                    k.Target = _exit;
                    if (Vector2.Distance(head.pos, _exit) < 60f || _t > Boss.Ticks(4f) + 40) Chase(0.5f);
                    return;
                }
                _u = FigureEight.Nearest(_center, _a, head.pos, _u);
                k.Target = FigureEight.Ahead(_center, _a, _u, 60f);
                bool near = Vector2.Distance(head.pos, _center) < 30f, arrived = near && !_atCross;
                _atCross = near;
                if (arrived) { int now = c.room.game.clock; if (_lastCross >= 0) _chargeTicks = Mathf.Clamp(now - _lastCross, 12, 30); _lastCross = now; }
                if (_step == 1)
                {
                    if (arrived) { EightStep(2); _charge = 0; _chargeTicks = 20; _aim = me; }
                    else if (_t > Boss.Ticks(4f)) EightStep(3);
                    return;
                }
                _charge++;
                float f = Mathf.Clamp01((float)_charge / _chargeTicks);
                if (c.graphicsModule is CentipedeGraphics cg) cg.lightFlash = Mathf.Lerp(0.03f, 0.45f, f * f) + 0.05f * f * Random.value;
                foreach (BodyChunk h in new[] { head, tail })
                    for (int s = 0; s < (int)(1f + 3f * f); s++)
                    {
                        Vector2 v = f > 0.7f && Random.value < 0.5f ? (_aim - h.pos).normalized * Random.Range(4f, 9f) : Custom.RNV() * Random.Range(1f, 5f);
                        c.room.AddObject(new Spark(h.pos, v, SparkColor, null, 6, 10));
                    }
                float gap = Vector2.Distance(head.pos, tail.pos);
                if (gap < 80f && _charge % 2 == 1) Bolt(c.room, head.pos, tail.pos, Mathf.Lerp(0.2f, 0.4f, Mathf.InverseLerp(80f, 20f, gap)), 0.05f);
                if (_chargeTicks - _charge < 6) tail.vel += (head.pos - tail.pos).normalized * 5f;
                if (!(arrived && _charge > 4) && _charge <= _chargeTicks + 10) return;
                Strike(c, p, head, tail);
                if (++_strikes < Num("eight", "strikes", 2f)) { _charge = 0; _aim = me; }
                else EightStep(3);
            }

            private void EightStep(int step)
            {
                AutoTest.Runner.Trace($"si_centiwing: eight {EightSteps[_step]} -> {EightSteps[step]}");
                if (step == 1) _u = 0f;
                _step = step;
                _t = 0;
            }

            private void Strike(Centipede c, Creature p, BodyChunk head, BodyChunk tail)
            {
                Room room = c.room;
                Vector2 mid = (head.pos + tail.pos) * 0.5f, end = FigureEight.Blocked(room, mid, _aim);
                AutoTest.Runner.Trace($"si_centiwing: arc after {_charge}/{_chargeTicks} ticks, heads {Vector2.Distance(head.pos, tail.pos):0}px apart, {Vector2.Distance(mid, end) / 20f:0.0} tiles");
                Bolt(room, head.pos, tail.pos, 0.3f, 0.2f);
                Bolt(room, mid, end, 0.5f, 0.3f);
                if (c.graphicsModule is CentipedeGraphics cg) cg.lightFlash = 1f;
                for (int s = 0; s < 6; s++) room.AddObject(new Spark(mid, Custom.RNV() * Random.Range(4f, 12f), SparkColor, null, 8, 14));
                for (int s = 0; s < 4; s++) room.AddObject(new Spark(end, Custom.RNV() * Random.Range(3f, 8f), SparkColor, null, 6, 10));
                room.PlaySound(SoundID.Centipede_Shock, mid, 1f, 1f);
                Rect box = MoveBehavior.Box(p);
                box.xMin -= 6f; box.yMin -= 6f; box.xMax += 6f; box.yMax += 6f;
                float len = Vector2.Distance(mid, end);
                for (float s = 0f; s <= len; s += 5f)
                    if (box.Contains(Vector2.Lerp(mid, end, s / len)))
                    {
                        if (p is Player pl)
                        {
                            CreatureAttack hit = CreatureAttack.Of(c, "arc", pl);
                            hit.Dir = CreatureAttack.DirAway(pl, mid);
                            hit.Apply(pl);
                        }
                        else p.Violence(c.HeadChunk, (p.mainBodyChunk.pos - mid).normalized * 4f, p.mainBodyChunk, null, Creature.DamageType.Electric, DamageTable.ForCreature(c, "arc") / CreatureFights.LifePerResist, 20f);
                        break;
                    }
            }

            private static void Bolt(Room room, Vector2 from, Vector2 to, float width, float life)
            {
                float len = Vector2.Distance(from, to);
                int segs = Mathf.Max(1, Mathf.CeilToInt(len / 160f));
                Vector2 d = (to - from).normalized, perp = new Vector2(-d.y, d.x), prev = from;
                for (int i = 1; i <= segs; i++)
                {
                    Vector2 next = i == segs ? to : Vector2.Lerp(from, to, (float)i / segs) + perp * Random.Range(-18f, 18f);
                    room.AddObject(new MoreSlugcats.LightningBolt(prev, next, 0, width, life, 0.64f, 0.64f, false) { intensity = 1f });
                    prev = next;
                }
            }

            private void Autotomy(Centipede c)
            {
                if (_cutAt == null)
                {
                    _cutAt = ContentDb.Floats(ContentDb.Obj(Data, "autotomy"), "at");
                    _cutKeep = ContentDb.Ints(ContentDb.Obj(Data, "autotomy"), "keep");
                }
                float[] at = _cutAt;
                int[] keep = _cutKeep;
                if (_cuts >= Mathf.Min(at.Length, keep.Length) || c.grasps[0] != null || c.grasps[1] != null) return;
                CreatureHealth h = CreatureHealth.For(c);
                if (!_forceCut && h.Life > h.LifeMax * at[_cuts]) return;
                _forceCut = false;
                int n = c.bodyChunks.Length, k = keep[_cuts++];
                if (k >= n) return;
                Vector2 at0 = c.bodyChunks[k].pos;
                Centipede piece = CentipedeBody.Cut(c, k, "si_centiwing_piece");
                c.room.PlaySound(SoundID.Centipede_Shock, at0, 0.6f, 1.4f);
                for (int s = 0; s < 8; s++) c.room.AddObject(new Spark(at0, Custom.RNV() * Random.Range(3f, 10f), SparkColor, null, 8, 14));
                _boss.Note($"cut to {k} segments at life {h.Life}/{h.LifeMax}");
                if (piece == null) return;
                _boss.Minions.Add(piece.abstractCreature);
                int whole = MonsterDefs.Of(c)?.Body?.Segments ?? n;
                CreatureHealth.For(piece).SetMax(Mathf.RoundToInt(h.LifeMax / (float)whole * Num("autotomy", "pieceShare", 0.375f) * (n - k)));
                var ph = new Host(_boss, true);
                CreatureBehaviors.Attach(piece, ph);
                ph.Reset();
                _boss.Note($"piece {n - k} segments, life {CreatureHealth.For(piece).LifeMax}");
                foreach (BodyChunk ch in piece.bodyChunks) ch.vel += Custom.RNV() * 4f;
            }
        }
    }
}
