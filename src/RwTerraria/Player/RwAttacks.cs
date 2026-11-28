using System;
using System.Collections.Generic;
using RwTerraria.Creatures;

namespace RwTerraria.PlayerSys
{
    // 雨世界生物不经抓取 / Violence 来源的伤害与吞食改走泰拉结算。
    internal static class RwAttacks
    {
        internal static void Enable()
        {
            // 长肢菌：触手抓着时碰到身体即进 eatObjects，此后雨世界必死
            On.DaddyLongLegs.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                orig(self, other, myChunk, otherChunk);
                if (other is Player) TakeBack(self.eatObjects, o => o.chunk.owner, Monsters.Of(self));
            };
            On.DaddyLongLegs.Eat += (orig, self, eu) =>
            {
                TakeBack(self.eatObjects, o => o.chunk.owner, Monsters.Of(self));
                PlayerHooks.Devouring(self, () => orig(self, eu));
            };
            On.MoreSlugcats.StowawayBug.Eat += (orig, self, eu) =>
            {
                TakeBack(self.eatObjects, o => o.chunk.owner, Monsters.Of(self));
                PlayerHooks.Devouring(self, () => orig(self, eu));
            };
            // 利维坦：合嘴夹住即死，随后删除夹住的物体
            On.BigEel.JawsSnap += (orig, self) =>
            {
                Player p = TerraPlayer(self.room);
                PhysicalObject.BodyChunkConnection.Type[] links = Links(p);
                PlayerHooks.Devouring(self, () => orig(self));
                if (TakeBack(self.clampedObjects, o => o.chunk.owner, Monsters.Of(self))) Restore(p, links);
            };
            // 巨大水母：伞心碰到即死，再拖到口边删除
            On.MoreSlugcats.BigJellyFish.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                PlayerHooks.Devouring(self, () => orig(self, other, myChunk, otherChunk));
                TakeBack(self.consumedCreatures, c => c, Monsters.Of(self));
            };
            // 蓝菌：咬够后拖进菌里杀死并删除；死后的身体也不再交出
            On.DaddyCorruption.EatenCreature.Update += (orig, self) =>
            {
                if (self.creature is Player p && !p.isNPC && (self.wait > 12000f || p.dead))
                {
                    PlayerHooks.Devour(p, "DaddyCorruption");
                    self.disableCounter = int.MaxValue;
                    return;
                }
                PlayerHooks.Devouring(self.creature, () => orig(self));
            };

            // 魔王秃鹫獠牙的 Violence 没有来源
            On.KingTusks.Tusk.ShootUpdate += (orig, self, speed) =>
            {
                Vulture v = self.owner.vulture;
                PlayerHooks.As(p => CreatureBehaviors.For(v).OnAttack(v, p, "tusk", false), () => orig(self, speed));
            };
            // 蜘蛛群：附着总质量达到玩家质量即死，这里拦下；伤害另按粘着只数持续结算
            On.Spider.Attached += (orig, self) => PlayerHooks.As(p => null, () => orig(self));
            // 丛林水蛭：stun 超过 60 即死，所以钳住 stun
            On.Leech.Attached += (orig, self) =>
            {
                Player p = self.grasps[0]?.grabbed as Player;
                int stun = p?.stun ?? 0;
                PlayerHooks.As(q => CreatureBehaviors.For(self).OnAttack(self, q, "grab", true), () => orig(self));
                if (p != null) PlayerHooks.ClampStun(p, stun);
            };
            // 喷毒狼蛛飞镖直接写 stun：全长记为泰拉眩晕，雨世界侧仍钳制
            On.DartMaggot.Update += (orig, self, eu) =>
            {
                Player p = self.stuckInChunk?.owner as Player;
                int stun = p?.stun ?? 0;
                orig(self, eu);
                if (p == null) return;
                if (!p.isNPC && p.stun > stun && !PlayerHealth.For(p).Dead) PlayerHold.For(p).Stun(p.stun);
                PlayerHooks.ClampStun(p, stun);
            };
        }

        private static Player TerraPlayer(Room room)
        {
            if (room == null) return null;
            foreach (AbstractCreature ac in room.game.Players)
                if (ac.realizedCreature is Player p && !p.isNPC && p.room == room) return p;
            return null;
        }

        private static bool TakeBack<T>(List<T> list, Func<T, PhysicalObject> owner, string killer)
        {
            bool any = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (!(owner(list[i]) is Player p) || p.isNPC) continue;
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
