using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Creatures.Moves;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Bosses.SiLizard
{
    // 高墙主线 Boss：放大的红蜥蜴，平时全用雨世界 AI 与青蜥蜴的跳；玩家在房里时一直追，咬中后 bitePause 秒合嘴。走不到或太远时跳扑（CyanLeap，必要时换起跳点），掉出底边后跳回。
    [BossBehavior("si_lizard")]
    internal sealed class SiLizardBoss : Boss
    {
        private readonly Host _host;

        internal SiLizardBoss() => _host = new Host(this);

        internal override CreatureBehavior Behavior => _host;

        internal override string Move => _host.State;

        internal override Creature Spawn(Room room)
        {
            Creature c = SpawnAtDenOr(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
            if (c != null) c.abstractCreature.saveCreature = false;
            _host.Reset();
            return c;
        }

        internal override bool ForceMove(string key, Player player)
        {
            if (key != "leap" || !(Body is Lizard l) || l.room == null) return false;
            return _host.Leap(l, player, true);
        }

        private sealed class Host : CreatureBehavior
        {
            private readonly SiLizardBoss _boss;
            private Room _room;
            private List<IntVector2> _stand;
            private LizardJumpModule.JumpFinder _jump;
            private Lizard.Animation _anim;
            private bool _tongue, _pass;
            private int _cool, _pause, _lost, _search, _walk, _floor, _delay;
            private Vector2? _spot;

            internal Host(SiLizardBoss boss) => _boss = boss;

            internal string State => _jump != null ? (_pass ? "Pounce" : "Leap") : _spot != null ? "Reposition" : null;

            private Dictionary<string, object> Cfg => ContentDb.Obj(Data, "leap") ?? new Dictionary<string, object>();

            private float Num(string key, float def) => ContentDb.Float(Cfg, key, def);

            internal void Reset()
            {
                _jump = null;
                _spot = null;
                _room = null;
                _stand = null;
                _pause = _lost = _search = _walk = _floor = 0;
                _cool = Boss.Ticks(Num("first", 2f));
            }

            // 嘴与放置物在 Act 之后、碰撞之前处理
            internal override void PostUpdate()
            {
                if (!(Body is Lizard l) || l.room == null || l.dead) return;
                LizardBody.KeepInRoom(l);
                if (_pause > 0)
                {
                    _pause--;
                    l.JawOpen = Mathf.Min(l.JawOpen, 0.6f);
                }
                if (l.animation != Lizard.Animation.Jumping) return;
                if (_jump != null && l.jumpModule.actOnJump == _jump && _pause == 0) l.JawOpen = 1f;
                if (ContentDb.Bool(Data, "smashPlaced"))
                    foreach (BodyChunk c in l.bodyChunks)
                        PlacedSmash.Smash(l.room, new Rect(c.pos.x - c.rad - 6f, c.pos.y - c.rad - 6f, (c.rad + 6f) * 2f, (c.rad + 6f) * 2f), _boss.Note);
            }

            internal override CreatureAttack OnGrab(Creature attacker, Player p)
            {
                _pause = Mathf.Max(_pause, Boss.Ticks(ContentDb.Float(Data, "bitePause", 1f)));
                return base.OnGrab(attacker, p);
            }

            internal override void AfterAI()
            {
                if (!(Body is Lizard l) || l.room == null) return;
                if (l.room != _room) { _room = l.room; _stand = null; }
                Trace(l);
                Player p = TerraPlayers.Nearest(l.room, l.mainBodyChunk.pos);
                if (p == null || p.inShortcut) { Walked(l, null); return; }
                Track(l, p);
                if (_cool > 0 && _jump == null) _cool--;
                if (_search > 0) _search--;
                _lost = Reachable(l, p) ? 0 : _lost + 1;
                if (Jumping(l, p)) return;
                if (OnVoidFloor(l)) { Climb(l, p); return; }
                _floor = 0;
                if (_spot != null) { Walk(l, p); return; }
                LizardBody.Chase(l.AI);
                if (_cool == 0) Leap(l, p, false);
            }

            // 记成刚看到：最佳猜测即玩家实际位置，不改视线判定（吐口水仍要看得见）
            private static void Track(Lizard l, Player p)
            {
                Tracker.CreatureRepresentation r = l.AI.tracker.RepresentationForCreature(p.abstractCreature, true);
                if (r == null) return;
                r.forgetCounter = 0;
                if (r is Tracker.ElaborateCreatureRepresentation e && e.ghosts.Count > 0)
                {
                    if (e.ghosts.Count > 1) e.ghosts.RemoveRange(1, e.ghosts.Count - 1);
                    e.ghosts[0].Reset();
                    e.bestGhost = e.ghosts[0];
                    e.bestGhostDirty = false;
                }
                r.lastSeenCoord = p.abstractCreature.pos.WashNode();
            }

            // ---------- 跳扑 ----------

            /// <summary>条件满足（force 时只要站稳）且跳得到就蓄力；跳不到且走不到玩家处时找起跳点。返回是否发动或去换点。</summary>
            internal bool Leap(Lizard l, Player p, bool force)
            {
                if (p == null || _jump != null || !Ready(l)) return false;
                Vector2 c = MoveBehavior.Center(p);
                float d = Vector2.Distance(l.mainBodyChunk.pos, c) / 20f;
                bool stuck = _lost >= Boss.Ticks(Num("unreachable", 0.5f));
                if (!force && (d < Num("minRange", 4f) || d > Num("range", 40f) || !(stuck || d >= Num("far", 12f)))) return false;
                IntVector2 st = CyanLeap.StartTile(l);
                if (Aim(l, p, st, out CyanLeap.Plan plan, out IntVector2 goal, out bool land) && Launch(l, plan, goal, land, stuck)) return true;
                _cool = Mathf.Max(_cool, 10);
                if (!stuck || _search > 0) return false;
                _search = Boss.Ticks(1f);
                return Reposition(l, p);
            }

            // 落到玩家脚下（玩家站在蜥蜴能站的地面上），否则穿过玩家：站着时穿过脚边（连带撞碎脚下放的平台），悬空时穿过身体中心
            private bool Aim(Lizard l, Player p, IntVector2 st, out CyanLeap.Plan plan, out IntVector2 goal, out bool land)
            {
                Room room = l.room;
                float max = Num("maxSpeed", 46f);
                TerraPlayerState s = TerraPlayerState.For(p);
                goal = room.GetTilePosition(s.Feet + new Vector2(0f, 10f));
                land = s.Grounded && Standable(room, goal.x, goal.y, l.Template);
                if (land && CyanLeap.Solve(room, st, room.MiddleOfTile(goal), 40f, max, out plan)) return true;
                land = false;
                Vector2 c = s.Grounded ? s.Feet + new Vector2(0f, 6f) : MoveBehavior.Center(p);
                goal = room.GetTilePosition(c);
                return CyanLeap.Solve(room, st, c, l.mainBodyChunk.rad + 12f, max, out plan);
            }

            private bool Launch(Lizard l, CyanLeap.Plan plan, IntVector2 goal, bool land, bool stuck)
            {
                LizardJumpModule.JumpFinder f = CyanLeap.Start(l, plan, goal, land, land, Boss.Ticks(Num("tell", 0.75f)));
                if (f == null) return false;
                _jump = f;
                _pass = !land;
                float[] cd = Boss.Range(Cfg, stuck ? "stuckCooldown" : "cooldown", stuck ? 2f : 4f, stuck ? 3f : 6f);
                _cool = Boss.Ticks(Random.Range(cd[0], cd[1]));
                _boss.Note($"{State.ToLower()} from {plan.Start} to {goal}, v {plan.Vel.magnitude:0.0}, {plan.Ticks} ticks, charge {l.timeToRemainInAnimation}{(stuck ? ", player unreachable" : "")}");
                return true;
            }

            // 自己发动的跳：蓄力中跟着玩家重新瞄（起跳前 lock 秒锁定），落地后合嘴片刻；返回是否仍在这次跳里
            private bool Jumping(Lizard l, Player p)
            {
                if (_jump == null) return false;
                LizardJumpModule jm = l.jumpModule;
                if (jm.actOnJump != _jump || (l.animation != Lizard.Animation.PrepareToJump && l.animation != Lizard.Animation.Jumping))
                {
                    _boss.Note($"{(_pass ? "pounce" : "leap")} ended at {l.room.GetTilePosition(l.mainBodyChunk.pos)}, {Vector2.Distance(l.mainBodyChunk.pos, MoveBehavior.Center(p)) / 20f:0.0} tiles from the player");
                    _jump = null;
                    _pause = Mathf.Max(_pause, Boss.Ticks(Num("recover", 0.5f)));
                    return false;
                }
                if (l.animation == Lizard.Animation.PrepareToJump && l.timeInAnimation < l.timeToRemainInAnimation - 5 - Boss.Ticks(Num("lock", 0.25f))
                    && Aim(l, p, _jump.startPos, out CyanLeap.Plan plan, out IntVector2 goal, out bool land) && land == !_pass)
                    CyanLeap.Retarget(l, _jump, plan, goal, land);
                return true;
            }

            private bool Ready(Lizard l) =>
                l.Consious && l.grasps[0] == null && l.jumpModule != null && l.jumpModule.InStandardRunMode && !(l.tongue?.Out ?? false)
                && l.animation != Lizard.Animation.Spit && l.animation != Lizard.Animation.PrepareToLounge && l.animation != Lizard.Animation.Lounge
                && (LizardBody.Grounded(l) || OnVoidFloor(l));

            // ---------- 换起跳点 ----------

            // 寻路走得到、离玩家 minRange 格外的落脚格按离玩家由近到远试，取第一个跳得到玩家的
            private bool Reposition(Lizard l, Player p)
            {
                Room room = l.room;
                Vector2 c = MoveBehavior.Center(p);
                float min = Num("minRange", 4f) * 20f, max = Num("range", 40f) * 20f;
                var spots = new List<IntVector2>();
                IntVector2 me = CyanLeap.StartTile(l);
                foreach (IntVector2 t in Stand(l))
                {
                    float d = Vector2.Distance(room.MiddleOfTile(t), c);
                    if (d >= min && d <= max && t.FloatDist(me) > 1.5f && l.AI.pathFinder.CoordinateReachable(room.GetWorldCoordinate(t))) spots.Add(t);
                }
                spots.Sort((a, b) => (room.MiddleOfTile(a) - c).sqrMagnitude.CompareTo((room.MiddleOfTile(b) - c).sqrMagnitude));
                float speed = Num("maxSpeed", 46f);
                for (int i = 0; i < spots.Count && i < 30; i++)
                {
                    if (!CyanLeap.Solve(room, spots[i], c, l.mainBodyChunk.rad + 12f, speed, out _, 4)) continue;
                    _spot = room.MiddleOfTile(spots[i]);
                    _walk = Boss.Ticks(Num("walkTime", 5f));
                    _boss.Note($"reposition from {me} to {spots[i]} ({spots.Count} spots) to reach the player at {room.GetTilePosition(c)}");
                    return true;
                }
                _boss.Note($"no take-off spot reaches the player at {room.GetTilePosition(c)} ({spots.Count} spots)");
                return false;
            }

            // 雨世界 AI 跑向起跳点；途中能跳就跳，玩家又走得到了、超时都放弃
            private void Walk(Lizard l, Player p)
            {
                if (--_walk <= 0 || _lost == 0) { Walked(l, _lost == 0 ? "player reachable again" : "timed out"); return; }
                LizardBody.RunTo(l.AI, _spot.Value);
                if (Custom.DistLess(l.bodyChunks[1].pos, _spot.Value, 30f) || _walk % 10 == 0)
                {
                    int cool = _cool;
                    _cool = 0;
                    _search = 1;
                    if (Leap(l, p, true)) { Walked(l, null); return; }
                    _cool = cool;
                }
            }

            private void Walked(Lizard l, string why)
            {
                if (_spot == null) return;
                if (why != null) _boss.Note($"reposition stopped at {CyanLeap.StartTile(l)}: {why}");
                _spot = null;
                l.abstractCreature.abstractAI.freezeDestination = false;
            }

            // ---------- 掉出底边 ----------

            private static bool OnVoidFloor(Lizard l) => LizardBody.Bottom(l) < 32f && OverVoid(l.room, l.bodyChunks[1].pos);

            // 落稳后跳回落脚格：先按离玩家由近到远、再按离自己由近到远各试一批；一直跳不回去才挪到最近的落脚格
            private void Climb(Lizard l, Player p)
            {
                if (++_floor < Boss.Ticks(0.4f) || _floor % 20 != 0 || !Ready(l)) { CheckStranded(l); return; }
                Room room = l.room;
                IntVector2 st = CyanLeap.StartTile(l);
                Vector2 c = MoveBehavior.Center(p), me = room.MiddleOfTile(st);
                var tiles = new List<IntVector2>(Stand(l));
                foreach (bool nearPlayer in new[] { true, false })
                {
                    Vector2 o = nearPlayer ? c : me;
                    tiles.Sort((a, b) => (room.MiddleOfTile(a) - o).sqrMagnitude.CompareTo((room.MiddleOfTile(b) - o).sqrMagnitude));
                    for (int i = 0; i < tiles.Count && i < 40; i++)
                    {
                        if (!CyanLeap.Solve(room, st, room.MiddleOfTile(tiles[i]), 40f, CyanLeap.MaxPower, out CyanLeap.Plan plan, 4)) continue;
                        LizardJumpModule.JumpFinder f = CyanLeap.Start(l, plan, tiles[i], true, true, 0);
                        if (f == null) continue;
                        _jump = f;
                        _pass = false;
                        _boss.Note($"climb out of the void from {st} to {tiles[i]}, v {plan.Vel.magnitude:0.0}");
                        return;
                    }
                }
                CheckStranded(l);
            }

            private void CheckStranded(Lizard l)
            {
                if (_floor < Boss.Ticks(5f)) return;
                Room room = l.room;
                IntVector2 me = CyanLeap.StartTile(l);
                IntVector2? best = null;
                foreach (IntVector2 t in Stand(l))
                    if (best == null || t.FloatDist(me) < best.Value.FloatDist(me)) best = t;
                _floor = 0;
                if (best == null) return;
                Vector2 to = room.MiddleOfTile(best.Value);
                foreach (BodyChunk b in l.bodyChunks) b.HardSetPosition(to + Custom.RNV());
                Log.Warn($"boss si_lizard: stranded under the room at {me}, moved to {best.Value}");
            }

            // ---------- 地形 ----------

            private static bool Ground(Room room, int x, int y)
            {
                Room.Tile t = room.GetTile(x, y);
                return t.Solid || t.Terrain == Room.Tile.TerrainType.Floor || t.Terrain == Room.Tile.TerrainType.Slope;
            }

            private static bool Standable(Room room, int x, int y, CreatureTemplate t)
            {
                var c = new IntVector2(x, y);
                return Ground(room, x, y - 1) && !room.GetTile(c).Solid && room.aimap.TileAccessibleToCreature(c, t) && !room.aimap.getAItile(x, y).narrowSpace;
            }

            private static bool OverVoid(Room room, Vector2 pos)
            {
                IntVector2 t = room.GetTilePosition(pos);
                for (int y = t.y; y >= 0; y--) if (Ground(room, t.x, y)) return false;
                return true;
            }

            private List<IntVector2> Stand(Lizard l)
            {
                if (_stand != null) return _stand;
                Room room = l.room;
                _stand = new List<IntVector2>();
                for (int x = 1; x < room.TileWidth - 1; x++)
                    for (int y = 1; y < room.TileHeight - 1; y++)
                        if (Standable(room, x, y, l.Template)) _stand.Add(new IntVector2(x, y));
                return _stand;
            }

            // 雨世界寻路走得到玩家脚下（或其下两格内，起跳时也算）
            private static bool Reachable(Lizard l, Player p)
            {
                Room room = l.room;
                IntVector2 t = room.GetTilePosition(TerraPlayerState.For(p).Feet + new Vector2(0f, 10f));
                for (int i = 0; i <= 2; i++)
                    if (l.AI.pathFinder.CoordinateReachable(room.GetWorldCoordinate(new IntVector2(t.x, t.y - i)))) return true;
                return false;
            }

            // 日志：钻出管道、起跳、吐口水、出舌（调数值与测试用）
            private void Trace(Lizard l)
            {
                if (l.shortcutDelay > _delay) Log.Info($"boss si_lizard: out of a pipe at {l.room.GetTilePosition(l.mainBodyChunk.pos)}");
                _delay = l.shortcutDelay;
                if (l.animation != _anim && (l.animation == Lizard.Animation.Jumping || l.animation == Lizard.Animation.Spit))
                    Log.Info($"boss si_lizard: {(l.animation == Lizard.Animation.Jumping ? "jump" : "spit")} at {l.room.GetTilePosition(l.mainBodyChunk.pos)}");
                _anim = l.animation;
                bool t = l.tongue != null && l.tongue.Out;
                if (t && !_tongue) Log.Info($"boss si_lizard: tongue at {l.room.GetTilePosition(l.mainBodyChunk.pos)}");
                _tongue = t;
            }
        }
    }
}
