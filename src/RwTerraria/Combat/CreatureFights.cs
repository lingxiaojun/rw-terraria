using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.Combat
{
    // 生物之间的伤害：雨世界生物互打照原版，Boss 只吃玩家朋友的伤害，泰拉怪与雨世界生物按折算抗伤互打。
    internal static class CreatureFights
    {
        /// <summary>每点原版抗伤折算的泰拉血量，取雨世界生物的中位数。</summary>
        internal const float LifePerResist = 50f;
        private const int ContactCooldown = 20;

        internal static bool MoveGrab;
        private static Creature _boss;
        private static readonly GameTable<Creature, StrongBox<int>> LastContact = new GameTable<Creature, StrongBox<int>>();
        private static readonly GameTable<Creature, StrongBox<int>> LastBite = new GameTable<Creature, StrongBox<int>>();

        internal static void Enable()
        {
            On.Creature.Violence += (orig, self, source, dir, chunk, app, type, damage, stun) =>
                Violence(self, source, damage, stun, (d, s) => orig(self, source, dir, chunk, app, type, d, s));
            On.Lizard.Violence += (orig, self, source, dir, chunk, app, type, damage, stun) =>
                Violence(self, source, damage, stun, (d, s) => orig(self, source, dir, chunk, app, type, d, s));
            // Boss 与小怪不叼玩家的朋友，招式里的抓取除外；谁都不叼泰拉怪
            On.Creature.Grab += (orig, self, obj, graspUsed, chunkGrabbed, shareability, dominance, overrideEquallyDominant, pacifying) =>
            {
                if (!MoveGrab && obj is TerraCreature t && !(self is Player))
                {
                    Bitten(t, self);
                    return false;
                }
                return !(!MoveGrab && obj is Creature f && !(f is Player) && !f.dead && (Bosses.BossDirector.IsBody(self) || Bosses.BossDirector.IsMinion(self.abstractCreature)) && PlayerSys.Riding.FriendOfAnyPlayer(f))
                    && orig(self, obj, graspUsed, chunkGrabbed, shareability, dominance, overrideEquallyDominant, pacifying);
            };
            On.Creature.Die += (orig, self) =>
            {
                if (self == _boss && !CreatureHealth.For(self).Dead || !(self is Player) && PlayerSys.PlayerHooks.InSingularity) return;
                bool was = self.dead;
                orig(self);
                // 远端副本也会被调到 Die：死后结算只由控制这只生物的机器做一次
                if (!was && self.dead && Covered(self) && Online.OnlineModule.IsMine(self.abstractPhysicalObject) && CreatureHealth.For(self) is CreatureHealth h && h.ByHook) h.Died(self);
            };
            On.GarbageWorm.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.slatedForDeletetion || !Online.OnlineModule.IsMine(self.abstractPhysicalObject) || !CreatureHealth.TryGet(self, out CreatureHealth h)) return;
                bool hurt = h.Life < h.LifeMax;
                if (self.dead || hurt && self.extended <= 0f) Items.RwItems.Delete(self);
                else if (hurt) self.Retract();
            };
            On.Creature.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.dead || !(self.State is HealthState hs) || !Covered(self) || !CreatureHealth.TryGet(self, out CreatureHealth h)) return;
                if (h.Boss) hs.health = Fraction(h);
                else
                {
                    int life = Mathf.Clamp(Mathf.CeilToInt(hs.health * h.LifeMax), 0, h.LifeMax);
                    if (life < h.Life) h.Credit(self.killTag, h.Life - life);
                    h.Life = life;
                }
            };
        }

        internal static bool Covered(Creature c) => !(c is Player) && !(c is TerraCreature) && !CreatureHealth.IsCritter(c);

        private static float Fraction(CreatureHealth h) => h.LifeMax > 0 ? (float)h.Life / h.LifeMax : 1f;

        internal static Creature Attacker(BodyChunk source) => source?.owner as Creature ?? (source?.owner as Weapon)?.thrownBy;

        // Boss 打玩家的朋友按泰拉血量扣，不过原版抗性和头盾
        private static void Violence(Creature self, BodyChunk source, float damage, float stun, System.Action<float, float> orig)
        {
            Creature by = Attacker(source);
            if (damage <= 0f || self.dead || !Covered(self) || !(self.State is HealthState hs) || by == null || !Bosses.BossDirector.IsBody(by) || !PlayerSys.Riding.FriendOfAnyPlayer(self))
            {
                BossGuard(self, source, damage, () => orig(damage, stun));
                return;
            }
            orig(0f, stun + damage * 30f);
            if (self.dead) return;
            float life = damage * LifePerResist;
            self.SetKillTag(by.abstractCreature);
            hs.health -= life / Mathf.Max(1, CreatureHealth.For(self).LifeMax);
            if (hs.health <= 0f) self.Die();
        }

        // 雨世界身体的 Boss 以泰拉血量为准：原版伤害不改血、也不让原版负血判死
        private static void BossGuard(Creature self, BodyChunk source, float damage, System.Action orig)
        {
            if (_boss != null || self.dead || !Covered(self) || !CreatureHealth.TryGet(self, out CreatureHealth h) || !h.Boss || h.DontTakeDamage)
            {
                orig();
                return;
            }
            // Boss 挨打不硬直，免得被朋友轮流咬到动不了
            _boss = self;
            int stun = self.stun;
            float before = self.State is HealthState was ? was.health : 0f;
            try { orig(); }
            finally { _boss = null; self.stun = stun; }
            if (Attacker(source) is Creature by && PlayerSys.Followers.Leader(by) != null && self.State is HealthState now)
            {
                // 跟随者打雨世界身体的 Boss：按原版掉血比例扣同种普通个体会掉的血量，不随难度变
                int kin = Mathf.RoundToInt((MonsterDefs.Get(self.Template.type.value, self.room?.world?.region?.name)?.Stats.Life ?? MonsterDefs.FormulaLife(self.Template.baseDamageResistance))
                    * Progression.WorldOptions.Scale("life", 1f, self.room?.game));
                float lost = Mathf.Max(0f, before - now.health) * kin;
                Hurt(h, lost / Mathf.Max(1, h.LifeMax), by);
                // 打空了当场按泰拉死亡结算（凶手记在玩家名下），不等原版按概率判死、把凶手记成朋友
                if (h.Life <= 0 && !self.dead) h.Kill();
            }
            if (!self.dead && self.State is HealthState hs) hs.health = Fraction(h);
        }

        internal static void TerraHit(TerraCreature self, BodyChunk source, float damage)
        {
            Creature by = Attacker(source);
            if (damage <= 0f || !(Victim(self, by) is CreatureHealth h)) return;
            // 雨世界生物打泰拉怪随难度变化（泰拉怪血量也随难度）；雨世界生物之间不另乘
            Hurt(h, damage / TerraResist(self) * Progression.WorldOptions.Scale("damage", 1f, self.room?.game), by);
        }

        // 泰拉怪死了就消失、叼不走：抓它改成按抓玩家的伤害咬一口
        private static void Bitten(TerraCreature self, Creature by)
        {
            if (!(Victim(self, by) is CreatureHealth h)) return;
            StrongBox<int> last = LastBite.GetValue(by, x => new StrongBox<int>(int.MinValue));
            int now = self.room.game.clock;
            if (now - last.Value < ContactCooldown) return;
            last.Value = now;
            Hurt(h, (float)DamageTable.ForCreature(by, "grab") / Mathf.Max(1, h.LifeMax), by);
        }

        // 泰拉怪身体不参与雨世界碰撞：替它把碰撞交给碰到它的雨世界生物，原版靠碰撞出手的捕食者（秃鹫、蜘蛛、蜈蚣等）才打得到
        internal static void Touched(TerraCreature self)
        {
            foreach (AbstractCreature ac in self.room.abstractRoom.creatures.ToArray())
            {
                if (!(ac.realizedCreature is Creature c) || c is Player || c is TerraCreature || !c.Consious || c.room != self.room || Bosses.BossDirector.IsBody(c)) continue;
                bool hit = false;
                for (int i = 0; i < c.bodyChunks.Length && !hit; i++)
                    for (int j = 0; j < self.bodyChunks.Length && !hit; j++)
                        if (RWCustom.Custom.DistLess(c.bodyChunks[i].pos, self.bodyChunks[j].pos, c.bodyChunks[i].rad + self.bodyChunks[j].rad))
                        {
                            c.Collide(self, i, j);
                            hit = true;
                        }
                if (self.dead || self.slatedForDeletetion) return;
            }
        }

        private static CreatureHealth Victim(TerraCreature self, Creature by)
        {
            if (self.dead || by == null || PlayerSys.TerraPlayers.IsTerra(by)) return null;
            CreatureHealth h = CreatureHealth.For(self);
            return h.Dead || h.Boss && PlayerSys.Followers.Leader(by) == null || h.DontTakeDamage ? null : h;
        }

        internal static float TerraResist(Creature c)
        {
            return Mathf.Max(0.01f, CreatureHealth.For(c).LifeMax / LifePerResist);
        }

        private static void Hurt(CreatureHealth h, float frac, Creature by)
        {
            if (frac <= 0f) return;
            // 朋友打 Boss 记在玩家名下：补最后一刀也照常掉落、记击杀
            if (h.Boss && PlayerSys.Followers.Leader(by) is Player owner) by = owner;
            if (by != null && by.abstractCreature != h.Abstract) h.LastAttacker = by.abstractCreature;
            h.HurtByDebuff(Mathf.Max(1, Mathf.CeilToInt(frac * h.LifeMax)), false);
        }

        internal static void Contact(TerraCreature self, Rect box, int raw, string key)
        {
            int now = self.room.game.clock;
            foreach (AbstractCreature ac in self.room.abstractRoom.creatures.ToArray())
            {
                if (!(ac.realizedCreature is Creature c) || c.dead || c.room != self.room || !Items.ItemUser.OverlapsBody(c, box, self.RoomH)) continue;
                if (c is Player cat && cat.isNPC)
                {
                    CreatureAttack a = CreatureAttack.Of(self, key, cat);
                    a.Dir = TerraScale.ToRoom(self.Center, self.RoomH).x < cat.mainBodyChunk.pos.x ? 1 : -1;
                    a.Apply(cat);
                    continue;
                }
                if (!Covered(c)) continue;
                StrongBox<int> last = LastContact.GetValue(c, x => new StrongBox<int>(int.MinValue));
                if (now - last.Value < ContactCooldown) continue;
                CreatureHealth h = CreatureHealth.For(c);
                if (h.Dead || h.Boss || h.DontTakeDamage) continue;
                last.Value = now;
                h.LastAttacker = self.abstractCreature;
                h.HurtByDebuff(Mathf.Max(1, raw - h.Defense / 2), false);
                PlayerSys.Followers.Provoked(c, self);
            }
        }
    }
}
