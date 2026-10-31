using System;
using System.Collections.Generic;
using RwTerraria.Creatures;

namespace RwTerraria.PlayerSys
{
    // 雨世界生物不经抓取 / Violence 来源的伤害与吞食路径。
    // 吞食：到达雨世界里不可逆的吞下时刻即泰拉即死（PlayerHooks.Devour），随即从吞食方的列表里拿回玩家，身体不被拖走、删除。
    // 其余：按真正的攻击者与伤害键结算一次命中（CreatureBehavior.OnAttack），雨世界直接写的眩晕经钳制。
    internal static class RwAttacks
    {
        internal static void Enable()
        {
            // 长肢菌（含 Boss 本体）：触手抓着时碰到身体即进 eatObjects，此后雨世界必死（过半 Die，过 1 PermaDie + Destroy）
            On.DaddyLongLegs.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                orig(self, other, myChunk, otherChunk);
                if (other is Player) TakeBack(self.eatObjects, o => o.chunk.owner, Monsters.Of(self));
            };
            On.DaddyLongLegs.Eat += (orig, self, eu) =>
            {
                TakeBack(self.eatObjects, o => o.chunk.owner, Monsters.Of(self));
                orig(self, eu);
            };
            On.MoreSlugcats.StowawayBug.Eat += (orig, self, eu) =>
            {
                TakeBack(self.eatObjects, o => o.chunk.owner, Monsters.Of(self));
                orig(self, eu);
            };
            // 利维坦：合嘴夹住即 Die，随后 Swallow 删除夹住的物体
            On.BigEel.JawsSnap += (orig, self) =>
            {
                Player p = TerraPlayer(self.room);
                PhysicalObject.BodyChunkConnection.Type[] links = Links(p);
                PlayerHooks.Devouring(self, () => orig(self));
                if (TakeBack(self.clampedObjects, o => o.chunk.owner, Monsters.Of(self))) Restore(p, links);
            };
            // 巨大水母：伞心碰到即 Die，再拖到口边删除
            On.MoreSlugcats.BigJellyFish.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                PlayerHooks.Devouring(self, () => orig(self, other, myChunk, otherChunk));
                TakeBack(self.consumedCreatures, c => c, Monsters.Of(self));
            };
            // 蓝菌墙 / 球：咬够（wait > 12000）后拖进菌里 Die + Destroy；死后的身体也不再交出
            On.DaddyCorruption.EatenCreature.Update += (orig, self) =>
            {
                if (self.creature is Player p && p.AI == null && (self.wait > 12000f || p.dead))
                {
                    PlayerHooks.Devour(p, "DaddyCorruption");
                    self.disableCounter = int.MaxValue;
                    return;
                }
                orig(self);
            };

            // 监察者：触手头叼住不经 Creature.Grasp，按标准抓取结算（命中即松开）
            On.MoreSlugcats.Inspector.Update += (orig, self, eu) =>
            {
                ReleaseHeads(self);
                orig(self, eu);
                ReleaseHeads(self);
            };
            // 魔王秃鹫獠牙：Violence 无来源
            On.KingTusks.Tusk.ShootUpdate += (orig, self, speed) =>
            {
                Vulture v = self.owner.vulture;
                PlayerHooks.As(p => CreatureBehaviors.For(v).OnAttack(v, p, "tusk", false), () => orig(self, speed));
            };
            // 蜘蛛群：附着的蜘蛛总质量达到玩家质量即 Die，这里拦下；伤害为按粘着只数的持续伤害（SpiderBehavior）
            On.Spider.Attached += (orig, self) => PlayerHooks.As(p => null, () => orig(self));
            // 丛林水蛭：吸附时 stun += 5、stun > 60 即 Die；钳制后不再到 60，Die 若发生按它的抓取结算
            On.Leech.Attached += (orig, self) =>
            {
                Player p = self.grasps[0]?.grabbed as Player;
                int stun = p?.stun ?? 0;
                PlayerHooks.As(q => CreatureBehaviors.For(self).OnAttack(self, q, "grab", true), () => orig(self));
                if (p != null) PlayerHooks.ClampStun(p, stun);
            };
            // 喷毒狼蛛飞镖：扎住后直接写 stun（麻痹，最长 560）；全长记为泰拉眩晕，雨世界侧仍钳制。命中伤害在 PlayerHooks 按 shotBy 结算
            On.DartMaggot.Update += (orig, self, eu) =>
            {
                Player p = self.stuckInChunk?.owner as Player;
                int stun = p?.stun ?? 0;
                orig(self, eu);
                if (p == null) return;
                if (p.AI == null && p.stun > stun && !PlayerHealth.For(p).Dead) PlayerHold.For(p).Stun(p.stun);
                PlayerHooks.ClampStun(p, stun);
            };
        }

        private static void ReleaseHeads(MoreSlugcats.Inspector ins)
        {
            if (ins.headGrabChunk == null) return;
            for (int i = 0; i < ins.headGrabChunk.Length; i++)
            {
                if (!(ins.headGrabChunk[i]?.owner is Player p) || p.AI != null || PlayerHealth.For(p).Dead) continue;
                CreatureBehaviors.For(ins).OnGrab(ins, p)?.Apply(p);
                ins.headGrabChunk[i] = null;
                ins.heads[i].floatGrabDest = ins.AI.HeadGoal(i);
            }
        }

        private static Player TerraPlayer(Room room)
        {
            if (room == null) return null;
            foreach (AbstractCreature ac in room.game.Players)
                if (ac.realizedCreature is Player p && p.AI == null && p.room == room) return p;
            return null;
        }

        private static bool TakeBack<T>(List<T> list, Func<T, PhysicalObject> owner, string killer)
        {
            bool any = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (!(owner(list[i]) is Player p) || p.AI != null) continue;
                PlayerHooks.Devour(p, killer);
                list.RemoveAt(i);
                if (p.collisionLayer == 0) p.ChangeCollisionLayer(1);
                any = true;
            }
            return any;
        }

        private static PhysicalObject.BodyChunkConnection.Type[] Links(Player p)
        {
            if (p == null) return null;
            var r = new PhysicalObject.BodyChunkConnection.Type[p.bodyChunkConnections.Length];
            for (int i = 0; i < r.Length; i++) r[i] = p.bodyChunkConnections[i].type;
            return r;
        }

        private static void Restore(Player p, PhysicalObject.BodyChunkConnection.Type[] links)
        {
            if (p == null || links == null) return;
            for (int i = 0; i < links.Length; i++) p.bodyChunkConnections[i].type = links[i];
        }
    }
}
