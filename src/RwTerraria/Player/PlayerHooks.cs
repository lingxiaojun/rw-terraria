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
    // 雨世界对玩家的致死/伤害路径改接到 PlayerHealth。
    internal static class PlayerHooks
    {
        private const int MaxStun = 10;
        private const int ShockElectrified = 144, ShockSlow = 32, ShockDebuffFrames = 150;
        private const int ZapElectrifiedFrames = 300, ZapStunTicks = 60;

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
            // 蜥蜴的 Violence 不调 base，爆炸单独接
            On.Lizard.Violence += (orig, self, source, dir, chunk, app, type, damage, stun) =>
            {
                if (damage > 0f && _explosion != null && CreatureFights.Covered(self))
                {
                    BlastCreature(self, chunk);
                    damage = 0f;
                }
                orig(self, source, dir, chunk, app, type, damage, stun);
            };
            On.Player.Die += Player_Die;
            On.Player.Stun += (orig, self, st) => orig(self, Alive(self) ? Math.Min(st, MaxStun) : st);
            On.RainWorldGame.GameOver += (orig, self, grasp) =>
            {
                if (grasp == null || !(grasp.grabbed is Player p) || !Alive(p)) orig(self, grasp);
            };

            On.Player.LungUpdate += Player_LungUpdate;
            On.RoomRain.ThrowAroundObjects += (orig, self) => Guard("Rain", () => orig(self));
            On.Player.TerrainImpact += (orig, self, chunk, dir, speed, first) => Guard("Fall", () => orig(self, chunk, dir, speed, first));
            // 放完电松开，免得贴着连续放
            On.Centipede.Shock += (orig, self, obj) =>
            {
                Player p = obj as Player;
                if (p?.isNPC == true) { orig(self, obj); return; }
                if (p != null && Hurtable(p))
                {
                    CreatureAttack shock = CreatureBehaviors.For(self).OnShock(self, p);
                    if (shock != null) shock.Electric = true;
                    shock?.Apply(p);
                    PlayerBuffs b = PlayerBuffs.For(p);
                    b.Add(ShockElectrified, ShockDebuffFrames);
                    b.Add(ShockSlow, ShockDebuffFrames);
                }
                Guard("Shock", () => orig(self, obj));
                if (p != null) self.LoseAllGrasps();
            };
            On.Cicada.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                if (self.Charging && other is Player p && !p.isNPC && Hurtable(p))
                    CreatureBehaviors.For(self).OnContact(self, p, Creature.DamageType.Blunt, 0f, CreatureAttack.DirAway(p, self.mainBodyChunk.pos))?.Graded(self, 0f).Apply(p);
                orig(self, other, myChunk, otherChunk);
            };
            On.Spear.HitSomething += (orig, self, result, eu) => { bool r = false; Guard("Spear", () => r = orig(self, result, eu)); return r; };
            On.MoreSlugcats.LillyPuck.HitSomething += (orig, self, result, eu) => { bool r = false; Guard("Spear", () => r = orig(self, result, eu)); return r; };
            On.MoreSlugcats.SingularityBomb.Explode += (orig, self) => Guard("Singularity", () => orig(self));
            On.ZapCoil.Update += (orig, self, eu) => Guard("ZapCoil", () => WithWallContact(self.room, () => orig(self, eu)));
            On.ElectricDeath.Update += (orig, self, eu) => WithWallContact(self.room, () => orig(self, eu));
            On.AbstractCreature.IsEnteringDen += (orig, self, den) => Guard("Den", () => orig(self, den));
            On.WormGrass.WormGrassPatch.Update += (orig, self) => Guard("WormGrass", () => orig(self));
            GameplayHooks.Track(new Hook(typeof(Creature).GetProperty("WormGrassGooduckyImmune").GetGetMethod(),
                (Func<Func<Creature, bool>, Creature, bool>)((orig, self) => orig(self) || self is Player p && TerraBody.Of(p) != null && PlayerBuffs.For(p).Has(RwItems.WormGrassWard))));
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
            VultureSocial.Enable();
            CreatureFear.Enable();
            LizardSenses.Enable();
            EchoPowers.Enable();
            On.RainWorldGame.JollySpawnPlayers += (orig, self, location) => { };
            GameplayHooks.Track(new Hook(typeof(Options).GetProperty("JollyPlayerCount").GetGetMethod(), (Func<Func<Options, int>, Options, int>)((orig, self) => 1)));
        }

        /// <summary>泰拉身体关了雨世界地形碰撞，contactPoint 只回填着地；电线圈与 UW 雨天通电要贴墙、贴顶判定，这里临时补上。</summary>
        private static void WithWallContact(Room room, Action orig)
        {
            var saved = new List<(BodyChunk chunk, RWCustom.IntVector2 contact)>();
            if (room != null)
                foreach (AbstractCreature ac in room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Player p) || TerraBody.Of(p) == null) continue;
                    foreach (BodyChunk c in p.bodyChunks)
                    {
                        saved.Add((c, c.contactPoint));
                        float r = c.rad + 4f;
                        int x = room.GetTile(c.pos + new Vector2(r, 0f)).Solid ? 1 : room.GetTile(c.pos - new Vector2(r, 0f)).Solid ? -1 : 0;
                        int y = c.contactPoint.y != 0 ? c.contactPoint.y : room.GetTile(c.pos + new Vector2(0f, r)).Solid ? 1 : 0;
                        c.contactPoint = new RWCustom.IntVector2(x, y);
                    }
                }
            try { orig(); }
            finally { foreach (var (chunk, contact) in saved) chunk.contactPoint = contact; }
        }

        private static bool Alive(Player p) => !p.isNPC && !PlayerHealth.For(p).Dead;

        private static bool Hurtable(Player p) => p.isNPC ? !CreatureHealth.For(p).Dead : !PlayerHealth.For(p).Dead;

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
        internal static Explosion CurrentExplosion => _explosion;
        private static readonly GameTable<Explosion, HashSet<Creature>> Blasted = new GameTable<Explosion, HashSet<Creature>>();

        internal static void Devouring(Creature eater, Action orig)
        {
            Creature prev = _devourer;
            _devourer = eater;
            try { orig(); }
            finally { _devourer = prev; }
        }

        /// <summary>killer 为怪 id 或文本表 death.name.&lt;类型&gt; 的类型。</summary>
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
            PlayerHealth h = !self.isNPC ? PlayerHealth.For(self) : null;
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
            EchoPowers.Tick(self);
            LizardSenses.Tick(self);
            CentiArmor.Tick(self);
            PlayerMana.For(self).Tick(PlayerHealth.StandingStill(self) || PlayerHealth.Grappling(self));
        }

        private static readonly HashSet<Player> Updated = new HashSet<Player>();

        private static void TickPlayersInPipes(RainWorldGame game)
        {
            foreach (AbstractCreature ac in game.Players)
                if (ac.realizedCreature is Player p && !p.isNPC && !Updated.Contains(p) && !PlayerHealth.For(p).Dead)
                {
                    PlayerBuffs.For(p).Tick();
                    PlayerHealth.For(p).Regen();
                    if (Projectiles.ProjectileHost.TryGet(p, out Projectiles.ProjectileHost host)) host.TickAway();
                }
            Updated.Clear();
        }

        private static void Player_Grabbed(On.Player.orig_Grabbed orig, Player self, Creature.Grasp grasp)
        {
            orig(self, grasp);
            if (self.isNPC || !Hurtable(self) || grasp.grabber == null || grasp.grabber is Centipede || grasp.grabber is Player) return;
            CreatureBehaviors.For(grasp.grabber).OnGrab(grasp.grabber, self)?.Apply(self);
        }

        private static void Creature_Violence(On.Creature.orig_Violence orig, Creature self, BodyChunk source, Vector2? dir, BodyChunk hitChunk, PhysicalObject.Appendage.Pos app, Creature.DamageType type, float damage, float stunBonus)
        {
            if (damage > 0f && _explosion != null && CreatureFights.Covered(self))
            {
                BlastCreature(self, hitChunk);
                orig(self, source, dir, hitChunk, app, type, 0f, stunBonus);
                return;
            }
            if (!(self is Player p) || !Hurtable(p) || damage <= 0f || _harmless || p.isNPC && !ByTerra(source, type))
            {
                orig(self, source, dir, hitChunk, app, type, damage, stunBonus);
                return;
            }
            if (_as != null) { _as(p)?.Apply(p); return; }
            int kb = source != null ? DirAway(p, source.pos) : (dir.HasValue && dir.Value.x != 0f ? Math.Sign(dir.Value.x) : 0);
            PhysicalObject owner = source?.owner;
            CreatureAttack a;
            bool hostileShot = (owner is Weapon tw && tw.thrownBy != null && !TerraPlayers.IsTerra(tw.thrownBy)) || (owner is DartMaggot td && td.shotBy != null && !TerraPlayers.IsTerra(td.shotBy));
            if (hostileShot && !p.isNPC && PlayerShield.TryParryShot(p, source.pos.x / TerraScale.Px, source.vel, owner.abstractPhysicalObject.type.value)) return;
            if (owner is Creature c) a = CreatureBehaviors.For(c).OnContact(c, p, type, damage, kb);
            else if (owner is Weapon w && w.thrownBy != null && !TerraPlayers.IsTerra(w.thrownBy)) a = CreatureBehaviors.For(w.thrownBy).OnThrown(w.thrownBy, p, w, type, damage, kb);
            else if (owner is DartMaggot d && d.shotBy != null && !TerraPlayers.IsTerra(d.shotBy)) a = CreatureBehaviors.For(d.shotBy).OnAttack(d.shotBy, p, "dart", false);
            else if (owner == null && type == Creature.DamageType.Explosion && _explosion != null) a = BlastAttack(p, hitChunk, kb);
            else a = Unowned(owner, type, damage, kb);
            if (a != null)
            {
                a.Graded(owner as Creature ?? (owner as Weapon)?.thrownBy ?? (owner as DartMaggot)?.shotBy, damage);
                a.From = a.From ?? source?.pos;
                a.Electric = type == Creature.DamageType.Electric;
            }
            a?.Apply(p);
            if (p.isNPC) orig(self, source, dir, hitChunk, app, type, 0f, stunBonus + damage * 30f);
        }

        private static bool ByTerra(BodyChunk source, Creature.DamageType type)
        {
            Creature by = source?.owner is Weapon w ? w.thrownBy : source == null && type == Creature.DamageType.Explosion ? _explosion?.killTagHolder : null;
            return by != null && TerraPlayers.IsTerra(by);
        }

        internal static bool Blasting => _explosion != null;
        internal static Explosion Blast => _explosion;

        /// <summary>奇点炸弹引爆时雨世界直接杀死近处所有生物，这里拦下，伤害只走爆炸。</summary>
        internal static bool InSingularity => _dieContext == "Singularity";

        private static int BlastOnce(Creature self, BodyChunk at)
        {
            Explosion e = _explosion;
            if (at == null || !Blasted.GetOrCreateValue(e).Add(self)) return 0;
            float share = Mathf.InverseLerp(e.rad, e.rad * 0.25f, Vector2.Distance(e.pos, at.pos));
            if (!e.room.VisualContact(e.pos, at.pos)) share -= 0.5f;
            int dmg = share > 0f ? DamageTable.FromRw(e.damage * share) : 0;
            return dmg;
        }

        private static CreatureAttack BlastAttack(Player p, BodyChunk at, int kb)
        {
            int dmg = BlastOnce(p, at);
            string name = _explosion.sourceObject?.abstractPhysicalObject.type.value ?? "Explosion";
            return dmg <= 0 ? null : new CreatureAttack { Key = "explosion", Source = $"Explosion {name}", Damage = dmg, Dir = kb };
        }

        internal static void BlastCreature(Creature self, BodyChunk at)
        {
            Creature by = _explosion.killTagHolder;
            Player terra = by is Player bp && !bp.isNPC ? bp : null;
            CreatureHealth h = CreatureHealth.For(self);
            if (h.Boss && terra == null && (by == null || Followers.Leader(by) == null)) return;
            int dmg = BlastOnce(self, at);
            if (dmg <= 0) return;
            dmg = Mathf.RoundToInt(dmg * MonsterDefs.TypeMult(self, Creature.DamageType.Explosion));
            int hitDir = Math.Sign(at.pos.x - _explosion.pos.x);
            if (terra == null) { h.Strike(dmg, 6f, hitDir, false); return; }
            PlayerSocial.RwStrike = true;
            try { PlayerHits.Direct(terra, self, dmg, 6f, hitDir, false, "explosion", at: at.pos); }
            finally { PlayerSocial.RwStrike = false; }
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
            else if (type == Creature.DamageType.Explosion || type == Creature.DamageType.Electric)
            {
                name = type.value;
                dmg = DamageTable.FromRw(damage);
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
            if (self.isNPC) { orig(self); return; }
            PlayerHealth h = PlayerHealth.For(self);
            if ((h.Invulnerable || EchoPowers.Lingering(self)) && self.bodyChunks[0].pos.y >= 0f) return;
            if (h.Dead)
            {
                DieForReal(orig, self);
                return;
            }
            if (self.bodyChunks[0].pos.y < 0f)
            {
                Log.Info("PlayerHealth: fell out of room, dying");
                EchoPowers.Abandon(self);
                h.SetLife(0);
                DieForReal(orig, self);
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
                DieForReal(orig, self);
                return;
            }
            switch (_dieContext)
            {
                case "Rain":
                case "Spear":
                case "Shock":
                case "Singularity":
                    break; // 伤害已由各钩子结算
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

        // 联机时不能走雨世界死亡（死了的猫没法再复活），改成倒地等队友
        private static void DieForReal(On.Player.orig_Die orig, Player self)
        {
            if (Online.OnlineModule.InLobby) TerraDeath.Down(self);
            else if (!EchoPowers.Lingering(self)) orig(self);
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
