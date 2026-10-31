using System;
using System.Collections.Generic;
using MonoMod.RuntimeDetour;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 雨世界对玩家的致死/伤害路径改接到 PlayerHealth；生物造成的命中交给它的行为（CreatureBehavior）映射。
    internal static class PlayerHooks
    {
        private const int MaxStun = 10;
        private const int ShockElectrified = 144, ShockSlow = 32, ShockDebuffFrames = 150;
        private const int ZapElectrifiedFrames = 300, ZapStunTicks = 60;

        // 正在执行的雨世界致死源；Player.Die 据此决定转成伤害还是拦下
        private static string _dieContext;

        internal static void Enable()
        {
            On.Player.Update += Player_Update;
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (!self.GamePaused) TickPlayersInPipes(self);
                else Updated.Clear();
            };
            On.Player.Grabbed += Player_Grabbed;
            On.Creature.Violence += Creature_Violence;
            On.Player.Die += Player_Die;
            On.Player.Stun += (orig, self, st) => orig(self, Alive(self) ? Math.Min(st, MaxStun) : st);
            On.RainWorldGame.GameOver += (orig, self, grasp) =>
            {
                if (grasp == null || !(grasp.grabbed is Player p) || !Alive(p)) orig(self, grasp);
            };

            On.Player.LungUpdate += Player_LungUpdate;
            On.RoomRain.ThrowAroundObjects += (orig, self) => Guard("Rain", () => orig(self));
            On.Player.TerrainImpact += (orig, self, chunk, dir, speed, first) => Guard("Fall", () => orig(self, chunk, dir, speed, first));
            // 电击（原版一端咬住、另一端也贴上猎物蓄满电才放）算一次命中，并带电、减速；放完电松开，免得贴着连续放；雨世界的 Die/长眩晕由守卫和眩晕钳制处理
            On.Centipede.Shock += (orig, self, obj) =>
            {
                Player p = obj as Player;
                if (p != null && Alive(p))
                {
                    CreatureBehaviors.For(self).OnShock(self, p)?.Apply(p);
                    PlayerBuffs b = PlayerBuffs.For(p);
                    b.Add(ShockElectrified, ShockDebuffFrames);
                    b.Add(ShockSlow, ShockDebuffFrames);
                }
                Guard("Shock", () => orig(self, obj));
                if (p != null) self.LoseAllGrasps();
            };
            On.Cicada.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                if (self.Charging && other is Player p && Alive(p))
                    CreatureBehaviors.For(self).OnContact(self, p, Creature.DamageType.Blunt, 0f, CreatureAttack.DirAway(p, self.mainBodyChunk.pos))?.Apply(p);
                orig(self, other, myChunk, otherChunk);
            };
            On.Spear.HitSomething += (orig, self, result, eu) => { bool r = false; Guard("Spear", () => r = orig(self, result, eu)); return r; };
            On.MoreSlugcats.LillyPuck.HitSomething += (orig, self, result, eu) => { bool r = false; Guard("Spear", () => r = orig(self, result, eu)); return r; };
            On.MoreSlugcats.SingularityBomb.Explode += (orig, self) => Guard("Singularity", () => orig(self));
            On.ZapCoil.Update += (orig, self, eu) => Guard("ZapCoil", () => orig(self, eu));
            On.AbstractCreature.IsEnteringDen += (orig, self, den) => Guard("Den", () => orig(self, den));
            On.WormGrass.WormGrassPatch.Update += (orig, self) => Guard("WormGrass", () => orig(self));
            On.Explosion.Update += (orig, self, eu) =>
            {
                Explosion prev = _explosion;
                _explosion = self;
                try { orig(self, eu); }
                finally { _explosion = prev; }
            };
            RwAttacks.Enable();
            RwHolds.Enable();
            PlayerSocial.Enable();
            On.RainWorldGame.JollySpawnPlayers += (orig, self, location) => { };
            GameplayHooks.Track(new Hook(typeof(Options).GetProperty("JollyPlayerCount").GetGetMethod(), (Func<Func<Options, int>, Options, int>)((orig, self) => 1)));
        }

        private static bool Alive(Player p) => p.AI == null && !PlayerHealth.For(p).Dead;

        private static Func<Player, CreatureAttack> _as;

        internal static void As(Func<Player, CreatureAttack> attack, Action orig)
        {
            Func<Player, CreatureAttack> prev = _as;
            _as = attack;
            try { orig(); }
            finally { _as = prev; }
        }

        private static bool _harmless;

        internal static void Harmless(Action orig)
        {
            bool prev = _harmless;
            _harmless = true;
            try { orig(); }
            finally { _harmless = prev; }
        }

        private static Creature _devourer;
        private static Explosion _explosion;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Explosion, HashSet<Creature>> Blasted = new System.Runtime.CompilerServices.ConditionalWeakTable<Explosion, HashSet<Creature>>();

        internal static void Devouring(Creature eater, Action orig)
        {
            Creature prev = _devourer;
            _devourer = eater;
            try { orig(); }
            finally { _devourer = prev; }
        }

        /// <summary>吞食即死：泰拉血量清零、来源 "devour 凶手"，走泰拉死亡流程。killer 为怪 id 或文本表 death.name.&lt;类型&gt; 的类型。</summary>
        internal static void Devour(Player p, string killer)
        {
            if (!Alive(p)) return;
            Log.Info($"PlayerHealth: devoured by {killer}");
            PlayerHealth.For(p).Kill("devour " + killer);
            p.Die();
        }

        internal static void ClampStun(Player p, int before)
        {
            if (!Alive(p) || p.stun <= before || p.stun <= MaxStun) return;
            AutoTest.Runner.Trace($"player stun clamped {p.stun} -> {Math.Max(before, MaxStun)}");
            p.stun = Math.Max(before, MaxStun);
        }

        private static void Guard(string context, Action orig)
        {
            string prev = _dieContext;
            _dieContext = context;
            try { orig(); }
            finally { _dieContext = prev; }
        }

        private static int DirAway(Player p, Vector2 from) => p.mainBodyChunk.pos.x >= from.x ? 1 : -1;

        private static void Player_Update(On.Player.orig_Update orig, Player self, bool eu)
        {
            PlayerHealth h = self.AI == null ? PlayerHealth.For(self) : null;
            h?.PreUpdate();
            orig(self, eu);
            if (h == null) return;
            h.PostUpdate();
            Updated.Add(self);
            if (h.Dead)
            {
                PlayerHold.For(self).Clear();
                return;
            }
            PlayerHold.For(self).Tick();
            if (self.room != null && PlayerSys.TerraBody.Of(self) != null) Consumables.TickKeys(self);
            PlayerBuffs.For(self).Tick();
            PlayerCombat.For(self).Tick(self);
            PlayerMana.For(self).Tick(PlayerHealth.StandingStill(self) || PlayerHealth.Grappling(self));
        }

        private static readonly HashSet<Player> Updated = new HashSet<Player>();

        private static void TickPlayersInPipes(RainWorldGame game)
        {
            foreach (AbstractCreature ac in game.Players)
                if (ac.realizedCreature is Player p && p.AI == null && !Updated.Contains(p) && !PlayerHealth.For(p).Dead)
                    PlayerBuffs.For(p).Tick();
            Updated.Clear();
        }

        private static void Player_Grabbed(On.Player.orig_Grabbed orig, Player self, Creature.Grasp grasp)
        {
            orig(self, grasp);
            if (!Alive(self) || grasp.grabber == null || grasp.grabber is Centipede) return;
            CreatureBehaviors.For(grasp.grabber).OnGrab(grasp.grabber, self)?.Apply(self);
        }

        private static void Creature_Violence(On.Creature.orig_Violence orig, Creature self, BodyChunk source, Vector2? dir, BodyChunk hitChunk, PhysicalObject.Appendage.Pos app, Creature.DamageType type, float damage, float stunBonus)
        {
            // 玩家扔出的爆炸物炸到生物：雨世界伤害（有血量的按帧均摊，这里还原成总量）折成泰拉伤害，每次爆炸每只只结算一次；雨世界那边只留冲击与眩晕
            if (!(self is Player) && damage > 0f && _explosion?.killTagHolder is Player by && !CreatureHealth.IsCritter(self))
            {
                if (Blasted.GetOrCreateValue(_explosion).Add(self))
                {
                    float total = damage * (self.State is HealthState ? _explosion.lifeTime : 1f);
                    int dmg = DamageTable.Explode(_explosion.sourceObject, by, total);
                    int hitDir = dir.HasValue && dir.Value.x != 0f ? Math.Sign(dir.Value.x) : 0;
                    PlayerSocial.Quiet = true;
                    try { PlayerHits.Direct(by, self, dmg, 6f, hitDir, false, "explosion"); }
                    finally { PlayerSocial.Quiet = false; }
                }
                orig(self, source, dir, hitChunk, app, type, 0f, stunBonus);
                return;
            }
            if (!(self is Player p) || !Alive(p) || damage <= 0f || _harmless)
            {
                orig(self, source, dir, hitChunk, app, type, damage, stunBonus);
                return;
            }
            if (_as != null) { _as(p)?.Apply(p); return; }
            int kb = source != null ? DirAway(p, source.pos) : (dir.HasValue && dir.Value.x != 0f ? Math.Sign(dir.Value.x) : 0);
            PhysicalObject owner = source?.owner;
            Creature thrower = _explosion != null ? _explosion.killTagHolder : p.killTag?.realizedCreature;
            CreatureAttack a;
            bool hostileShot = (owner is Weapon tw && tw.thrownBy != null && !(tw.thrownBy is Player)) || (owner is DartMaggot td && td.shotBy != null && !(td.shotBy is Player));
            if (hostileShot && PlayerShield.TryParryShot(p, source.pos.x / TerraScale.Px, source.vel, owner.abstractPhysicalObject.type.value)) return;
            if (owner is Creature c) a = CreatureBehaviors.For(c).OnContact(c, p, type, damage, kb);
            else if (owner is Weapon w && w.thrownBy != null && !(w.thrownBy is Player)) a = CreatureBehaviors.For(w.thrownBy).OnThrown(w.thrownBy, p, w, type, damage, kb);
            else if (owner is DartMaggot d && d.shotBy != null && !(d.shotBy is Player)) a = CreatureBehaviors.For(d.shotBy).OnAttack(d.shotBy, p, "dart", false);
            else if (owner == null && type == Creature.DamageType.Explosion && thrower != null && !(thrower is Player)) a = CreatureBehaviors.For(thrower).OnExplosion(thrower, p, _explosion?.sourceObject, type, damage, kb);
            else if (owner == null && type == Creature.DamageType.Explosion && thrower is Player by2) a = OwnBlast(by2, damage, kb);
            else a = Unowned(owner, type, damage, kb);
            a?.Apply(p);
        }

        private static CreatureAttack OwnBlast(Player thrower, float damage, int kb)
        {
            PhysicalObject src = _explosion?.sourceObject;
            string name = src?.abstractPhysicalObject.type.value ?? "Explosion";
            int dmg = DamageTable.Explode(src, thrower, damage);
            return new CreatureAttack { Source = $"Explosion {name} (rw {damage:0.##})", Damage = dmg, Dir = kb };
        }

        private static CreatureAttack Unowned(PhysicalObject owner, Creature.DamageType type, float damage, int kb)
        {
            string name;
            int dmg;
            if (owner != null)
            {
                name = owner.abstractPhysicalObject.type.value;
                dmg = DamageTable.ForWeapon(owner.abstractPhysicalObject.type);
            }
            else if (type == Creature.DamageType.Explosion)
            {
                name = "Explosion";
                dmg = DamageTable.Explode(null, null, damage);
            }
            else
            {
                name = type.value;
                dmg = DamageTable.Unknown("Violence " + type.value);
            }
            return new CreatureAttack { Source = $"{type.value} {name} (rw {damage:0.##})", Damage = dmg, Dir = kb };
        }

        private static void Player_Die(On.Player.orig_Die orig, Player self)
        {
            if (!Online.OnlineModule.IsMine(self.abstractPhysicalObject)) { orig(self); return; }
            PlayerHealth h = PlayerHealth.For(self);
            if (self.AI == null && h.Invulnerable && self.bodyChunks[0].pos.y >= 0f) return;
            if (self.AI != null || h.Dead)
            {
                orig(self);
                return;
            }
            if (self.bodyChunks[0].pos.y < 0f)
            {
                Log.Info("PlayerHealth: fell out of room, dying");
                h.SetLife(0);
                orig(self);
                return;
            }
            if (_as != null)
            {
                _as(self)?.Apply(self);
                return;
            }
            if (_devourer != null)
            {
                Devour(self, Monsters.Of(_devourer));
                return;
            }
            if (_dieContext == "WormGrass")
            {
                Log.Info("PlayerHealth: wormgrass kill");
                h.Kill("WormGrass");
                orig(self);
                return;
            }
            switch (_dieContext)
            {
                case "Rain":
                case "Spear":
                case "Shock":
                case "Singularity":
                    break; // 伤害已由 PostUpdate 的雨 DoT / Violence / Shock 钩子 / 爆炸结算
                case "ZapCoil":
                    if (h.Hit("ZapCoil", DamageTable.ZapCoil, 0))
                    {
                        PlayerBuffs.For(self).Add(ShockElectrified, ZapElectrifiedFrames);
                        PlayerHold.For(self).Stun(ZapStunTicks);
                    }
                    break;
                case "Den":
                    Log.Warn("PlayerHealth: blocked den-drag Die");
                    break;
                case "Fall":
                    h.Hit("Fall", DamageTable.Fall, 0);
                    break;
                default:
                    Log.Warn($"PlayerHealth: unexpected Die converted to a hit\n{Environment.StackTrace}");
                    h.Hit("Die", DamageTable.Unknown("Die"), 0);
                    break;
            }
        }

        private static void Player_LungUpdate(On.Player.orig_LungUpdate orig, Player self)
        {
            if (!Alive(self))
            {
                orig(self);
                return;
            }
            float rainDeath = self.rainDeath;
            self.rainDeath = 0f;
            orig(self);
            self.rainDeath = rainDeath;
            self.airInLungs = 1f;
            self.drown = 0f;
        }
    }
}
