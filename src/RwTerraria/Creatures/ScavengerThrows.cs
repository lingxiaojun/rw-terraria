using RWCustom;
using RwTerraria.Creatures.Moves;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 拾荒者扔矛前检查路线上有没有自己人：雨世界只看主体块此刻的位置，同伴和玩家一挪动就常被误伤。
    internal static class ScavengerThrows
    {
        private const float Beyond = 200f, Widen = 15f;
        private const int Predict = 20, Step = 5;

        internal static int Held;

        internal static void Enable()
        {
            On.ScavengerAI.IsThrowPathClearFromFriends += (orig, self, throwPos, margin) => orig(self, throwPos, margin) && Clear(self, throwPos, margin);
            On.ScavengerAI.Update += (orig, self) =>
            {
                orig(self);
                OpenWay(self);
            };
        }

        private static bool Clear(ScavengerAI ai, Vector2 throwPos, float margin)
        {
            Scavenger s = ai.scavenger;
            if (s.room == null || ai.tracker == null) return true;
            Vector2 from = s.mainBodyChunk.pos, dir = throwPos - from;
            if (dir.sqrMagnitude < 1f) return true;
            float reach = dir.magnitude + Beyond, half = 50f + margin + Widen;
            dir.Normalize();
            for (int i = 0; i < ai.tracker.CreaturesCount; i++)
            {
                Tracker.CreatureRepresentation rep = ai.tracker.GetRep(i);
                Creature c = rep.representedCreature.realizedCreature;
                if (c == null || c == s || c.room != s.room || rep.dynamicRelationship == null || !ai.DontWantToThrowAt(rep)) continue;
                foreach (BodyChunk ch in c.bodyChunks)
                    for (int t = 0; t <= Predict; t += Step)
                    {
                        Vector2 p = ch.pos + ch.vel * t - from;
                        float along = Vector2.Dot(p, dir);
                        if (along < -ch.rad || along > reach + ch.rad || Mathf.Abs(p.x * dir.y - p.y * dir.x) >= half + ch.rad) continue;
                        Held++;
                        return false;
                    }
            }
            return true;
        }

        // 开路：目标被玩家方块挡死一段时间后，朝路线的缺口格蓄力投掷。
        private sealed class Waiting
        {
            internal int Ticks, Aiming, MissVersion = -1;
            internal IntVector2 MissGoal, MissAt;
            internal BreachPlanner.Plan Plan;
        }

        private static readonly GameTable<Scavenger, Waiting> Waits = new GameTable<Scavenger, Waiting>();
        private const int BlockedTicks = 80, Replan = 40, Charge = 20, SpearStandOff = 3;
        private const float ThrowSpan = 120f;
        private const float SpearBlast = 110f, BombBlast = 250f;

        private static void OpenWay(ScavengerAI ai)
        {
            Scavenger s = ai.scavenger;
            FineGrid g = FineGrid.For(s.room);
            if (g == null || g.Placed.Count == 0 || !s.Consious || s.inShortcut || s.safariControlled) return;
            Waiting w = Waits.GetOrCreateValue(s);
            Player p = PlacedBreak.HostileTarget(s);
            PathFinder pf = ai.pathFinder;
            if (p == null || !pf.DoneMappingAccessibility || !AimapSync.Settled(s.room) || !PlacedBreak.Unreachable(pf, p.abstractCreature.pos))
            {
                w.Ticks = 0;
                w.Plan = null;
                return;
            }
            if (++w.Ticks < BlockedTicks) return;
            IntVector2 goal = p.abstractCreature.pos.Tile, at = s.abstractCreature.pos.Tile;
            int version = AimapSync.Version(s.room);
            if (w.Ticks % Replan == 0 || w.Plan == null && (w.MissVersion != version || w.MissGoal != goal || w.MissAt != at))
            {
                w.Plan = BreachPlanner.Find(s, pf, goal, 1f, true, 1);
                if (w.Plan == null) { w.MissVersion = version; w.MissGoal = goal; w.MissAt = at; }
            }
            if (w.Plan == null) return;
            IntVector2 breach = w.Plan.Breach;
            int tool = Tool(s, g, breach, out float standOff);
            if (tool < 0) return;
            IntVector2 stand = StandFor(s.room, pf, w.Plan.Stand, breach, standOff);
            s.abstractCreature.abstractAI.SetDestination(s.room.GetWorldCoordinate(stand));
            Vector2 aim = s.room.MiddleOfTile(breach);
            if (Mathf.Abs(at.y - breach.y) <= 1 && ClearRow(s.room, at, breach) && Mathf.Abs(at.x - breach.x) * 20f >= standOff && Mathf.Abs(at.x - breach.x) * 20f <= standOff + ThrowSpan && SafeBlast(s, aim, tool, standOff)) ThrowAt(ai, w, tool, aim);
        }

        private static int Tool(Scavenger s, FineGrid g, IntVector2 t, out float standOff)
        {
            standOff = SpearStandOff * 20f;
            int spear = Holding(s, o => o is Spear && !(o is ExplosiveSpear));
            if (spear >= 0 && PlacedSmash.Can(g, t.x, t.y, SmashPower.Spear)) return spear;
            if (!PlacedSmash.Can(g, t.x, t.y, SmashPower.Blast)) return -1;
            standOff = SpearBlast;
            int fire = Holding(s, o => o is ExplosiveSpear);
            if (fire >= 0) return fire;
            standOff = BombBlast;
            return Holding(s, o => o is ScavengerBomb);
        }

        private static int Holding(Scavenger s, System.Predicate<PhysicalObject> what)
        {
            for (int i = 0; i < s.grasps.Length; i++)
                if (s.grasps[i] != null && what(s.grasps[i].grabbed)) return i;
            return -1;
        }

        private static IntVector2 StandFor(Room room, PathFinder pf, IntVector2 near, IntVector2 breach, float standOff)
        {
            if (near.y != breach.y) return near;
            int dir = near.x >= breach.x ? 1 : -1;
            var best = near;
            for (int k = 1; k * 20f <= standOff + 40f; k++)
            {
                var t = new IntVector2(breach.x + dir * k, breach.y);
                if (room.GetTile(t).Solid) break;
                if (room.aimap.TileAccessibleToCreature(t.x, t.y, StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Scavenger)) && pf.CoordinateReachableAndGetbackable(room.GetWorldCoordinate(t))) best = t;
            }
            return best;
        }

        private static bool ClearRow(Room room, IntVector2 at, IntVector2 breach)
        {
            int dir = breach.x > at.x ? 1 : -1;
            for (int x = at.x + dir; x != breach.x; x += dir)
                if (room.GetTile(x, breach.y).Solid) return false;
            return at.x != breach.x;
        }

        private static bool SafeBlast(Scavenger s, Vector2 at, int tool, float rad)
        {
            if (s.grasps[tool].grabbed is Spear && !(s.grasps[tool].grabbed is ExplosiveSpear)) return true;
            foreach (AbstractCreature c in s.room.abstractRoom.creatures)
                if (c.realizedCreature is Scavenger o && o != s && !o.dead && Vector2.Distance(o.mainBodyChunk.pos, at) <= rad) return false;
            return true;
        }

        private static void ThrowAt(ScavengerAI ai, Waiting w, int tool, Vector2 aim)
        {
            Scavenger s = ai.scavenger;
            if (s.animation != null && s.animation.id == Scavenger.ScavengerAnimation.ID.Throw) return;
            if (tool > 0) s.SwitchGrasps(0, tool);
            ai.arrangeInventoryCounter = Mathf.Max(ai.arrangeInventoryCounter, Charge);
            if (s.animation is Scavenger.ThrowChargeAnimation charge)
            {
                charge.aimTarget = aim;
                charge.discontinue = 0;
            }
            else s.animation = new Scavenger.ThrowChargeAnimation(s, null) { aimTarget = aim };
            if (++w.Aiming < Charge || !ai.IsThrowPathClearFromFriends(aim, 0f)) return;
            w.Aiming = 0;
            s.Throw((aim - s.mainBodyChunk.pos).normalized);
        }
    }
}
