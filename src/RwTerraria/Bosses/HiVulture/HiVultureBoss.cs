using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Creatures.Moves;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Bosses.HiVulture
{
    // 工业区主线 Boss：魔王秃鹫，分地面与空中；招式间隙地面爬向玩家，空中盘在玩家斜上方。
    // 冲撞、俯冲与落地撞碎玩家放置物。
    [BossBehavior("hi_vulture")]
    internal sealed class HiVultureBoss : Boss
    {
        private readonly VultureHost _body = new VultureHost();
        private readonly PeckFlurry _peck;
        private readonly JetRam _ram;
        private readonly TakeOffMove _takeOff;
        private readonly LandMove _land;
        private readonly JetDive _dive;
        private readonly TuskShot _tusk;
        private readonly FeatherFan _feathers;
        private readonly VultureMove[] _all;
        private int _peckCd, _ramCd, _diveCd, _tuskCd, _featherCd, _stateTime, _airMoves, _high, _idle;
        private Move _lastAir;
        private bool _wasAir, _hold;

        internal override string Move => _body.State;

        internal TuskShot Tusk => _tusk;
        internal override CreatureBehavior Behavior => _body;

        internal HiVultureBoss()
        {
            _peck = new PeckFlurry(_body);
            _ram = new JetRam(_body);
            _takeOff = new TakeOffMove(_body);
            _land = new LandMove(_body);
            _dive = new JetDive(_body);
            _tusk = new TuskShot(_body);
            _feathers = new FeatherFan(_body);
            _all = new VultureMove[] { _peck, _ram, _takeOff, _land, _dive, _tusk, _feathers };
            _body.Ended = Ended;
        }

        internal override Creature Spawn(Room room)
        {
            _body.Root = MonsterData;
            _body.Source = Def.Id;
            _body.Noter = Note;
            _body.SmashPlaced = true;
            Creature c = SpawnAtDenOr(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
            if (c != null) c.abstractCreature.saveCreature = false;
            _body.Reset();
            _body.Dest = null;
            _body.Tusks = _tusk;
            _body.Air = null;
            _body.TuskRange = ContentDb.Float(ContentDb.Obj(MonsterData, "tusk"), "maxRange", 0f);
            _peckCd = _ramCd = _diveCd = _tuskCd = _featherCd = _stateTime = _airMoves = _high = _idle = 0;
            _lastAir = null;
            return c;
        }

        internal override void Despawn()
        {
            _body.Reset();
            _body.Tusks = null;
            base.Despawn();
        }

        internal override void FightUpdate(Player player)
        {
            if (!(Body is Vulture v) || v.room == null) return;
            _body.HoldModes();
            if (_body.Air == null) _body.Air = _body.Airborne;
            float rage = Health != null ? 1f - (float)Health.Life / Health.LifeMax : 0f;
            foreach (VultureMove m in _all) m.Rage = rage;
            if (_peckCd > 0) _peckCd--;
            if (_ramCd > 0) _ramCd--;
            if (_diveCd > 0) _diveCd--;
            if (_tuskCd > 0) _tuskCd--;
            if (_featherCd > 0) _featherCd--;
            bool air = _body.Airborne;
            if (air != _wasAir) { _wasAir = air; _stateTime = 0; Note(air ? "airborne" : "grounded"); }
            _stateTime++;
            if (_body.Update(player) && v.Consious && player != null) Decide(v, player, air);
        }

        internal override bool ForceMove(string key, Player p)
        {
            // hold：停止自己出招（只跟随），free：恢复
            if (key == "hold" || key == "free") { _hold = key == "hold"; return true; }
            // noreel / reel：獠牙拴住后不收绳 / 照常收绳
            if (key == "noreel" || key == "reel") { _tusk.NoReel = key == "noreel"; return true; }
            if (key == "tuskLatch") { _tusk.ForceLatch(p); return true; }
            foreach (VultureMove m in _all)
                if (m.Key == key) { m.Begin(p); return true; }
            return false;
        }

        private void Decide(Vulture v, Player p, bool air)
        {
            if (_hold) { _body.Dest = air ? Hover(v, p) : _body.Beside(MoveBehavior.Center(p), _peck.Reach * 0.75f); return; }
            Vector2 c = MoveBehavior.Center(p);
            TerraPlayerState st = TerraPlayerState.For(p);
            if (!air)
            {
                _body.Dest = _body.Beside(c, _peck.Reach * ContentDb.Float(ContentDb.Obj(MonsterData, "peck"), "standoff", 0.75f));
                float ground = _body.Ground, dx = c.x - v.mainBodyChunk.pos.x, dy = st.Feet.y - ground;
                var ram = ContentDb.Obj(MonsterData, "ram");
                var to = ContentDb.Obj(MonsterData, "takeoff");
                _high = dy > ContentDb.Float(to, "highDy", 90f) ? _high + 1 : 0;
                _idle++;
                if (_peckCd == 0 && _peck.InRange(p, 0f)) { _peck.Begin(p); return; }
                if (_ramCd == 0 && Mathf.Abs(dx) <= ContentDb.Float(ram, "range", 400f) && Mathf.Abs(dx) >= ContentDb.Float(ram, "minDist", 140f)
                    && Mathf.Abs(dy) <= ContentDb.Float(ram, "maxDy", 60f) && _body.Lane(new Vector2(v.mainBodyChunk.pos.x, ground + 10f), c)) { _ram.Begin(p); return; }
                if (Mathf.Abs(dx) > ContentDb.Float(ram, "range", 400f) + 60f || _high > Ticks(ContentDb.Float(to, "highTime", 0.5f))
                    || _stateTime > Ticks(ContentDb.Float(to, "groundTime", 6f)) || _idle > Ticks(ContentDb.Float(to, "idleTime", 2f))) _takeOff.Begin(p);
                return;
            }
            _body.Dest = Hover(v, p);
            var land = ContentDb.Obj(MonsterData, "land");
            if (st.Grounded && (_airMoves >= ContentDb.Int(land, "afterMoves", 2) || _stateTime > Ticks(ContentDb.Float(land, "afterTime", 6f))) && _land.Spot(p).HasValue)
            {
                _land.Begin(p);
                return;
            }
            float d = Vector2.Distance(_body.Head.pos, c);
            bool sees = v.room.VisualContact(_body.Head.pos, c);
            var pick = new System.Collections.Generic.List<VultureMove>();
            if (_tuskCd == 0 && _tusk.Ready && sees && InRange(_tusk, d, 250f, 1650f)) pick.Add(_tusk);
            if (_featherCd == 0 && sees && InRange(_feathers, d, 150f, 600f)) pick.Add(_feathers);
            if (_diveCd == 0 && sees && InRange(_dive, d, 120f, 520f)) pick.Add(_dive);
            if (pick.Count > 1) pick.Remove(_lastAir as VultureMove);
            if (pick.Count == 0) return;
            float sum = 0f;
            foreach (VultureMove m in pick) sum += Weight(m);
            float r = Random.value * sum;
            foreach (VultureMove m in pick)
                if ((r -= Weight(m)) <= 0f || m == pick[pick.Count - 1]) { m.Begin(p); return; }
        }

        private bool InRange(VultureMove m, float d, float lo, float hi)
        {
            float[] r = ContentDb.Floats(ContentDb.Obj(MonsterData, m.Key), "range");
            if (r.Length >= 2) { lo = r[0]; hi = r[1]; }
            else if (r.Length == 1) hi = r[0];
            return d >= lo && d <= hi;
        }

        private float Weight(VultureMove m) => ContentDb.Float(ContentDb.Obj(MonsterData, m.Key), "weight", 1f);

        private Vector2 Hover(Vulture v, Player p)
        {
            Vector2 c = MoveBehavior.Center(p);
            var hover = ContentDb.Obj(MonsterData, "hover");
            int side = v.mainBodyChunk.pos.x >= c.x ? 1 : -1;
            return c + new Vector2(side * ContentDb.Float(hover, "side", 220f), ContentDb.Float(hover, "height", 170f));
        }

        private void Ended(Move m, Move.Result r)
        {
            float cd = ContentDb.Float(ContentDb.Obj(MonsterData, m.Key), "cooldown", 0f);
            if (m == _peck) _peckCd = Ticks(cd);
            else if (m == _ram) _ramCd = Ticks(cd);
            else if (m == _dive) _diveCd = Ticks(cd);
            else if (m == _feathers) _featherCd = Ticks(cd);
            else if (m == _tusk) _tuskCd = Ticks(cd);
            bool airMove = m == _dive || m == _tusk || m == _feathers;
            if (airMove) _lastAir = m;
            if (airMove && r == Creatures.Moves.Move.Result.Done) _airMoves++;
            // 落不下去也清零：先回去出空中招，不连着重试
            if (m == _takeOff || m == _land) _airMoves = 0;
            if (m == _land && r == Creatures.Moves.Move.Result.Cancelled) _stateTime = 0;
            _idle = 0;
            _body.Rest(0);
        }
    }
}
