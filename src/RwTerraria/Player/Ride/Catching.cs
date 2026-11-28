using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 朋友接食：好感够的蜥蜴和秃鹫预判泰拉玩家扔出的东西的落点去接。
    internal static class Catching
    {
        internal const float JawFrom = 150f, Bite = 18f;
        private const float Reach = 700f, OpenJaw = 70f, SnapReach = 130f, SnackLike = 0.04f, PassReach = 40f, Stroll = 0.7f;
        private const int FromHand = 10, ClaimTicks = 10, PassTicks = 20, Snap = 5;

        private sealed class Claim
        {
            internal Creature By;
            internal float Dist;
            internal int Tick;
        }

        private sealed class State
        {
            internal SocialEventRecognizer.OwnedItemOnGround Target;
            internal int Snacks, Cycle;
        }

        private static readonly GameTable<PhysicalObject, Claim> Claims = new GameTable<PhysicalObject, Claim>();
        private static readonly GameTable<Creature, State> States = new GameTable<Creature, State>();

        internal static bool Busy(Creature c) => States.TryGetValue(c, out State st) && st.Target != null;

        internal static bool Steer(ArtificialIntelligence ai)
        {
            Creature c = ai.creature.realizedCreature;
            if (c?.room == null || c.dead || !c.Consious || Riding.RiderOf(c) != null || Followers.Foe(c) != null) return false;
            State st = States.GetValue(c, _ => new State());
            if (c is Lizard lz && Followers.Leader(c) is Player lp && Eating.Eat(lz, lp)) return true;
            if (st.Target != null && c.grasps[0]?.grabbed == st.Target.item) Take(c, st, null);
            else if (c.grasps[0]?.grabbed is PhysicalObject held && Snack(held) && Followers.Leader(c) is Player p) Crunch(c, st, held, p);
            SocialEventRecognizer.OwnedItemOnGround was = st.Target;
            st.Target = Pick(c);
            if (st.Target == null) return false;
            PhysicalObject item = st.Target.item;
            if (c is Lizard l) CatchAsLizard(l, st, item);
            else
            {
                Followers.Go(c, Followers.Reachable(c, c.room.GetTilePosition(Landing(item))));
                CatchAsVulture((Vulture)c, st, item);
            }
            return true;
        }

        private static SocialEventRecognizer.OwnedItemOnGround Pick(Creature c)
        {
            if (c.grasps[0] != null) return null;
            SocialEventRecognizer.OwnedItemOnGround best = null;
            bool bestFood = false;
            float bestDist = float.MaxValue;
            int now = c.room.game.clock;
            foreach (SocialEventRecognizer.OwnedItemOnGround g in c.room.socialEventRecognizer.ownedItemsOnGround)
            {
                PhysicalObject o = g.item;
                if (!g.active || !(g.owner is Player p) || !TerraPlayers.IsTerra(p) || o.room != c.room || o.slatedForDeletetion || o.grabbedBy.Count > 0) continue;
                bool food = Eats(c, o);
                if (food && Eating.Full(c) || !food && !Snack(o) || !Riding.Befriends(c.abstractCreature, p)) continue;
                float d = Vector2.Distance(Head(c).pos, o.firstChunk.pos);
                if (d > Reach) continue;
                if (Claims.TryGetValue(o, out Claim cl) && cl.By != c && now - cl.Tick <= ClaimTicks && cl.Dist < d) continue;
                if (food == bestFood ? d >= bestDist : bestFood) continue;
                best = g;
                bestFood = food;
                bestDist = d;
            }
            if (best != null)
            {
                Claim cl = Claims.GetValue(best.item, _ => new Claim());
                cl.By = c;
                cl.Dist = bestDist;
                cl.Tick = now;
            }
            return best;
        }

        private static bool Eats(Creature c, PhysicalObject o) => o is Creature food && food.dead && c.Template.CreatureRelationship(food.Template).type == CreatureTemplate.Relationship.Type.Eats;

        private static bool Snack(PhysicalObject o) => o is IPlayerEdible e && e.Edible && !(o is Creature c && !c.dead);

        private static string Name(PhysicalObject o) => o is Creature c ? c.Template.type.value : o.abstractPhysicalObject.type.value;

        private static BodyChunk Head(Creature c) => c is Vulture ? c.bodyChunks[4] : c.mainBodyChunk;

        private static IEnumerable<Vector2> Flight(PhysicalObject o, int ticks)
        {
            Vector2 pos = o.firstChunk.pos, vel = o.firstChunk.vel;
            if (o.firstChunk.ContactPoint.y < 0) yield break;
            for (int i = 0; i < ticks; i++)
            {
                vel.y -= o.gravity;
                vel *= o.airFriction;
                pos += vel;
                if (o.room.GetTile(pos).Solid || o.room.PointSubmerged(pos)) yield break;
                yield return pos;
            }
        }

        private static Vector2 Landing(PhysicalObject o)
        {
            Vector2 last = o.firstChunk.pos;
            foreach (Vector2 p in Flight(o, 120)) last = p;
            return last;
        }

        // 用画出来的头当嘴：蜥蜴的身体块在脖子处
        internal static Vector2 Mouth(Lizard l) => l.graphicsModule is LizardGraphics g ? g.head.pos
            : l.mainBodyChunk.pos + Custom.DirVec(l.bodyChunks[1].pos, l.mainBodyChunk.pos) * l.lizardParams.biteInFront;

        private static void CatchAsLizard(Lizard l, State st, PhysicalObject item)
        {
            BodyChunk chunk = item.firstChunk;
            Vector2 mouth = Mouth(l);
            float d = Vector2.Distance(mouth, chunk.pos) - chunk.rad;
            l.AI.behavior = LizardAI.Behavior.FollowFriend;
            l.JawOpen = Mathf.Max(l.JawOpen, Mathf.InverseLerp(JawFrom, Bite, d));
            if (d < Bite)
            {
                Take(l, st, () =>
                {
                    if (l.tongue != null && l.tongue.Out) l.tongue.Retract();
                    if (!l.Grab(item, 0, chunk.index, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 1f, true, true)) return;
                    l.JawOpen = 0f;
                    l.room.PlaySound(SoundID.Lizard_Jaws_Grab_NPC, l.mainBodyChunk);
                });
                return;
            }
            if (Passes(item, mouth, out Vector2 at, out int k))
            {
                Followers.Go(l, l.abstractCreature.pos);
                l.AI.runSpeed = 0f;
                if (k <= Snap) l.mainBodyChunk.vel += Custom.DirVec(mouth, at) * 2f;
                return;
            }
            Followers.Go(l, Followers.Reachable(l, l.room.GetTilePosition(Landing(item))));
            l.AI.runSpeed = chunk.ContactPoint.y < 0 || chunk.vel.magnitude < 1f ? Stroll : 0f;
            if (d < OpenJaw) l.mainBodyChunk.vel += Custom.DirVec(l.mainBodyChunk.pos, chunk.pos);
        }

        private static bool Passes(PhysicalObject o, Vector2 mouth, out Vector2 at, out int k)
        {
            at = default;
            k = 0;
            float best = PassReach;
            int i = 0;
            foreach (Vector2 p in Flight(o, PassTicks))
            {
                i++;
                float d = Vector2.Distance(p, mouth);
                if (d < best) { best = d; at = p; k = i; }
            }
            return k > 0;
        }

        internal static void Aim(LizardGraphics g)
        {
            if (!States.TryGetValue(g.lizard, out State st) || st.Target == null) return;
            BodyChunk chunk = st.Target.item.firstChunk;
            Lean(g, chunk.pos + chunk.vel * 3f);
        }

        internal static void Lean(LizardGraphics g, Vector2 aim)
        {
            g.lookPos = aim;
            if (Custom.DistLess(g.head.pos, aim, OpenJaw * 2f)) g.head.vel += Custom.DirVec(g.head.pos, aim) * 4f;
        }

        private static void CatchAsVulture(Vulture v, State st, PhysicalObject item)
        {
            BodyChunk head = v.bodyChunks[4], chunk = item.firstChunk;
            float d = Vector2.Distance(head.pos, chunk.pos);
            if (Followers.Leader(v) != null) VultureSteed.Lift(v, d > SnapReach);
            if (d < SnapReach && v.snapFrames == 0 && v.room.VisualContact(head.pos, chunk.pos))
            {
                v.Snap(chunk);
                v.snapFrames = 21;
            }
            if (!v.Snapping) return;
            head.vel += Custom.DirVec(head.pos, chunk.pos) * 3f;
            if (d < head.rad + chunk.rad + 12f)
                Take(v, st, () =>
                {
                    v.Grab(item, 0, chunk.index, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 1f, true, true);
                    v.room.PlaySound(SoundID.Vulture_Grab_NPC, head);
                    v.snapFrames = 0;
                });
        }

        // grab 为 null 时是雨世界自己已叼住；零嘴先撤掉物主记录，免得算成大礼。
        private static void Take(Creature c, State st, System.Action grab)
        {
            SocialEventRecognizer.OwnedItemOnGround g = st.Target;
            PhysicalObject item = g.item;
            bool food = Eats(c, item);
            if (grab != null)
            {
                if (g.age < FromHand && Custom.DistLess(item.firstChunk.pos, g.owner.mainBodyChunk.pos, 60f)) return;
                if (food)
                {
                    g.offeredTo = c;
                    if (c.abstractCreature.abstractAI.RealAI.friendTracker != null) c.abstractCreature.abstractAI.RealAI.friendTracker.giftOfferedToMe = g;
                }
                else g.active = false;
                grab();
                if (c.grasps[0]?.grabbed != item) return;
            }
            st.Target = null;
            if (!food) Crunch(c, st, item, (Player)g.owner);
        }

        private static void Crunch(Creature c, State st, PhysicalObject item, Player p)
        {
            Burst(c, Head(c).pos, ItemSymbol.ColorForItem(item.abstractPhysicalObject.type, 0), 14);
            c.room.PlaySound(SoundID.Slugcat_Eat_Dangle_Fruit, Head(c));
            Items.RwItems.Delete(item);
            int cycle = (c.room.game.session as StoryGameSession)?.saveState.cycleNumber ?? 0;
            if (st.Cycle != cycle) { st.Cycle = cycle; st.Snacks = 0; }
            float k = SnackLike / (1 + st.Snacks++);
            SocialMemory.Relationship rel = c.State.socialMemory.GetOrInitiateRelationship(p.abstractCreature.ID);
            rel.InfluenceLike(k);
            rel.InfluenceTempLike(k * 1.5f);
        }

        private static void Burst(Creature c, Vector2 at, Color color, int n)
        {
            float roomH = WorldSys.FineGrid.For(c.room).Height * 10f;
            Items.TileFeedback fx = Items.TileFeedback.For(c.room);
            Vector2 t = TerraScale.ToTerra(at, roomH);
            for (int i = 0; i < n; i++)
            {
                Items.TerraDust d = fx.NewDustPerfect(t, 4, new Vector2(Random.Range(-2.5f, 2.5f), Random.Range(-3.5f, -0.5f)), 120, color, Random.Range(0.9f, 1.4f));
                d.NoLight = true;
            }
        }
    }
}
