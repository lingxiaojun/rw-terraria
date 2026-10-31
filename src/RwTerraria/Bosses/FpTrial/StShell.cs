using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using MoreSlugcats;
using RwTerraria.Combat;
using RwTerraria.Creatures;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Bosses.FpTrial
{
    // 茅草裂片的激光、业力网格物件借用 STOracleBehavior 数据壳（oracle 指向五块卵石）；它们对玩家的 Die 与爆炸 Violence 按招式伤害键结算成泰拉命中，Boss 不在战斗中时不伤害。
    internal sealed class StShell
    {
        private static readonly ConditionalWeakTable<STOracleBehavior, StShell> Shells = new ConditionalWeakTable<STOracleBehavior, StShell>();
        private static readonly ConditionalWeakTable<UpdatableAndDeletable, string> Keys = new ConditionalWeakTable<UpdatableAndDeletable, string>();
        private static bool _hooked;

        internal readonly STOracleBehavior B;
        private readonly FpTrialBoss _boss;

        internal StShell(FpTrialBoss boss, Oracle oracle)
        {
            Hook();
            _boss = boss;
            B = (STOracleBehavior)FormatterServices.GetUninitializedObject(typeof(STOracleBehavior));
            B.oracle = oracle;
            B.boxBounds = new Rect(180f, 40f, 620f, 620f);
            B.midPoint = new Vector2(490f, 370f);
            B.gridPositions = new Vector2[13, 13];
            for (int i = 0; i < 13; i++)
                for (int j = 0; j < 13; j++)
                    B.gridPositions[i, j] = new Vector2(240f + i * 40f, 590f - j * 40f);
            Shells.Add(B, this);
        }

        internal Player Player { get => B.player; set => B.player = value; }

        internal T Add<T>(T obj, string key = null) where T : UpdatableAndDeletable
        {
            if (key != null) Keys.Add(obj, key);
            B.oracle.room.AddObject(obj);
            return obj;
        }

        internal bool Owns(UpdatableAndDeletable u)
        {
            switch (u)
            {
                case STOracleBehavior.Laser l: return l.parent == B;
                case STOracleBehavior.KarmicGrid g: return g.parent == B;
                case STOracleBehavior.KarmicBomb k: return k.parent == B;
                default: return false;
            }
        }

        internal CreatureAttack Attack(Player p, string key, Vector2 from)
        {
            Creature body = _boss.Body;
            if (body == null || _boss.State != BossState.Fight) return null;
            return new CreatureAttack { Key = key, Source = "fp " + key, Damage = DamageTable.ForCreature(body, key), Dir = CreatureAttack.DirAway(p, from),
                Knockback = Core.ContentDb.Float(Core.ContentDb.Obj(_boss.Def.MonsterDef?.Raw, "knockback"), key, 1f) };
        }

        private const float ExplodeRad = 200f;

        private void BeamHit(STOracleBehavior.Laser l)
        {
            Player p = Player;
            Room room = l.room;
            if (p == null || room == null || p.room != room) return;
            Vector2 a = l.startPos, end = a + RWCustom.Custom.DegToVec(l.dir) * 600f;
            RWCustom.IntVector2? wall = SharedPhysics.RayTraceTilesForTerrainReturnFirstSolid(room, a, end);
            if (wall.HasValue) end = room.MiddleOfTile(wall.Value);
            Vector2 at = p.mainBodyChunk.pos;
            if (Vector2.Distance(RWCustom.Custom.ClosestPointOnLineSegment(a, end, at), at) > l.width * 1.25f + p.mainBodyChunk.rad) return;
            if (wall.HasValue && Vector2.Distance(at, end) < ExplodeRad) return;
            Attack(p, "directedBeam", a)?.Apply(p);
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            On.MoreSlugcats.STOracleBehavior.Laser.Update += (orig, self, eu) =>
            {
                if (!Shells.TryGetValue(self.parent, out StShell s)) { orig(self, eu); return; }
                string key = Keys.TryGetValue(self, out string k) ? k : "fan";
                PlayerHooks.As(p => s.Attack(p, key, self.startPos), () => orig(self, eu));
                if (self.type == STOracleBehavior.Laser.Type.EXPLODE && self.life == 0 && self.postLife >= 1 && self.postLife <= 5) s.BeamHit(self);
            };
            On.MoreSlugcats.STOracleBehavior.KarmicBomb.Update += (orig, self, eu) =>
            {
                if (!Shells.TryGetValue(self.parent, out StShell s)) { orig(self, eu); return; }
                PlayerHooks.As(p => s.Attack(p, "grid", self.pos), () => orig(self, eu));
            };
            On.Explosion.Update += (orig, self, eu) =>
            {
                StShell s = self.sourceObject is Oracle o ? FpTrialBoss.ShellOf(o) : null;
                if (s == null) { orig(self, eu); return; }
                PlayerHooks.As(p => s.Attack(p, "laser", self.pos), () => orig(self, eu));
            };
        }
    }
}
