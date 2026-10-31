using System.Runtime.CompilerServices;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 自动测试时写入测试日志的雨世界攻击与拾荒者事件。
    internal static class AttackTrace
    {
        private sealed class Held { internal bool On; }
        private static readonly ConditionalWeakTable<DaddyTentacle, Held> Tentacles = new ConditionalWeakTable<DaddyTentacle, Held>();

        internal static void Enable()
        {
            On.DaddyTentacle.Update += (orig, self) =>
            {
                orig(self);
                if (Runner.Game == null) return;
                Held h = Tentacles.GetValue(self, _ => new Held());
                bool on = self.grabChunk?.owner is Player;
                if (on == h.On) return;
                h.On = on;
                Runner.Trace($"trace dll tentacle {(on ? "grabbed" : "released")} player, task {self.task}");
            };
            On.DaddyLongLegs.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                if (Runner.Game != null && other is Player)
                {
                    int holding = 0;
                    foreach (DaddyTentacle t in self.tentacles) if (t.grabChunk?.owner == other) holding++;
                    Runner.Trace($"trace dll body touched player (chunk {myChunk}), tentacles holding {holding}");
                }
                orig(self, other, myChunk, otherChunk);
            };
            On.BigSpider.Jump += (orig, self, dir, vol) =>
            {
                if (Runner.Game != null && Player(self.room) is Player p)
                    Runner.Trace($"trace {self.Template.type} jump: {Vector2.Distance(self.mainBodyChunk.pos, p.mainBodyChunk.pos):0} px from player, dir ({dir.x:0.00},{dir.y:0.00}), mandibles {self.mandiblesCharged:0.00}, stamina {self.jumpStamina:0.00}");
                orig(self, dir, vol);
            };
            On.BigSpider.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                if (Runner.Game != null && other is Player p && self.Consious)
                {
                    float dot = Vector2.Dot((self.mainBodyChunk.pos - self.bodyChunks[1].pos).normalized, (p.bodyChunks[otherChunk].pos - self.mainBodyChunk.pos).normalized);
                    Runner.Trace($"trace {self.Template.type} touched player: chunk {myChunk}, canBite {self.canBite}, mandibles {self.mandiblesCharged:0.00}, facing {dot:0.00}, rel {self.AI.DynamicRelationship(p.abstractCreature).type}, grasp {self.grasps[0]?.grabbed?.GetType().Name}");
                }
                orig(self, other, myChunk, otherChunk);
            };
            On.DropBug.JumpFromCeiling += (orig, self, target, dir) =>
            {
                if (Runner.Game != null && Player(self.room) is Player p)
                    Runner.Trace($"trace dropbug drops from ceiling: {Vector2.Distance(self.mainBodyChunk.pos, p.mainBodyChunk.pos):0} px from player, target {target?.owner?.GetType().Name ?? "pos"}");
                orig(self, target, dir);
            };
            On.DropBug.Collide += (orig, self, other, myChunk, otherChunk) =>
            {
                bool watch = Runner.Game != null && other is Player && self.Consious && (self.jumping || self.attemptBite > 0f);
                bool fromCeiling = self.fromCeilingJump;
                orig(self, other, myChunk, otherChunk);
                if (watch && !self.jumping) Runner.Trace($"trace dropbug attack on player: fromCeiling {fromCeiling}, grabbed {self.grasps[0]?.grabbed is Player}");
            };
            On.Lizard.Bite += (orig, self, chunk) =>
            {
                if (Runner.Game != null && chunk?.owner is Player) Runner.Trace($"trace {self.Template.type} bite on player, swim {self.swim:0.00}, submerged {self.room.PointSubmerged(self.mainBodyChunk.pos)}");
                orig(self, chunk);
            };
            On.SocialEventRecognizer.AddStolenProperty += (orig, self, id) =>
            {
                if (Runner.Game != null) Runner.Trace($"trace stolen property {id}: {new System.Diagnostics.StackTrace(1, false).GetFrame(0)?.GetMethod()?.Name}");
                orig(self, id);
            };
            On.ScavengerOutpost.PlayerTracker.TransGression += (orig, self) =>
            {
                if (Runner.Game != null && self.outpost.worldOutpost != null && !self.hasCommitedTransgression)
                    Runner.Trace($"trace outpost transgression: side {self.playerSide} onOther {self.PlayerOnOtherSide} allowed {self.AllowedToPass} fee {self.outpost.worldOutpost.feePayed} player x {self.player.realizedCreature?.mainBodyChunk.pos.x:0} outpost x {self.outpost.placedObj.pos.x:0}");
                orig(self);
            };
            On.SocialEventRecognizer.ItemOffered += (orig, self, gifter, item, to) =>
            {
                Creature r = orig(self, gifter, item, to);
                if (Runner.Game != null && gifter is Player) Runner.Trace($"trace item offered: {item.abstractPhysicalObject.type} to {r?.Template.type.value ?? "nobody"}");
                return r;
            };
            On.ScavengerOutpost.FeeRecieved += (orig, self, player, item, value) =>
            {
                if (Runner.Game != null) Runner.Trace($"trace outpost fee: {item.type} value {value}");
                orig(self, player, item, value);
            };
            On.DartMaggot.Shoot += (orig, self, pos, dir, by) =>
            {
                if (Runner.Game != null && Player(by?.room) is Player p) Runner.Trace($"trace dart shot by {by.Template.type}, {Vector2.Distance(pos, p.mainBodyChunk.pos):0} px from player");
                orig(self, pos, dir, by);
            };
        }

        private static Player Player(Room room)
        {
            if (room == null) return null;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Player p) return p;
            return null;
        }
    }
}
