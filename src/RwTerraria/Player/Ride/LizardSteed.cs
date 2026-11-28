using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 蜥蜴坐骑：被骑时目的地改成玩家方向的可达格，关掉自主行为，按咬合节奏打骑手的目标。
    internal static class LizardSteed
    {
        private const int HopTicks = 10, MaxCharge = 15, JumpReach = 30, MinJump = 5;
        private const float JumpPower = 40f, Reopen = 0.15f;
        private const int OpenTicks = 7, JawTicks = 36, Recoil = 8;

        private sealed class State
        {
            internal int Hop, Charge, NextBite;
            internal Creature Prey;
            internal LizardJumpModule.JumpFinder Jump;
        }

        private static readonly GameTable<Lizard, State> States = new GameTable<Lizard, State>();

        internal sealed class Steed : Riding.Kind
        {
            internal override bool Is(Creature c) => c is Lizard;
            internal override bool Fights => true;

            internal override float Like(Creature c, Player p)
            {
                LizardAI ai = ((Lizard)c).AI;
                Tracker.CreatureRepresentation rep = ai?.tracker.RepresentationForCreature(p.abstractCreature, false);
                return rep == null ? Riding.CommunityLike(c.abstractCreature, p) : ai.LikeOfPlayer(rep);
            }

            internal override void Seat(Creature c, out Vector2 feet, out Vector2 up, out int facing)
            {
                BodyChunk front = c.bodyChunks[0], mid = c.bodyChunks[1], hind = c.bodyChunks[2];
                Vector2 along = Custom.DirVec(hind.pos, front.pos), back = Vector2.Lerp(front.pos, mid.pos, 0.75f);
                up = Custom.PerpendicularVector(along);
                if (up.y < 0f) up = -up;
                if (c.room.GetTile(back + up * 20f).Solid && !c.room.GetTile(back - up * 20f).Solid) up = -up;
                feet = back - up * mid.rad * 0.3f;
                facing = along.x < 0f ? -1 : 1;
            }
        }

        internal static void Enable()
        {
            On.Lizard.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                if (Followers.Leader(self) != null && other is Creature oc && Projectiles.Targeting.IsFriendly(oc)) return;
                orig(self, other, myChunk, otherChunk);
            };
            On.LizardAI.Update += (orig, self) =>
            {
                orig(self);
                Steer(self);
            };
            // 停顿会冒哈气粒子、拉张嘴
            On.LizardAI.DetermineBehavior += (orig, self) => Ours(self.lizard) ? LizardAI.Behavior.FollowFriend : orig(self);
            On.Lizard.EnterAnimation += (orig, self, anim, force) =>
            {
                bool ownJump = States.TryGetValue(self, out State st) && st.Jump != null && self.jumpModule?.actOnJump == st.Jump;
                if ((Ours(self) || Catching.Busy(self)) && (Hesitating(anim) || anim == Lizard.Animation.ShakePrey && (Ours(self) || self.grasps[0] == null) || anim == Lizard.Animation.PrepareToJump && !ownJump)) return;
                orig(self, anim, force);
            };
            On.Lizard.Bite += (orig, self, chunk) =>
            {
                if (chunk?.owner is Creature friend && !(friend is Player) && Riding.FriendOfAnyPlayer(friend))
                {
                    State bs = States.GetValue(self, _ => new State());
                    if (self.room.game.clock < bs.NextBite) return;
                    Tear(self, friend, chunk, Bosses.BossDirector.IsBody(self) ? Combat.DamageTable.ForCreature(self, "grab") / Combat.CreatureFights.LifePerResist : self.lizardParams.biteDamage * 0.5f);
                    bs.NextBite = self.room.game.clock + Cycle(self);
                    return;
                }
                orig(self, chunk);
            };
            On.LizardGraphics.Update += (orig, self) =>
            {
                orig(self);
                Catching.Aim(self);
                if (Followers.BarredDoor(self.lizard, out IntVector2 door, out _) && Followers.Foe(self.lizard) == null) self.lookPos = self.lizard.room.MiddleOfTile(door);
                if (States.TryGetValue(self.lizard, out State prey) && prey.Prey != null) Catching.Lean(self, prey.Prey.mainBodyChunk.pos);
                if (!States.TryGetValue(self.lizard, out State st) || st.Hop <= 0) return;
                st.Hop--;
                self.legsGrabbing = self.frontLegsGrabbing = self.hindLegsGrabbing = 0;
                self.noGripCounter = HopTicks;
            };
        }

        private static void Steer(LizardAI ai)
        {
            if (Creatures.Moves.MoveBehavior.Busy(ai.lizard)) return;
            if (States.TryGetValue(ai.lizard, out State was)) was.Prey = null;
            if (!Riding.Drive(ai, out Player p, out _, out Vector2 dir))
            {
                if (!Followers.Coming(ai.lizard) && Catching.Steer(ai)) return;
                Creature foe = Followers.Foe(ai.lizard);
                bool near = false;
                if (foe == null && !Followers.Steer(ai, out near)) return;
                ai.behavior = LizardAI.Behavior.FollowFriend;
                ai.runSpeed = near ? 0f : Followers.BarredDoor(ai.lizard, out IntVector2 door, out _) && Custom.DistLess(ai.lizard.mainBodyChunk.pos, ai.lizard.room.MiddleOfTile(door), 500f) ? 0.5f : 1f;
                if (foe == null) return;
                Followers.Go(ai.lizard, Followers.Charge(ai.lizard, foe));
                Attack(ai.lizard, foe);
                return;
            }
            Lizard l = ai.lizard;
            ai.behavior = LizardAI.Behavior.FollowFriend;
            ai.runSpeed = dir != Vector2.zero || Riding.Of(p).Pipe.HasValue ? 1f : 0f;
            Attack(l, Riding.Target(p));
            if (l.jumpModule != null) Charge(l, p, dir);
            else if (TerraInput.Pressed(TerraAction.Jump) && l.LegsGripping > 0)
            {
                Hop(l, new Vector2(dir.x, Mathf.Max(dir.y, 0.6f)).normalized);
                Riding.Jolt(p, 0.25f);
            }
        }

        private static bool Ours(Lizard l)
        {
            Player p = Riding.RiderOf(l);
            if (p == null) return Followers.Foe(l) != null;
            Riding.Ride r = Riding.Of(p);
            return r != null && r.Link == null && Riding.Obeys(r);
        }

        private static bool Hesitating(Lizard.Animation a) => a == Lizard.Animation.HearSound || a == Lizard.Animation.PreySpotted || a == Lizard.Animation.PreyReSpotted
            || a == Lizard.Animation.ThreatSpotted || a == Lizard.Animation.ThreatReSpotted || a == Lizard.Animation.FightingStance || a == Lizard.Animation.PrepareToLounge;

        private static void Charge(Lizard l, Player p, Vector2 dir)
        {
            State st = States.GetValue(l, _ => new State());
            bool held = TerraInput.IsHeld(TerraAction.Jump);
            if (st.Charge < 0)
            {
                if (!held) st.Charge = 0;
                return;
            }
            if (held && st.Charge < MaxCharge)
            {
                st.Charge++;
                return;
            }
            if (st.Charge == 0) return;
            float charge = st.Charge / (float)MaxCharge;
            st.Charge = held ? -1 : 0;
            if (dir == Vector2.zero || l.LegsGripping <= 0) return;
            IntVector2 start = l.abstractCreature.pos.Tile;
            int from = Mathf.RoundToInt(Mathf.Lerp(MinJump, JumpReach, charge)), dist = from;
            PathFinder.PathingCell goal = null;
            for (int i = from; i >= MinJump && goal == null; i--)
            {
                IntVector2 t = start + new IntVector2(Mathf.RoundToInt(dir.x * i), Mathf.RoundToInt(dir.y * i));
                for (int j = 0; j <= 8 && goal == null; j++)
                {
                    IntVector2 c = t + new IntVector2(0, (j + 1) / 2 * (j % 2 == 0 ? 1 : -1));
                    if (!l.room.aimap.TileAccessibleToCreature(c, l.Template)) continue;
                    goal = l.AI.pathFinder.PathingCellAtWorldCoordinate(l.room.GetWorldCoordinate(c));
                    dist = i;
                }
            }
            if (goal == null) return;
            float k = dist / (float)JumpReach;
            var finder = new LizardJumpModule.JumpFinder(l.room, l.jumpModule, start, false);
            finder.bestJump = new LizardJumpModule.JumpFinder.JumpInstruction(l.room.MiddleOfTile(start), dir * Mathf.Sqrt(k) * JumpPower, k * k) { goalCell = goal };
            st.Jump = finder;
            l.jumpModule.InitiateJump(finder, false);
            Riding.Jolt(p, 0.25f);
        }

        private static void Hop(Lizard l, Vector2 aim)
        {
            for (int i = 0; i < l.bodyChunks.Length; i++)
            {
                float w = (l.bodyChunks.Length - i + 1f) / l.bodyChunks.Length;
                l.bodyChunks[i].pos += aim * w * 5f;
                l.bodyChunks[i].vel += aim * w * 12.5f;
            }
            States.GetValue(l, _ => new State()).Hop = HopTicks;
        }

        private static void Attack(Lizard l, Creature target)
        {
            State st = States.GetValue(l, _ => new State());
            if (target != null && l.grasps[0]?.grabbed is Creature held && (held == target || held.dead)) l.ReleaseGrasp(0);
            BodyChunk near = Riding.Near(l, l.mainBodyChunk.pos, target, out float d);
            st.Prey = near == null ? null : target;
            if (near == null) return;
            if (d < l.lizardParams.attemptBiteRadius) Snap(l, st, target, near);
            else if (l.tongue != null && l.tongue.Ready && !l.tongue.Out && d < l.lizardParams.tongueAttackRange
                && d > Mathf.Lerp(l.lizardParams.attemptBiteRadius, l.lizardParams.tongueAttackRange, 0.2f) && Random.value < l.lizardParams.tongueChance)
                l.tongue.LashOut(near.pos);
        }

        private static void Snap(Lizard l, State st, Creature target, BodyChunk near)
        {
            if (l.grasps[0] != null) return;
            float md = Vector2.Distance(Catching.Mouth(l), near.pos) - near.rad;
            // 下一口还早就先合着嘴：张满的嘴不会悬着等
            bool ready = l.room.game.clock + OpenTicks >= st.NextBite && target.newToRoomInvinsibility <= OpenTicks;
            l.JawOpen = Mathf.MoveTowards(l.JawOpen, ready ? Mathf.InverseLerp(Catching.JawFrom, Catching.Bite, md) : 0f, Reopen);
            BodyChunk ch = Creatures.LizardBody.InSnout(l, target);
            if (l.JawOpen < 0.9f || l.room.game.clock < st.NextBite || target.newToRoomInvinsibility > 0 || ch == null) return;
            Tear(l, target, ch, l.lizardParams.biteDamage * 0.5f);
            st.NextBite = l.room.game.clock + Cycle(l);
        }

        private static int Cycle(Lizard l) => JawTicks + l.lizardParams.biteDelay + Recoil;

        private static void Tear(Lizard l, Creature t, BodyChunk chunk, float damage)
        {
            Vector2 dir = Custom.DirVec(l.mainBodyChunk.pos, chunk.pos);
            t.Violence(l.mainBodyChunk, dir * 11f, chunk, null, Creature.DamageType.Bite, damage, 30f);
            l.room.PlaySound(t is Player ? SoundID.Lizard_Jaws_Grab_Player : SoundID.Lizard_Jaws_Grab_NPC, l.mainBodyChunk);
            l.JawOpen = l.lastJawOpen = 0f;
            l.mainBodyChunk.vel += dir * 8f;
            l.bodyChunks[1].vel -= dir * 6f;
            l.bodyChunks[2].vel -= dir * 6f;
            l.stun = Mathf.Max(l.stun, Recoil);
        }
    }
}
