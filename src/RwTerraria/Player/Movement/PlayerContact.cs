using Mono.Cecil.Cil;
using MonoMod.Cil;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 泰拉玩家与生物互相穿过：原版碰撞不推挤，接触回调照常触发，但贴身不改变生物对玩家的态度。
    internal static class PlayerContact
    {
        private delegate void Push(Room room, int layer, int a, int b, ref Vector2 pushA, ref Vector2 pushB);

        internal static void Enable()
        {
            IL.Room.Update += il =>
            {
                var c = new ILCursor(il);
                int layer = -1, a = -1, b = -1, pushA = -1, pushB = -1;
                bool found = c.TryGotoNext(MoveType.After,
                        i => i.MatchDiv(), i => i.MatchStloc(out _), i => i.MatchDup(),
                        i => i.MatchLdloc(out _), i => i.MatchLdloc(out _), i => i.MatchSub(), i => i.MatchLdloc(out _), i => i.MatchMul(),
                        i => i.MatchCall<Vector2>("op_Multiply"), i => i.MatchStloc(out pushA))
                    && c.TryGotoNext(MoveType.After, i => i.MatchCall<Vector2>("op_Multiply"), i => i.MatchStloc(out pushB))
                    && c.Clone().TryGotoNext(
                        i => i.MatchLdfld<Room>("physicalObjects"), i => i.MatchLdloc(out layer), i => i.MatchLdelemRef(), i => i.MatchLdloc(out a), i => i.MatchCallvirt(out _),
                        i => i.MatchLdarg(0), i => i.MatchLdfld<Room>("physicalObjects"), i => i.MatchLdloc(out _), i => i.MatchLdelemRef(), i => i.MatchLdloc(out b), i => i.MatchCallvirt(out _),
                        i => i.MatchLdloc(out _), i => i.MatchLdloc(out _), i => i.MatchCallvirt<PhysicalObject>("Collide"));
                if (!found) { Log.Warn("PlayerContact: Room.Update collision pass not found"); return; }
                c.Emit(OpCodes.Ldarg_0);
                c.Emit(OpCodes.Ldloc, il.Body.Variables[layer]);
                c.Emit(OpCodes.Ldloc, il.Body.Variables[a]);
                c.Emit(OpCodes.Ldloc, il.Body.Variables[b]);
                c.Emit(OpCodes.Ldloca, il.Body.Variables[pushA]);
                c.Emit(OpCodes.Ldloca, il.Body.Variables[pushB]);
                c.EmitDelegate<Push>(NoPush);
                int n = 0;
                while (c.TryGotoNext(i => i.MatchCallvirt<PhysicalObject>("Collide")))
                {
                    c.Remove();
                    c.EmitDelegate<System.Action<PhysicalObject, PhysicalObject, int, int>>(Touch);
                    n++;
                }
                if (n != 2) Log.Warn($"PlayerContact: expected 2 Collide calls in Room.Update, replaced {n}");
            };
        }

        private static void NoPush(Room room, int layer, int a, int b, ref Vector2 pushA, ref Vector2 pushB)
        {
            var list = room.physicalObjects[layer];
            if (list[a] is Creature ca && TerraPlayers.IsTerra(ca) || list[b] is Creature cb && TerraPlayers.IsTerra(cb))
                pushA = pushB = Vector2.zero;
        }

        // 穿身而过时会持续接触，碰撞带来的态度变化（拾荒者被撞次数、蜥蜴临时好感、大蜘蛛习惯度、月亮烦躁值）调用后还原
        private static void Touch(PhysicalObject self, PhysicalObject other, int mine, int theirs)
        {
            if (!(other is Creature p && TerraPlayers.IsTerra(p)) || self is Creature s && TerraPlayers.IsTerra(s))
            {
                self.Collide(other, mine, theirs);
                return;
            }
            Creature me = self as Creature;
            // 生物第一次碰到玩家时才建立对玩家的记录，所以调用后要重新取
            RelationshipTracker.TrackedCreatureState Track() => me?.abstractCreature.abstractAI?.RealAI?.tracker?.RepresentationForObject(p, false)?.dynamicRelationship?.state;
            var state = Track();
            SocialMemory memory = me is Lizard ? me.abstractCreature.state.socialMemory : null;
            var moon = (self as Oracle)?.oracleBehavior as SLOracleBehaviorHasMark;
            int bumped = (state as ScavengerAI.ScavengerTrackState)?.bumpedByThisCreature ?? 0, used = (state as BigSpiderAI.SpiderTrackState)?.accustomed ?? 0, annoyed = moon?.playerAnnoyingCounter ?? 0;
            float like = memory?.GetTempLike(p.abstractCreature.ID) ?? 0f;
            self.Collide(other, mine, theirs);
            state = Track();
            if (state is ScavengerAI.ScavengerTrackState scav) scav.bumpedByThisCreature = bumped;
            if (state is BigSpiderAI.SpiderTrackState spider) spider.accustomed = used;
            if (memory?.GetRelationship(p.abstractCreature.ID) is SocialMemory.Relationship r) r.tempLike = like;
            if (moon != null) moon.playerAnnoyingCounter = annoyed;
        }
    }
}
