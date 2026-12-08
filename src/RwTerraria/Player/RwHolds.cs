using System;
using MonoMod.RuntimeDetour;
using RwTerraria.Combat;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>雨世界对玩家的控制效果（拖拽、眩晕、拴住）在泰拉身体上的落点。</summary>
    internal sealed class PlayerHold
    {
        private static readonly GameTable<Player, PlayerHold> Table = new GameTable<Player, PlayerHold>();

        internal static PlayerHold For(Player p) => Table.GetValue(p, x => new PlayerHold());

        private Vector2 _dpos, _dvel;
        private bool _pushed;
        private int _stun, _tether, _held;

        internal bool Stunned => _stun > 0;

        /// <summary>被雨世界的东西抓着或拉着：钩爪、坐骑、绳索失效，不能靠装备挣脱。</summary>
        internal static bool Grabbed(Player p) => For(p)._held > 0 || p.grabbedBy.Exists(g => RwHolds.KeepsGrasp(g.grabber));

        /// <summary>本 tick 被拉着；不再续上的下一 tick 即解除。返回是否刚开始被拉。</summary>
        internal bool Hold()
        {
            bool began = _held == 0;
            _held = 2;
            return began;
        }

        /// <summary>拴住的锚点（雨世界 px）与绳长（px）。</summary>
        internal Vector2 TetherAnchor;
        internal float TetherLength;

        internal bool Tethered => _tether > 0;

        internal void Tether(Vector2 anchor, float length)
        {
            TetherAnchor = anchor;
            TetherLength = length;
            _tether = 2;
        }

        internal void Untether() => _tether = 0;

        internal void Stun(int ticks) => _stun = Math.Max(_stun, ticks);

        /// <summary>雨世界 px 与 px/tick（y 向上），本 tick 累加。</summary>
        internal void Push(Vector2 dpos, Vector2 dvel)
        {
            _dpos += dpos;
            _dvel += dvel;
            _pushed = true;
        }

        internal bool Take(out Vector2 dpos, out Vector2 dvel)
        {
            dpos = _dpos;
            dvel = _dvel;
            bool r = _pushed;
            _dpos = _dvel = Vector2.zero;
            _pushed = false;
            return r;
        }

        internal void Clear()
        {
            Take(out _, out _);
            _stun = _tether = _held = 0;
        }

        internal void Tick()
        {
            if (_stun > 0) _stun--;
            if (_tether > 0) _tether--;
            if (_held > 0) _held--;
        }
    }

    // 雨世界拉住、定住玩家的抓取：对玩家 chunk 的改动转给泰拉身体，释放条件沿用雨世界。
    internal static class RwHolds
    {
        internal static void Enable()
        {
            On.LizardTongue.Update += (orig, self) =>
                Drive(self.lizard.room, (orig, self), (s, p) => s.self.attached?.owner == p, s => s.orig(s.self));
            On.DaddyTentacle.Update += (orig, self) =>
                Drive(self.room, (orig, self), (s, p) => s.self.grabChunk?.owner == p, s => s.orig(s.self));
            On.DaddyCorruption.Bulb.Update += (orig, self) =>
                Drive(self.owner.room, (orig, self), (s, p) => s.self.eatChunk?.owner == p, s => s.orig(s.self));
            On.DaddyCorruption.LittleLeg.Update += (orig, self, eu) =>
                Drive(self.room, (orig, self, eu), (s, p) => s.self.grabChunk?.owner == p, s => s.orig(s.self, s.eu));
            // 蜂：刺出时的 Violence 不算伤害；没钉上墙的蜂在雨世界不会脱落，寿命到了要手动掉
            On.SporePlant.AttachedBee.Update += (orig, self, eu) =>
            {
                PlayerHooks.Harmless(() => Drive(self.room, (orig, self, eu), (s, p) => s.self.attachedChunk?.owner == p, s => s.orig(s.self, s.eu), grab: false));
                if (self.life <= 0f && self.attachedChunk?.owner is Player p && TerraBody.Of(p) != null) self.BreakStinger();
            };
            On.SporePlant.AttachedBee.ctor += (orig, self, room, abstr, chunk, beePos, beeDir, life, lifeTime, boosting) =>
                PlayerHooks.Harmless(() => Drive(room, chunk, (c, p) => c?.owner == p, c => orig(self, room, abstr, c, beePos, beeDir, life, lifeTime, boosting), grab: false));
            On.Leech.Attached += (orig, self) =>
                Drive(self.room, (orig, self), (s, p) => s.self.grasps[0]?.grabbed == p, s => s.orig(s.self));
            On.WormGrass.WormGrassPatch.Update += (orig, self) =>
                Drive(self.wormGrass.room, (orig, self), (s, p) => WormHeld(s.self, p), s => s.orig(s.self));
            On.TentaclePlant.Update += (orig, self, eu) => Plant(self, (orig, self, eu), s => s.orig(s.self, s.eu));
            On.MoreSlugcats.Inspector.Update += (orig, self, eu) => Inspector(self, (orig, self, eu), s => s.orig(s.self, s.eu));
            On.PoleMimic.Update += (orig, self, eu) => Plant(self, (orig, self, eu), s => s.orig(s.self, s.eu));
            On.TubeWorm.Update += (orig, self, eu) =>
                Drive(self.room, (orig, self, eu), (s, p) => s.self.grabbedBy.Exists(g => g.grabber == p) && s.self.tongues[0].Attached, s => s.orig(s.self, s.eu), grab: false);
            _wiggleHook = new Hook(typeof(Player).GetProperty("GraspWiggle").GetGetMethod(), (Func<Func<Player, float>, Player, float>)GraspWiggle);
            GameplayHooks.Track(_wiggleHook);
        }

        /// <summary>Boss 的拴绳除外：拴着不能瞬移。</summary>
        internal static void BreakFree(Player p)
        {
            for (int i = p.grabbedBy.Count - 1; i >= 0; i--) p.grabbedBy[i].Release();
            if (p.room == null) { PlayerHold.For(p).Clear(); return; }
            foreach (UpdatableAndDeletable u in p.room.updateList)
            {
                if (u is Lizard l && l.tongue?.attached?.owner == p) l.tongue.Retract();
                else if (u is DaddyLongLegs d)
                {
                    foreach (DaddyTentacle t in d.tentacles)
                        if (t.grabChunk?.owner == p) t.SwitchTask(DaddyTentacle.Task.Locomotion);
                }
                else if (u is DaddyCorruption.LittleLeg leg && leg.grabChunk?.owner == p) leg.grabChunk = null;
                else if (u is SporePlant.AttachedBee b && b.attachedChunk?.owner == p) b.BreakStinger();
                else if (u is WormGrass wg)
                    foreach (WormGrass.WormGrassPatch pt in wg.patches) pt.trackedCreatures.RemoveAll(c => c.creature == p);
                else if (u is DartMaggot dm && dm.stuckInChunk?.owner == p) dm.Unstuck();
                else if (u is MoreSlugcats.Inspector ins && Grips.TryGetValue(ins, out Grip g))
                    for (int i = 0; i < ins.headGrabChunk.Length; i++)
                    {
                        if (ins.headGrabChunk[i]?.owner != p) continue;
                        Let(ins, i);
                        g.Who[i] = null; g.Ticks[i] = 0; g.Cooldown = RegrabTicks;
                    }
            }
            PlayerHold.For(p).Clear();
        }

        private static bool WormHeld(WormGrass.WormGrassPatch patch, Player p)
        {
            foreach (WormGrass.WormGrassPatch.CreatureAndPull c in patch.trackedCreatures)
                if (c.creature == p && (c.pull > 0f || c.bury > 0f)) return true;
            return false;
        }

        internal static bool KeepsGrasp(Creature grabber) => (grabber is TentaclePlant || grabber is PoleMimic || grabber is Spider || grabber is Centipede || grabber is Leech) && !grabber.dead && grabber.Consious;

        private static void Plant<T>(Creature self, T state, Action<T> orig)
        {
            Player held = self.grasps[0]?.grabbed as Player;
            bool entering = self.enteringShortCut.HasValue;
            // 巨藻打到虚弱就松手：雨世界还要玩家挣扎，泰拉身体不挣扎
            if (held != null && self is TentaclePlant && !self.dead && TerraBody.Of(held) != null && self.State is HealthState hs
                && Mathf.InverseLerp(0.3f, 0.65f, hs.health) < 1f - self.abstractCreature.personality.aggression)
            {
                self.Stun(70);
                self.ReleaseGrasp(0);
                held = null;
            }
            Drive(self.room, (self, state, orig), (s, p) => s.self.grasps[0]?.grabbed == p, s => s.orig(s.state));
            if (held == null || self.grasps[0]?.grabbed != held || entering || !self.enteringShortCut.HasValue) return;
            self.ReleaseGrasp(0);
            PlayerHooks.Devour(held, Creatures.Monsters.Of(self));
        }

        private sealed class Grip
        {
            internal Player[] Who;
            internal int[] Ticks;
            internal int Cooldown;
        }

        private static readonly GameTable<MoreSlugcats.Inspector, Grip> Grips = new GameTable<MoreSlugcats.Inspector, Grip>();
        private const int GripTicks = 40, FlingStun = 12, RegrabTicks = 80;
        private const float FlingSpeed = 14f;

        // 监察者触手头叼住玩家不经 Creature.Grasp，在这里转给泰拉身体并限时甩出
        private static void Inspector<T>(MoreSlugcats.Inspector self, T state, Action<T> orig)
        {
            Grip g = Grips.GetValue(self, x => new Grip { Who = new Player[x.headGrabChunk.Length], Ticks = new int[x.headGrabChunk.Length] });
            Drive(self.room, (self, state, orig), (s, p) => Array.Exists(s.self.headGrabChunk, c => c?.owner == p), s => s.orig(s.state));
            if (g.Cooldown > 0) g.Cooldown--;
            for (int i = 0; i < self.headGrabChunk.Length; i++)
            {
                Player p = self.headGrabChunk[i]?.owner as Player;
                if (p != null && (p.isNPC || PlayerHealth.For(p).Dead || EchoPowers.Lingering(p))) p = null;
                if (p != null && g.Ticks[i] == 0 && g.Cooldown > 0) { Let(self, i); p = null; }
                if (p == null)
                {
                    if (g.Who[i] != null && g.Ticks[i] > 0) Fling(self, g, g.Who[i]);
                    g.Who[i] = null; g.Ticks[i] = 0;
                    continue;
                }
                if (g.Ticks[i]++ == 0)
                {
                    g.Who[i] = p;
                    Projectiles.Grapples.ReleaseAll(p);
                    Creatures.CreatureBehaviors.For(self).OnGrab(self, p)?.Graded(self, 0f).Apply(p);
                }
                PlayerHold.For(p).Stun(2);
                if (g.Ticks[i] < GripTicks) continue;
                Let(self, i);
                Fling(self, g, p);
                g.Who[i] = null; g.Ticks[i] = 0;
            }
        }

        private static void Let(MoreSlugcats.Inspector self, int head)
        {
            self.headGrabChunk[head] = null;
            self.heads[head].floatGrabDest = self.AI.HeadGoal(head);
        }

        private static void Fling(MoreSlugcats.Inspector self, Grip g, Player p)
        {
            Vector2 away = p.mainBodyChunk.pos - self.mainBodyChunk.pos;
            Vector2 dir = away.sqrMagnitude > 1f ? away.normalized : Vector2.up;
            dir = new Vector2(dir.x, Mathf.Max(dir.y, 0.4f)).normalized;
            PlayerHold.For(p).Push(Vector2.zero, dir * FlingSpeed);
            PlayerHold.For(p).Stun(FlingStun);
            g.Cooldown = RegrabTicks;
        }

        private static Hook _wiggleHook;

        private static float GraspWiggle(Func<Player, float> orig, Player self)
        {
            return TerraBody.Of(self) == null || !TerraPlayerState.For(self).DrivenByTerraMovement ? orig(self) : 0f;
        }

        /// <summary>orig 对玩家 chunk 的改动记入 PlayerHold（push 为假时丢弃）并复原 chunk；grab 为假的不算被抓。
        /// 每个被钩对象每 tick 都走这里，所以调用方把要用的东西放进 state 传给不捕获变量的 lambda，免得每次新建闭包和委托。</summary>
        private static unsafe void Drive<T>(Room room, T state, Func<T, Player, bool> holds, Action<T> orig, bool push = true, bool grab = true)
        {
            Player p = Driven(room);
            if (p == null)
            {
                orig(state);
                return;
            }
            bool before = holds(state, p);
            BodyChunk[] ch = p.bodyChunks;
            Vector2* pos = stackalloc Vector2[ch.Length], vel = stackalloc Vector2[ch.Length];
            for (int i = 0; i < ch.Length; i++)
            {
                pos[i] = ch[i].pos;
                vel[i] = ch[i].vel;
            }
            orig(state);
            if (!before && !holds(state, p)) return;
            if (EchoPowers.Lingering(p)) push = grab = false;
            if (grab) PlayerHold.For(p).Hold();
            Vector2 dp = Vector2.zero, dv = Vector2.zero;
            float mass = 0f;
            for (int i = 0; i < ch.Length; i++)
            {
                dp += (ch[i].pos - pos[i]) * ch[i].mass;
                dv += (ch[i].vel - vel[i]) * ch[i].mass;
                mass += ch[i].mass;
                ch[i].pos = pos[i];
                ch[i].vel = vel[i];
            }
            if (push && mass > 0f && (dp != Vector2.zero || dv != Vector2.zero)) PlayerHold.For(p).Push(dp / mass, dv / mass);
        }

        private static Player Driven(Room room)
        {
            if (room == null) return null;
            foreach (AbstractCreature ac in room.game.Players)
                if (ac.realizedCreature is Player p && p.room == room && TerraBody.Of(p) != null && TerraPlayerState.For(p).DrivenByTerraMovement
                    && !PlayerHealth.For(p).Dead) return p;
            return null;
        }
    }
}
