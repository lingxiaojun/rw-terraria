using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Creatures.Moves;
using UnityEngine;

namespace RwTerraria.Bosses.SuLizard
{
    [BossBehavior("su_lizard")]
    internal sealed class SuLizardBoss : Boss
    {
        private readonly MoveBehavior _body = new MoveBehavior { ChaseWhenIdle = true };
        private readonly Charge _charge;
        private readonly Leap _leap;
        private int _chargeCd, _retry, _lost, _searchCd;
        private Vector2 _failedAt;
        private bool? _reachSeen;

        internal override string Move => _body.State;
        internal override CreatureBehavior Behavior => _body;

        internal SuLizardBoss()
        {
            _charge = new Charge(_body);
            _leap = new Leap(_body);
            _body.Phase = () => PhaseData;
            _body.Ended = Ended;
        }

        internal override Creature Spawn(Room room)
        {
            _body.Root = MonsterData;
            _body.Source = Def.Id;
            _body.SmashPlaced = ContentDb.Bool(MonsterData, "smashPlaced");
            _body.Noter = Note;
            Creature c = SpawnAtDenOr(room, Def.Spawn ?? new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
            if (c != null) c.abstractCreature.saveCreature = false;
            _body.Reset();
            _body.TargetVelX = 0f;
            _retry = 0;
            _lost = 0;
            _searchCd = 0;
            _reachSeen = null;
            ChargeCooldown();
            return c;
        }

        internal override void Despawn()
        {
            _body.Reset();
            base.Despawn();
        }

        internal override void FightUpdate(Player player) => Act(FightTarget(player));

        protected override void Act(Creature target)
        {
            if (!(Body is Lizard l) || l.room == null) return;
            if (_chargeCd > 0) _chargeCd--;
            if (_retry > 0) _retry--;
            if (_searchCd > 0) _searchCd--;
            if (_body.Update(target)) Decide(l, target);
        }

        private void Decide(Lizard l, Creature p)
        {
            if (!l.Consious || p == null) return;
            Vector2 feet = MoveBehavior.Feet(p);
            float dx = MoveBehavior.Center(p).x - l.bodyChunks[1].pos.x, dy = feet.y - LizardBody.Bottom(l);
            // 不可达持续 0.5 秒才算，寻路刷新与目标起跳的抖动不改判。
            _lost = Reachable(l, feet) ? 0 : _lost + 1;
            bool reach = _lost < Ticks(0.5f);
            if (_reachSeen != reach)
            {
                _reachSeen = reach;
                Note($"{p.Template.type} at {l.room.GetTilePosition(MoveBehavior.Center(p))} {(reach ? "reachable" : "unreachable")}");
            }
            if (reach && Mathf.Abs(dx) <= ContentDb.Float(MonsterData, "near", 10f) * 20f)
            {
                if (MoveBehavior.Grounded(p) && _chargeCd == 0 && Mathf.Abs(dy) < 40f && Mathf.Abs(dx) >= 80f && LizardBody.Grounded(l)
                    && LizardBody.Facing(l, MoveBehavior.Center(p)) && Lane(l, dx))
                    _charge.Begin(p);
                return;
            }
            if (_retry > 0) return;
            Vector2 c = MoveBehavior.Center(p);
            bool spots = !reach && (_searchCd == 0 || (c - _failedAt).sqrMagnitude >= 40f * 40f);
            if (_leap.TryLeap(p, spots) != false) return;
            if (spots)
            {
                _failedAt = c;
                _searchCd = Ticks(ContentDb.Float(MonsterData, "search", 3f));
            }
            _retry = reach ? 5 : Ticks(ContentDb.Float(MonsterData, "retry", 1f));
        }

        private static bool Reachable(Lizard l, Vector2 feet)
        {
            Room room = l.room;
            IntVector2 t = room.GetTilePosition(feet + new Vector2(0f, 10f));
            for (int i = 0; i <= 2; i++)
                if (l.AI.pathFinder.CoordinateReachable(room.GetWorldCoordinate(new IntVector2(t.x, t.y - i)))) return true;
            return false;
        }

        private static bool Lane(Lizard l, float dx)
        {
            Room room = l.room;
            float y = LizardBody.Bottom(l);
            int dir = dx > 0f ? 1 : -1, x0 = room.GetTilePosition(l.mainBodyChunk.pos).x, x1 = room.GetTilePosition(new Vector2(l.mainBodyChunk.pos.x + dx, y)).x;
            int pit = 0;
            for (int x = x0; x != x1 + dir; x += dir)
            {
                int ty = room.GetTilePosition(new Vector2(0f, y + 10f)).y;
                if (room.GetTile(x, ty).Solid && room.GetTile(x, ty + 1).Solid) return false;
                Room.Tile below = room.GetTile(x, ty - 1);
                pit = below.Solid || below.Terrain == Room.Tile.TerrainType.Floor || below.Terrain == Room.Tile.TerrainType.Slope || room.GetTile(x, ty).Solid ? 0 : pit + 1;
                if (pit > 2) return false;
            }
            return true;
        }

        private void ChargeCooldown()
        {
            float[] cd = Range(ContentDb.Obj(MonsterData, "charge"), "cooldown", 3f, 5f);
            _chargeCd = Ticks(Random.Range(cd[0], cd[1]));
        }

        private void Ended(Move m, Move.Result r)
        {
            if (m == _charge) ChargeCooldown();
            bool cancelled = r == Creatures.Moves.Move.Result.Cancelled;
            _retry = Ticks(cancelled ? ContentDb.Float(MonsterData, "retry", 1f) : ContentDb.Float(MonsterData, "rest", 0f));
            _body.Rest(0);
        }
    }
}
