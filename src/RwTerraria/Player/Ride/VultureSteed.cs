using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 秃鹫坐骑（含王秃鹫，钢鹫不算）：可上下飞，不进管，够得着就啄目标。
    internal static class VultureSteed
    {
        private const float SnapReach = 130f, LandRange = 250f, SwoopSpeed = 14f;
        // 走地时躯干离地的格数：目的地放在地面那格会把身子和头压进地里
        private const int Stand = 3;
        private const int Hover = 8;
        private const float HeadGap = 50f, RoofGap = 60f;
        private const int NoSwitch = 40, Recharge = 40, SnapTicks = 49, Lag = 60, GroundScan = 40, Aside = 4;
        private const float Ignore = 0.3f;

        private sealed class State
        {
            internal int Switched = -NoSwitch, Steady, Delay, NextPeck;
            internal bool Air, Want, Pending, Ridden;
        }

        private static readonly GameTable<Vulture, State> States = new GameTable<Vulture, State>();

        internal sealed class Steed : Riding.Kind
        {
            internal override bool Is(Creature c) => c is Vulture v && VultureSocial.Member(v);
            internal override float Like(Creature c, Player p) => VultureSocial.Like((Vulture)c, p);
            internal override bool Pipes => false;
            internal override bool Fights => true;

            internal override void Seat(Creature c, out Vector2 feet, out Vector2 up, out int facing)
            {
                Vector2 center = Vector2.zero;
                for (int i = 0; i < 4; i++) center += c.bodyChunks[i].pos / 4f;
                up = Vector2.up;
                feet = center + up * c.bodyChunks[0].rad * 0.1f;
                facing = c.bodyChunks[4].pos.x < center.x ? -1 : 1;
            }
        }

        internal static void Enable()
        {
            On.Vulture.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Rest(self);
                Roof(self);
                SkyFlight.Update(self);
            };
            // 骑着时不看背上的骑手，免得一直仰头
            On.VultureAI.CreatureInterestBonus += (orig, self, crit, score) =>
                Riding.RiderOf(self.vulture) is Player p && crit.representedCreature == p.abstractCreature ? 0f : orig(self, crit, score);
            // 只啄骑手或分到的目标：雨世界自己的捕猎啄中就叼住不放
            On.Vulture.Snap += (orig, self, at) =>
            {
                Player p = Riding.RiderOf(self);
                if (p != null ? at?.owner != Riding.Target(p) : Followers.Leader(self) != null && at?.owner is Creature c && !c.dead && c != Followers.Foe(self)) return;
                orig(self, at);
            };
            // 雨世界啄的途中头碰到谁叼谁：玩家和玩家的友方不叼不咬
            On.Vulture.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                if (Followers.Leader(self) != null && other is Creature oc && Projectiles.Targeting.IsFriendly(oc)) return;
                orig(self, other, myChunk, otherChunk);
            };
            On.VultureAI.Update += (orig, self) =>
            {
                orig(self);
                if (Creatures.Moves.MoveBehavior.Busy(self.vulture)) return;
                if (Riding.Drive(self, out Player p, out Riding.Ride r, out Vector2 dir))
                {
                    Creature target = Riding.Target(p);
                    // 只啄不叼：叼着就不能再啄
                    if (self.vulture.grasps[0]?.grabbed is Creature held && (held == target || held.dead)) self.vulture.ReleaseGrasp(0);
                    Peck(self.vulture, target);
                    if (SkyFlight.Active(self.vulture)) return;
                    Ride(self.vulture, p, r, dir);
                    SkyFlight.Check(self.vulture, p);
                    return;
                }
                if (States.TryGetValue(self.vulture, out State was)) was.Ridden = false;
                if (Riding.RiderOf(self.vulture) != null || !Followers.Coming(self.vulture) && (Carrying(self.vulture) || Catching.Steer(self))) return;
                Follow(self);
            };
        }

        private static bool Carrying(Vulture v)
        {
            if (!(v.grasps[0]?.grabbed is Creature food) || !food.dead || Followers.Foe(v) != null || v.Template.CreatureRelationship(food.Template).type != CreatureTemplate.Relationship.Type.Eats) return false;
            return true;
        }

        private static void Follow(VultureAI ai)
        {
            Vulture v = ai.vulture;
            Creature foe = Followers.Foe(v);
            if (foe != null)
            {
                if (v.grasps[0]?.grabbed is Creature held && (held == foe || held.dead)) v.ReleaseGrasp(0);
                Lift(v, true);
                Followers.Go(v, Followers.Charge(v, foe));
                Peck(v, foe);
                return;
            }
            int? alt = Followers.AnchorAltitude(v);
            bool aloft = !(alt <= Hover);
            if (!Followers.Steer(ai, out _, aloft ? 6 : Stand - (alt.Value - 1))) return;
            Lift(v, aloft);
            Vector2 dest = v.room.MiddleOfTile(ai.pathFinder.GetDestination);
            if (v.AirBorne && (Followers.Coming(v) || !RWCustom.Custom.DistLess(v.mainBodyChunk.pos, dest, LandRange))) Swoop(v, dest);
        }

        private static void Ride(Vulture v, Player p, Riding.Ride r, Vector2 dir)
        {
            State st = States.GetValue(v, _ => new State());
            if (!st.Ridden) { st.Ridden = true; st.Want = v.AirBorne; st.Pending = false; }
            if (TerraInput.Pressed(TerraAction.Jump))
            {
                if (Random.value >= Ignore * (1f - r.Steady) && !st.Pending)
                {
                    st.Pending = true;
                    st.Delay = Mathf.RoundToInt(Random.Range(0.5f, 1.5f) * Lag * (1f - r.Steady));
                }
            }
            if (st.Pending && --st.Delay <= 0)
            {
                st.Pending = false;
                st.Want = !v.AirBorne;
                if (st.Want && !v.AirBorne)
                {
                    v.TakeOff();
                    st.Switched = v.room.game.clock;
                    Riding.Jolt(p, 0.25f);
                }
            }
            WorldCoordinate? ground = st.Want || !v.AirBorne ? null : Ground(v, dir);
            if (ground.HasValue) Followers.Go(v, ground.Value);
            Lift(v, st.Want || v.AirBorne && !ground.HasValue);
        }

        private static WorldCoordinate? Ground(Vulture v, Vector2 dir)
        {
            RWCustom.IntVector2 at = v.room.GetTilePosition(v.mainBodyChunk.pos) + new RWCustom.IntVector2(Mathf.RoundToInt(dir.x * Aside), 0);
            for (int y = at.y; y > at.y - GroundScan && y > 0; y--)
                if (v.room.GetTile(at.x, y - 1).Solid && !v.room.GetTile(at.x, y).Solid)
                    return Followers.Reachable(v, new RWCustom.IntVector2(at.x, y - 1 + Stand));
            return null;
        }

        // 起落全由这里定：雨世界悬停时不判断，赶路时又常半路落到高处爬；目的地不在上方时只张翅不喷，免得越喷越高。
        internal static void Lift(Vulture v, bool up)
        {
            v.dontSwitchModesCounter = Mathf.Max(v.dontSwitchModesCounter, 2);
            up = up || !RWCustom.Custom.DistLess(v.mainBodyChunk.pos, v.room.MiddleOfTile(v.AI.pathFinder.GetDestination), LandRange);
            State st = States.GetValue(v, _ => new State());
            st.Steady = st.Air == v.AirBorne ? st.Steady + 1 : 0;
            st.Air = v.AirBorne;
            int now = v.room.game.clock;
            if (now - st.Switched < NoSwitch || up == v.AirBorne) return;
            if (up && v.room.MiddleOfTile(v.AI.pathFinder.GetDestination).y > v.mainBodyChunk.pos.y) v.TakeOff();
            else if (up) foreach (VultureTentacle t in v.tentacles) t.SwitchMode(VultureTentacle.Mode.Fly);
            else
            {
                foreach (VultureTentacle t in v.tentacles) t.SwitchMode(VultureTentacle.Mode.Climb);
                v.AirBrake(30);
            }
            st.Switched = now;
        }

        // 骑着时不越过房顶下方几格（画面外看不见人）
        private static void Roof(Vulture v)
        {
            if (v.room == null || Riding.RiderOf(v) == null || SkyFlight.Active(v)) return;
            float over = v.mainBodyChunk.pos.y - (v.room.PixelHeight - RoofGap);
            if (over <= 0f) return;
            foreach (BodyChunk c in v.bodyChunks) c.vel.y = Mathf.Min(c.vel.y, -over / 10f);
        }

        // 跟随的秃鹫走地时头朝玩家、离玩家留一段：不然头伸到脚边的玩家跟前，像晕死在地上
        private static void Rest(Vulture v)
        {
            Player p = Followers.Leader(v) ?? Followers.Caller(v);
            if (p == null || Riding.RiderOf(v) != null || v.room == null || !v.Consious || v.AirBorne || v.snapFrames > 0 || v.grasps[0] != null
                || Catching.Busy(v) || Followers.Foe(v) != null) return;
            Vector2 body = v.mainBodyChunk.pos + new Vector2(0f, 20f), to = p.firstChunk.pos - body;
            Vector2 rest = body + Vector2.ClampMagnitude(to, Mathf.Clamp(to.magnitude - HeadGap, 0f, 60f));
            v.bodyChunks[4].vel += Vector2.ClampMagnitude(rest - v.bodyChunks[4].pos, 60f) / 6f;
        }

        // 被叫或离站位远时雨世界飞行寻路绕得远：直接把躯干往落点拉
        private static void Swoop(Vulture v, Vector2 to)
        {
            Vector2 pull = Vector2.ClampMagnitude((to - v.mainBodyChunk.pos) / 30f, 1.6f);
            for (int i = 0; i < 4; i++)
            {
                v.bodyChunks[i].vel += pull;
                v.bodyChunks[i].vel = Vector2.ClampMagnitude(v.bodyChunks[i].vel, SwoopSpeed);
            }
        }

        private static void Peck(Vulture v, Creature target)
        {
            BodyChunk head = v.bodyChunks[4], near = Riding.Near(v, head.pos, target, out float d);
            if (near == null) return;
            // 啄蜥蜴不啄头：头正面有盾，只吃一成伤害
            if (target is Lizard && near.index == 0)
            {
                near = target.bodyChunks[1];
                d = Vector2.Distance(head.pos, near.pos) - near.rad;
            }
            State st = States.GetValue(v, _ => new State());
            int now = v.room.game.clock;
            if (v.Snapping)
            {
                head.vel += RWCustom.Custom.DirVec(head.pos, near.pos) * 3f;
                if (d < head.rad + 12f)
                {
                    target.Violence(head, RWCustom.Custom.DirVec(head.pos, near.pos) * 4f, near, null, Creature.DamageType.Bite, 1.1f, 30f);
                    v.room.PlaySound(SoundID.Vulture_Grab_NPC, head);
                    v.snapFrames = 0;
                    st.NextPeck = now + Recharge;
                }
                return;
            }
            if (v.snapFrames > 21) { v.snapAt = near; return; }
            if (d >= SnapReach || v.snapFrames != 0 || v.grasps[0] != null || now < st.NextPeck) return;
            v.Snap(near);
            st.NextPeck = now + SnapTicks + Recharge;
        }
    }
}
