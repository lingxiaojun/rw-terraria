using System;
using System.Runtime.CompilerServices;
using MonoMod.RuntimeDetour;
using RwTerraria.Combat;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 雨世界对玩家的控制效果（拖拽、眩晕、拴住）在泰拉身体上的落点；拴住由拴的一方每 tick 续上。
    /// </summary>
    internal sealed class PlayerHold
    {
        private static readonly ConditionalWeakTable<Player, PlayerHold> Table = new ConditionalWeakTable<Player, PlayerHold>();

        internal static PlayerHold For(Player p) => Table.GetValue(p, x => new PlayerHold());

        private Vector2 _dpos, _dvel;
        private bool _pushed;
        private int _stun, _tether;

        internal bool Stunned => _stun > 0;

        /// <summary>拴住的锚点（雨世界 px）与绳长（px）。</summary>
        internal Vector2 TetherAnchor;
        internal float TetherLength;

        internal bool Tethered => _tether > 0;

        /// <summary>本 tick 拴住；不再续上的下一 tick 即解除。</summary>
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
            _stun = _tether = 0;
        }

        internal void Tick()
        {
            if (_stun > 0) _stun--;
            if (_tether > 0) _tether--;
        }
    }

    // 雨世界拉住 / 定住玩家的几处抓取：这些逻辑对玩家 chunk 的改动转给泰拉身体，不眩晕、不能挣扎，其余释放条件沿用雨世界的。
    internal static class RwHolds
    {
        internal static void Enable()
        {
            On.LizardTongue.Update += (orig, self) =>
                Drive(self.lizard.room, p => self.attached?.owner == p, () => orig(self));
            On.DaddyTentacle.Update += (orig, self) =>
                Drive(self.room, p => self.grabChunk?.owner == p, () => orig(self));
            On.DaddyCorruption.Bulb.Update += (orig, self) =>
                Drive(self.owner.room, p => self.eatChunk?.owner == p, () => orig(self));
            On.DaddyCorruption.LittleLeg.Update += (orig, self, eu) =>
                Drive(self.room, p => self.grabChunk?.owner == p, () => orig(self, eu), !(self is Bosses.SsRot.ThrustLeg));
            // 蜂：附着与刺出时的 Violence(0.002) 不算伤害（雨世界侧短眩晕照常钳制，泰拉身体不眩晕）；刺钉到墙上后绳长收短，拉向钉点
            On.SporePlant.AttachedBee.Update += (orig, self, eu) =>
                PlayerHooks.Harmless(() => Drive(self.room, p => self.attachedChunk?.owner == p, () => orig(self, eu)));
            On.SporePlant.AttachedBee.ctor += (orig, self, room, abstr, chunk, beePos, beeDir, life, lifeTime, boosting) =>
                PlayerHooks.Harmless(() => Drive(room, p => chunk?.owner == p, () => orig(self, room, abstr, chunk, beePos, beeDir, life, lifeTime, boosting)));
            On.Leech.Attached += (orig, self) =>
                Drive(self.room, p => self.grasps[0]?.grabbed == p, () => orig(self));
            On.TentaclePlant.Update += (orig, self, eu) => Plant(self, () => orig(self, eu));
            On.PoleMimic.Update += (orig, self, eu) => Plant(self, () => orig(self, eu));
            On.TubeWorm.Update += (orig, self, eu) =>
                Drive(self.room, p => self.grabbedBy.Exists(g => g.grabber == p) && self.tongues[0].Attached, () => orig(self, eu));
            _wiggleHook = new Hook(typeof(Player).GetProperty("GraspWiggle").GetGetMethod(), (Func<Func<Player, float>, Player, float>)GraspWiggle);
            GameplayHooks.Track(_wiggleHook);
        }

        /// <summary>抓着玩家时不由 PlayerHealth 每 tick 松开的抓取者：活着、清醒的拟态草、巨藻、小蜘蛛（持续伤害见 SpiderBehavior）、蜈蚣（另一端贴上才蓄电放电，见 PlayerHooks）与水蛭。</summary>
        internal static bool KeepsGrasp(Creature grabber) => (grabber is TentaclePlant || grabber is PoleMimic || grabber is Spider || grabber is Centipede || grabber is Leech) && !grabber.dead && grabber.Consious;

        // 雨世界的拖拽在收卷后期远超泰拉跑速，反向跑抵不住：怪数据写了 hold.pull（泰拉 px/帧）时，丢弃雨世界对玩家 chunk 的改动，
        // 每 tick 把玩家往根部挪 pull，玩家自己的移动照常叠加（全速反向跑净速 pull - 跑速）；没写的沿用雨世界力学（Drive）。
        // 雨世界在猎物离根 20 px 内或强拖计数满时设 enteringShortCut 带猎物进巢；强拖计数与离根远近无关地累计（每 tick 至多 1/30），拖不到也会吞，压在 0.95 以下，
        // 只有真被拖到巢口才吞：此刻先松手再按吞食结算，玩家不被拖进管道。绳长超 600 px、打死它即松手。
        private static void Plant(Creature self, Action orig)
        {
            Player held = self.grasps[0]?.grabbed as Player;
            bool entering = self.enteringShortCut.HasValue;
            Vector2 root = self is TentaclePlant tp ? tp.rootPos : ((PoleMimic)self).rootPos;
            if (held != null)
            {
                if (self is TentaclePlant k) k.forceIntoShortCut = Mathf.Min(k.forceIntoShortCut, 0.95f);
                else if (self is PoleMimic m) m.forceIntoShortCut = Mathf.Min(m.forceIntoShortCut, 0.95f);
            }
            float pull = ContentDb.Float(ContentDb.Obj(MonsterDefs.Of(self)?.Raw, "hold"), "pull", 0f);
            Drive(self.room, p => self.grasps[0]?.grabbed == p, orig, pull <= 0f);
            if (held == null || self.grasps[0]?.grabbed != held) return;
            if (!entering && self.enteringShortCut.HasValue)
            {
                self.ReleaseGrasp(0);
                PlayerHooks.Devour(held, Creatures.Monsters.Of(self));
                return;
            }
            if (pull > 0f)
            {
                Vector2 to = root - held.mainBodyChunk.pos;
                PlayerHold.For(held).Push(Vector2.ClampMagnitude(to, pull * TerraScale.Px * TerraScale.FramesPerTick), Vector2.zero);
            }
        }

        private static Hook _wiggleHook;

        private static float GraspWiggle(Func<Player, float> orig, Player self)
        {
            return TerraBody.Of(self) == null || !TerraPlayerState.For(self).DrivenByTerraMovement ? orig(self) : 0f;
        }

        /// <summary>
        /// orig 前后任一时刻 holds(玩家) 成立时，orig 对玩家 chunk 的位移与速度改动记入 PlayerHold（push 为假时丢弃），chunk 复原。雨世界写的眩晕不转给泰拉身体。
        /// </summary>
        private static void Drive(Room room, Func<Player, bool> holds, Action orig, bool push = true)
        {
            Player p = Driven(room);
            if (p == null)
            {
                orig();
                return;
            }
            bool before = holds(p);
            BodyChunk[] ch = p.bodyChunks;
            var pos = new Vector2[ch.Length];
            var vel = new Vector2[ch.Length];
            for (int i = 0; i < ch.Length; i++)
            {
                pos[i] = ch[i].pos;
                vel[i] = ch[i].vel;
            }
            orig();
            if (!before && !holds(p)) return;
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
