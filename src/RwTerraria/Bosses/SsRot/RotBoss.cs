using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Progression;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Bosses.SsRot
{
    // 腐化大球（SS_D06）：身体见 RotSphere，本体是不受伤的替身；6 个 X 团各有血量、只被改装喷枪伤（Spray），血条为其和，全灭即打败。
    // 每死一团放菌更勤、突刺冷却更短。死掉的 X 团按里程碑存档，离开、死亡都不复活；打败时整球变灰、随从死去、SS 别处的长腿菌巢停止补生。
    [BossBehavior(Id)]
    internal sealed class RotBoss : Boss
    {
        internal const string Id = "ss_rot";
        private const string PartsKey = "bossParts:" + Id;

        private sealed class Telegraph
        {
            internal readonly List<DaddyCorruption.Bulb> Bulbs = new List<DaddyCorruption.Bulb>();
            internal Vector2 At, Look;
            internal int T, Len;
        }

        private static RotBoss _fighting;

        private RotSphere.Body _sphere;
        private float[] _life;
        private int[] _sprayTick;
        private int _spawnTimer, _thrustCooldown, _near;
        private Telegraph _spawnTell, _thrustTell;
        private Thrust _thrust;

        private Dictionary<string, object> Cfg(string key) => ContentDb.Obj(Def.Raw, key);
        private float Num(string block, string key, float def) => ContentDb.Float(Cfg(block), key, def);

        internal override string Move => _thrust != null ? "thrust" : _thrustTell != null ? "thrustTell" : _spawnTell != null ? "spawnTell" : "idle";

        private int Dead
        {
            get
            {
                int n = 0;
                foreach (float l in _life) if (l <= 0f) n++;
                return n;
            }
        }

        internal override Creature Spawn(Room room)
        {
            _sphere = RotSphere.Of(room);
            if (_sphere == null || _sphere.Cysts.Count == 0) { Log.Error($"boss {Id}: no rot sphere in {room.abstractRoom.name}"); return null; }
            var dead = new HashSet<string>(SaveFlags.Value(room.game, PartsKey)?.Split('.') ?? new string[0]);
            _life = new float[_sphere.Cysts.Count];
            _sprayTick = new int[_life.Length];
            for (int i = 0; i < _life.Length; i++)
            {
                _life[i] = dead.Contains(i.ToString()) ? 0f : Num("cysts", "life", 100f);
                if (_life[i] > 0f) RotGrowth.Shield(room, _sphere.Cysts[i].tile, true);
            }
            Creature c = BossProxy.Spawn(room, room.MiddleOfTile(0, 0), 1f);
            if (c == null) return null;
            CreatureHealth.For(c).DontTakeDamage = true;
            _spawnTimer = SpawnInterval();
            _thrustCooldown = _near = 0;
            _spawnTell = _thrustTell = null;
            _thrust = null;
            _fighting = this;
            Note($"cysts {string.Join(" ", System.Array.ConvertAll(_life, l => l.ToString("0")))}");
            return c;
        }

        internal override bool BarLife(out int life, out int max)
        {
            life = max = 0;
            if (_life == null) return false;
            foreach (float l in _life) life += Mathf.CeilToInt(l);
            max = _life.Length * Mathf.RoundToInt(Num("cysts", "life", 100f));
            return true;
        }

        private int SpawnInterval() =>
            Ticks(Mathf.Max(Num("minions", "minInterval", 11f), Num("minions", "interval", 20f) - Num("minions", "perKill", 3f) * Dead));

        internal override void FightUpdate(Player player)
        {
            BossProxy.Place(Body, Room.MiddleOfTile(0, 0), Room.MiddleOfTile(0, 0));
            if (Dead >= _life.Length) return;
            SpawnMinions();
            Thrusts(player);
            // 长腿菌是瞎的：同一团腐化长出来的，每帧告诉它们玩家在哪（同原版被舔时的用法），之后的追猎全走原版
            foreach (AbstractCreature ac in Minions)
                if (ac.realizedCreature != null && !ac.state.dead) ac.abstractAI?.RealAI?.tracker?.SeeCreature(player.abstractCreature);
        }

        // ---------- 长腿菌 ----------

        private void SpawnMinions()
        {
            if (_spawnTell != null && !Tick(_spawnTell))
            {
                SpawnLongLegs(_spawnTell.At);
                _spawnTell = null;
            }
            if (--_spawnTimer > 0) return;
            _spawnTimer = SpawnInterval();
            if (_spawnTell != null) return;
            int alive = 0;
            foreach (AbstractCreature ac in Minions) if (!ac.slatedForDeletion && !(ac.state?.dead ?? false)) alive++;
            List<object> caps = ContentDb.List(Cfg("minions"), "caps");
            int cap = caps.Count == 0 ? 2 : System.Convert.ToInt32(caps[Mathf.Min(Dead, caps.Count - 1)]);
            if (alive >= cap) { Note($"spawn skipped: {alive}/{cap} long legs"); return; }
            StartSpawn();
        }

        private void StartSpawn()
        {
            var living = new List<int>();
            for (int i = 0; i < _life.Length; i++) if (_life[i] > 0f) living.Add(i);
            Vector2 cyst = _sphere.Cysts[living[Random.Range(0, living.Count)]].pos;
            Vector2 exit = Vector2.zero;
            foreach (object o in ContentDb.List(Cfg("minions"), "exits"))
            {
                var t = (List<object>)o;
                Vector2 e = Room.MiddleOfTile(System.Convert.ToInt32(t[0]), System.Convert.ToInt32(t[1]));
                if (exit == Vector2.zero || Vector2.Distance(e, cyst) < Vector2.Distance(exit, cyst)) exit = e;
            }
            _spawnTell = Tell(_sphere.SurfacePoint(exit), exit, Num("minions", "telegraph", 2f), 100f);
            Room.PlaySound(SoundID.Daddy_React_To_Noise, exit, 1f, 0.8f);
            Note($"long legs telegraph at {Room.GetTilePosition(exit)} for cyst at {Room.GetTilePosition(cyst)}");
        }

        private void SpawnLongLegs(Vector2 at)
        {
            AbstractCreature ac = Creatures.Monsters.Create("DaddyLongLegs", Room.world, Room.GetWorldCoordinate(at), Room.game.GetNewID());
            if (ac == null) return;
            ac.saveCreature = false;
            Minions.Add(ac);
            Room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            Note($"long legs out at {Room.GetTilePosition(at)}, minions {Minions.Count}");
        }

        // ---------- 突刺 ----------

        private void Thrusts(Player player)
        {
            if (_thrust != null)
            {
                if (!_thrust.slatedForDeletetion) return;
                _thrust = null;
                _thrustCooldown = Ticks(Mathf.Max(Num("thrust", "minCooldown", 5f), Num("thrust", "cooldown", 8f) - Num("thrust", "perKill", 0.5f) * Dead));
            }
            if (_thrustTell != null)
            {
                _thrustTell.Look = player.mainBodyChunk.pos;
                if (Tick(_thrustTell)) return;
                Shoot(player);
                _thrustTell = null;
                return;
            }
            if (_thrustCooldown > 0) _thrustCooldown--;
            float d = player.dead || player.inShortcut ? -1f : _sphere.SurfaceDistance(player.mainBodyChunk.pos);
            _near = d > 0f && d <= Num("thrust", "near", 12f) * 20f ? _near + 1 : 0;
            if (_near >= Ticks(Num("thrust", "dwell", 1.5f)) && _thrustCooldown <= 0) StartThrust(player);
        }

        private void StartThrust(Player player)
        {
            _near = 0;
            Vector2 s = _sphere.SurfacePoint(player.mainBodyChunk.pos);
            _thrustTell = Tell(s, player.mainBodyChunk.pos, Num("thrust", "telegraph", 0.8f), 60f);
            Room.PlaySound(SoundID.Daddy_React_To_Tentacle_Touch, s, 1f, 1f);
            Note($"thrust telegraph at {Room.GetTilePosition(s)}, player at {Room.GetTilePosition(player.mainBodyChunk.pos)}");
        }

        private void Shoot(Player player)
        {
            // 根部：离预兆点最近、长在空格上（球面外侧）的活菌球
            var roots = new List<DaddyCorruption.Bulb>();
            int n = ContentDb.Int(Cfg("thrust"), "legs", 3);
            var pool = new List<DaddyCorruption.Bulb>();
            foreach (DaddyCorruption.Bulb b in _sphere.Dc.allBulbs)
                if (b.leg == null && !_sphere.Cysts.Contains(b) && !Room.GetTile(b.tile).Solid && RotGrowth.Alive(b) && Custom.DistLess(b.stuckPos, _thrustTell.At, 100f)) pool.Add(b);
            pool.Sort((a, b) => Vector2.Distance(a.stuckPos, _thrustTell.At).CompareTo(Vector2.Distance(b.stuckPos, _thrustTell.At)));
            for (int i = 0; i < pool.Count && roots.Count < n; i++) roots.Add(pool[i]);
            if (roots.Count == 0) { Note("thrust: no living bulbs there"); _thrustCooldown = Ticks(1f); return; }
            float reach = Num("thrust", "reach", 12f) * 20f;
            _thrust = new Thrust(_sphere, roots, player.mainBodyChunk.pos, reach, Num("thrust", "fan", 30f), reach / Ticks(Num("thrust", "dragSeconds", 2.4f)), Ticks(Num("thrust", "hold", 1f)));
            Room.AddObject(_thrust);
            Note($"thrust from {Room.GetTilePosition(roots[0].stuckPos)} at {Room.GetTilePosition(player.mainBodyChunk.pos)}");
        }

        // ---------- 预兆 ----------

        // 球面点 at 半径 radius 内的活菌球：鼓起、望向 look
        private Telegraph Tell(Vector2 at, Vector2 look, float seconds, float radius)
        {
            var t = new Telegraph { At = at, Look = look, Len = Ticks(seconds) };
            foreach (DaddyCorruption.Bulb b in _sphere.Dc.allBulbs)
                if (Custom.DistLess(b.stuckPos, at, radius) && RotGrowth.Alive(b)) t.Bulbs.Add(b);
            return t;
        }

        // 推进一 tick，没完返回 true
        private bool Tick(Telegraph t)
        {
            float k = ++t.T / (float)t.Len;
            foreach (DaddyCorruption.Bulb b in t.Bulbs)
            {
                _sphere.Swells[b] = t.T < t.Len ? k : 0f;
                b.nextLookDir = b.lookDir = (t.Look - b.stuckPos).normalized;
                b.light = Mathf.Max(b.light, k);
                b.closed = 0f;
            }
            return t.T < t.Len;
        }

        private void EndTell(Telegraph t)
        {
            if (t == null) return;
            foreach (DaddyCorruption.Bulb b in t.Bulbs) _sphere.Swells[b] = 0f;
        }

        // ---------- 受击 ----------

        /// <summary>改装喷枪的喷流经过房间 px 处：周围一格内的活 X 团按 sprayDps 掉血（每 tick 至多一次），碰到突刺的小腿即收回。</summary>
        internal static void Spray(Room room, Vector2 at)
        {
            RotBoss b = _fighting;
            if (b == null || b.State != BossState.Fight || b.Room != room) return;
            b._thrust?.Sprayed(at);
            IntVector2 c = room.GetTilePosition(at);
            for (int i = 0; i < b._life.Length; i++)
            {
                IntVector2 t = b._sphere.Cysts[i].tile;
                if (b._life[i] <= 0f || System.Math.Abs(t.x - c.x) > 1 || System.Math.Abs(t.y - c.y) > 1 || b._sprayTick[i] == room.game.clock) continue;
                b._sprayTick[i] = room.game.clock;
                b._life[i] -= b.Num("cysts", "sprayDps", 30f) / 40f;
                if (b._life[i] <= 0f) b.CystDown(i);
            }
        }

        /// <summary>武器判定框（泰拉 px）碰到突刺的小腿即收回。</summary>
        internal static void Hit(Room room, Rect box, float roomH)
        {
            RotBoss b = _fighting;
            if (b?._thrust != null && b.Room == room) b._thrust.Hit(box, roomH);
        }

        private void CystDown(int i)
        {
            _life[i] = 0f;
            RainWorldGame game = Room.game;
            using (SaveFlags.Milestone())
            {
                string had = SaveFlags.Value(game, PartsKey);
                SaveFlags.SetValue(game, PartsKey, string.IsNullOrEmpty(had) ? i.ToString() : had + "." + i);
                RotGrowth.Shield(Room, _sphere.Cysts[i].tile, false);
                RotGrowth.Grey(Room, new[] { _sphere.Cysts[i].tile });
                if (Dead >= _life.Length) Fall();
            }
            game.rainWorld.progression.SaveDeathPersistentDataOfCurrentState(false, false);
            Room.PlaySound(SoundID.Daddy_Digestion_Init, _sphere.Cysts[i].pos, 1f, 0.7f);
            Note($"cyst {i} at {_sphere.Cysts[i].tile} down, {_life.Length - Dead} left");
        }

        // 最后一团死去：整球变灰、随从死去、别处的长腿菌巢停止补生；本体清零后由框架记打败
        private void Fall()
        {
            foreach (AbstractCreature ac in Minions) ac.realizedCreature?.Die();
            RotGrowth.Grey(Room, _sphere.Dc.tiles);
            RotGrowth.StopOtherDens(Room.game);
            Stop();
            Health.Life = 0;
        }

        private void Stop()
        {
            EndTell(_spawnTell);
            EndTell(_thrustTell);
            _spawnTell = _thrustTell = null;
            if (_thrust != null)
            {
                _thrust.Retract();
                _thrust = null;
            }
        }

        // ---------- 测试 ----------

        // spawn 立即预兆放长腿菌，thrust 立即对玩家预兆突刺，kill<i> 直接打死第 i 团
        internal override bool ForceMove(string key, Player player)
        {
            if (_life == null) return false;
            if (key == "spawn") { if (_spawnTell == null) StartSpawn(); return true; }
            if (key == "thrust") { if (_thrust == null && _thrustTell == null) StartThrust(player); return true; }
            if (key.StartsWith("kill") && int.TryParse(key.Substring(4), out int i) && i >= 0 && i < _life.Length && _life[i] > 0f) { CystDown(i); return true; }
            return false;
        }

        internal override void Despawn()
        {
            Stop();
            if (_fighting == this) _fighting = null;
            base.Despawn();
        }

        internal override void Defeated()
        {
            if (_fighting == this) _fighting = null;
        }
    }
}
