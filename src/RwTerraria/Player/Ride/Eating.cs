using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 跟随的蜥蜴吃尸体：放在地上一口吃掉一块（叼着会被拽进嘴里挡住）。
    internal static class Eating
    {
        private const int Period = 40, Shake = 16, FullTicks = 1200, Compact = 3;
        private const float Leash = 400f, Reach = 45f, Stroll = 0.6f;

        // Folded 要先在画面上按吃之前的位置认清哪些贴图属于它，才能收。
        private sealed class Gone
        {
            internal bool[] Eaten, Folded;
            internal bool Pending;
            internal int Meat;
            internal float[] Mass;
            internal int[] SpriteOwner;
            internal int[][] VertexOwner;
            // 用来认出画法没重设的方向
            internal Vector2[] Scale, Written;
        }

        private sealed class State
        {
            internal int Tick, Bites, FullUntil;
            internal Creature Meal;
        }

        private static readonly GameTable<Creature, Gone> Gones = new GameTable<Creature, Gone>();
        private static readonly GameTable<Creature, State> States = new GameTable<Creature, State>();

        internal static void Enable()
        {
            On.RoomCamera.SpriteLeaser.Update += (orig, self, timeStacker, rCam, camPos) =>
            {
                orig(self, timeStacker, rCam, camPos);
                if (self.drawableObject is GraphicsModule g && g.owner is Creature c && Gones.TryGetValue(c, out Gone gone)) Hide(self, rCam, c, gone, timeStacker, camPos);
            };
            // 咬着不叼起：雨世界叼东西会把那一块拽进嘴里挡住、重的扯断脱口、叼回巢
            On.Lizard.CarryObject += (orig, self, eu) =>
            {
                if (!(States.TryGetValue(self, out State st) && st.Meal != null && self.grasps[0]?.grabbed == st.Meal)) orig(self, eu);
            };
            On.Creature.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (Gones.TryGetValue(self, out Gone gone)) Fold(self, gone);
            };
        }

        internal static bool Bitten(Creature c) => Gones.TryGetValue(c, out Gone g) && System.Array.IndexOf(g.Eaten, true) >= 0;

        internal static bool Full(Creature c) => States.TryGetValue(c, out State st) && c.room.game.clock < st.FullUntil;

        internal static void Drop(Creature c)
        {
            if (!States.TryGetValue(c, out State st) || st.Meal == null) return;
            if (c.grasps[0]?.grabbed == st.Meal) c.ReleaseGrasp(0);
            Stop(st);
        }

        internal static bool Eat(Lizard l, Player p)
        {
            State st = States.GetValue(l, _ => new State());
            if (st.Meal == null && Full(l))
            {
                if (l.grasps[0]?.grabbed is Creature c && c.dead) l.ReleaseGrasp(0);
                return false;
            }
            if (l.grasps[0]?.grabbed is Creature held && held.dead) st.Meal = held;
            Creature food = st.Meal;
            if (food == null || food.slatedForDeletetion || food.room != l.room || !food.dead)
            {
                Stop(st);
                return false;
            }
            if (Followers.Foe(l) != null || !Custom.DistLess(l.mainBodyChunk.pos, p.mainBodyChunk.pos, Leash) || p.room != l.room)
            {
                if (l.grasps[0]?.grabbed == food) l.ReleaseGrasp(0);
                Stop(st);
                return false;
            }
            BodyChunk head = l.bodyChunks[0];
            Vector2 mouth = l.graphicsModule is LizardGraphics lg ? lg.head.pos : head.pos;
            int end = End(food, mouth);
            BodyChunk bit = food.bodyChunks[end];
            bool swallow = food.TotalMass <= l.TotalMass * 0.4f;
            l.AI.behavior = LizardAI.Behavior.FollowFriend;
            if (l.grasps[0]?.grabbed != food && !Custom.DistLess(mouth, bit.pos, Reach + bit.rad))
            {
                Followers.Go(l, Followers.Reachable(l, l.room.GetTilePosition(bit.pos)));
                l.AI.runSpeed = Stroll;
                head.vel += Custom.DirVec(head.pos, bit.pos) * 0.5f;
                st.Tick = 0;
                return true;
            }
            Followers.Go(l, l.abstractCreature.pos);
            l.AI.runSpeed = 0f;
            if (l.grasps[0]?.grabbed != food || l.grasps[0].chunkGrabbed != end)
                l.Grab(food, 0, end, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 1f, true, true);
            GoneOf(food);
            head.vel += Vector2.ClampMagnitude(bit.pos + Custom.DirVec(bit.pos, l.bodyChunks[1].pos) * bit.rad - mouth, 10f) * 0.15f;
            int t = ++st.Tick % Period;
            if (t > 0 && t < Shake)
            {
                Vector2 side = Custom.PerpendicularVector(Custom.DirVec(l.bodyChunks[1].pos, head.pos)) * (t % 8 < 4 ? 1f : -1f);
                head.vel += side * 2.5f + (swallow ? Vector2.up * 0.3f : Custom.DirVec(bit.pos, l.bodyChunks[1].pos) * 1.2f);
                l.JawOpen = swallow ? 0.3f : 0.6f;
                return true;
            }
            if (t != 0) return true;
            Drip(l, bit);
            l.JawOpen = 0f;
            if (swallow) head.vel += Vector2.up * 3f;
            else
            {
                l.mainBodyChunk.vel += Custom.DirVec(bit.pos, l.bodyChunks[1].pos) * 3f;
                bit.vel += Custom.DirVec(bit.pos, head.pos) * 3f;
                Shed(food, bit, Custom.DirVec(l.bodyChunks[1].pos, head.pos));
            }
            l.room.PlaySound(swallow ? SoundID.Slugcat_Eat_Meat_B : SoundID.Lizard_Jaws_Bite_Do_Damage, head, false, 0.8f, swallow ? 0.8f : 1f);
            int left = Remove(food, end);
            st.Bites++;
            if (left == 0)
            {
                Items.RwItems.Delete(food);
                Done(l, st);
                return false;
            }
            if (!swallow && food.bodyChunks.Length > Compact && st.Bites >= Mathf.CeilToInt(food.bodyChunks.Length / 2f))
            {
                l.ReleaseGrasp(0);
                Done(l, st);
                return false;
            }
            return true;
        }

        private static void Stop(State st)
        {
            st.Tick = st.Bites = 0;
            st.Meal = null;
        }

        private static void Done(Lizard l, State st)
        {
            Stop(st);
            st.FullUntil = l.room.game.clock + FullTicks;
        }

        private static void Shed(Creature food, BodyChunk bit, Vector2 up)
        {
            if (!(food is Centipede c) || !c.CentiState.shells[bit.index] || !(c.graphicsModule is CentipedeGraphics g)) return;
            c.CentiState.shells[bit.index] = false;
            c.room.AddObject(new CentipedeShell(bit.pos, (up + Custom.RNV() * 0.5f) * Random.Range(4f, 8f), g.hue, g.saturation, bit.rad * 1.8f / 14f * 1.2f, bit.rad * 1.3f / 11f * 1.2f));
            c.room.PlaySound(SoundID.Red_Centipede_Shield_Falloff, bit);
        }

        private static void Drip(Lizard l, BodyChunk at)
        {
            for (int i = Random.Range(2, 5); i >= 0; i--)
                l.room.AddObject(new WaterDrip(at.pos + Custom.RNV() * at.rad * Random.value, Custom.RNV() * 5f * Random.value + Vector2.up * 3f * Random.value, false));
        }

        private static bool IsEaten(Creature food, int i) => Gones.TryGetValue(food, out Gone g) && g.Eaten[i];

        // 免得从中间吃断
        private static int End(Creature food, Vector2 mouth)
        {
            int lo = -1, hi = -1, best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < food.bodyChunks.Length; i++)
                if (!IsEaten(food, i))
                {
                    if (lo < 0) lo = i;
                    hi = i;
                }
            for (int i = lo; i <= hi; i++)
            {
                if (IsEaten(food, i)) continue;
                int links = 0;
                foreach (PhysicalObject.BodyChunkConnection bc in food.bodyChunkConnections)
                    if (bc.type != PhysicalObject.BodyChunkConnection.Type.Push
                        && ((bc.chunk1.index == i && !IsEaten(food, bc.chunk2.index)) || (bc.chunk2.index == i && !IsEaten(food, bc.chunk1.index)))) links++;
                float score = links * 1e6f + (i == lo || i == hi ? 0f : 1e5f) + Vector2.Distance(food.bodyChunks[i].pos, mouth);
                if (score < bestScore) { best = i; bestScore = score; }
            }
            return best;
        }

        private static Gone GoneOf(Creature food)
        {
            int n = food.bodyChunks.Length;
            return Gones.GetValue(food, _ =>
            {
                var g = new Gone { Eaten = new bool[n], Folded = new bool[n], Mass = new float[n], Meat = food.State.meatLeft };
                for (int i = 0; i < n; i++) g.Mass[i] = food.bodyChunks[i].mass;
                return g;
            });
        }

        private static int Remove(Creature food, int chunk)
        {
            Gone g = GoneOf(food);
            g.Eaten[chunk] = true;
            g.Pending = true;
            food.bodyChunks[chunk].mass = 0.01f;
            food.bodyChunks[chunk].collideWithObjects = false;
            int left = 0;
            foreach (bool x in g.Eaten) if (!x) left++;
            food.State.meatLeft = Mathf.CeilToInt(g.Meat * Kept(g));
            return left;
        }

        private static float Kept(Gone g)
        {
            float rest = 0f, all = 0f;
            for (int i = 0; i < g.Mass.Length; i++)
            {
                all += g.Mass[i];
                if (!g.Eaten[i]) rest += g.Mass[i];
            }
            return rest / all;
        }

        private static int NearestKept(Creature c, Gone g, Vector2 to)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < c.bodyChunks.Length; i++)
            {
                float d = (c.bodyChunks[i].pos - to).sqrMagnitude;
                if (!g.Eaten[i] && d < bestD) { best = i; bestD = d; }
            }
            return best;
        }

        // 收好的块每拍贴在最近的剩余块上：画法照常经过它时，身体就短了
        private static void Fold(Creature c, Gone g)
        {
            for (int i = 0; i < g.Folded.Length; i++)
            {
                if (!g.Folded[i]) continue;
                int k = NearestKept(c, g, c.bodyChunks[i].pos);
                if (k < 0) return;
                c.bodyChunks[i].pos = c.bodyChunks[k].pos;
                c.bodyChunks[i].lastPos = c.bodyChunks[k].lastPos;
                c.bodyChunks[i].vel = c.bodyChunks[k].vel;
            }
        }

        private static void Hide(RoomCamera.SpriteLeaser s, RoomCamera rCam, Creature c, Gone g, float timeStacker, Vector2 camPos)
        {
            FContainer front = rCam.ReturnFContainer("Foreground");
            foreach (FSprite sp in s.sprites)
                if (sp.container != front) front.AddChild(sp);
            int n = c.bodyChunks.Length;
            var at = new Vector2[n];
            for (int i = 0; i < n; i++) at[i] = Vector2.Lerp(c.bodyChunks[i].lastPos, c.bodyChunks[i].pos, timeStacker) - camPos;
            if (n < Compact)
            {
                Shrink(s, g, at);
                return;
            }
            if (g.SpriteOwner == null || g.SpriteOwner.Length != s.sprites.Length)
            {
                g.SpriteOwner = new int[s.sprites.Length];
                g.VertexOwner = new int[s.sprites.Length][];
                for (int i = 0; i < s.sprites.Length; i++) g.SpriteOwner[i] = -1;
                g.Pending = true;
            }
            if (g.Pending) Assign(s, g, at);
            for (int j = 0; j < s.sprites.Length; j++)
            {
                FSprite sp = s.sprites[j];
                Vector2 o = new Vector2(sp.x, sp.y);
                int[] owners = g.VertexOwner[j];
                if (owners == null)
                {
                    if (g.SpriteOwner[j] >= 0 && g.Folded[g.SpriteOwner[j]]) sp.isVisible = false;
                    continue;
                }
                for (int i = 0; i < owners.Length; i++)
                {
                    if (owners[i] < 0 || !g.Folded[owners[i]]) continue;
                    if (sp is TriangleMesh tm) tm.MoveVertice(i, at[owners[i]] - o);
                    else ((CustomFSprite)sp).MoveVertice(i, at[owners[i]] - o);
                }
            }
        }

        private static void Shrink(RoomCamera.SpriteLeaser s, Gone g, Vector2[] at)
        {
            float f = Mathf.Sqrt(Kept(g));
            if (f >= 1f) return;
            Vector2 center = Vector2.zero;
            int kept = 0;
            for (int i = 0; i < at.Length; i++)
                if (!g.Eaten[i]) { center += at[i]; kept++; }
            center /= Mathf.Max(1, kept);
            if (g.Scale == null || g.Scale.Length != s.sprites.Length)
            {
                g.Scale = new Vector2[s.sprites.Length];
                g.Written = new Vector2[s.sprites.Length];
            }
            for (int j = 0; j < s.sprites.Length; j++)
            {
                FSprite sp = s.sprites[j];
                Vector2 o = new Vector2(sp.x, sp.y);
                Vector2[] verts = sp is TriangleMesh m ? m.vertices : sp is CustomFSprite cf ? cf.vertices : null;
                if (verts != null)
                {
                    for (int i = 0; i < verts.Length; i++)
                    {
                        Vector2 v = center + (verts[i] + o - center) * f - o;
                        if (sp is TriangleMesh tm) tm.MoveVertice(i, v);
                        else ((CustomFSprite)sp).MoveVertice(i, v);
                    }
                    continue;
                }
                // 两个方向分开认：画法可能每帧只重设其中一个
                if (sp.scaleX != g.Written[j].x) g.Scale[j].x = sp.scaleX;
                if (sp.scaleY != g.Written[j].y) g.Scale[j].y = sp.scaleY;
                g.Written[j] = g.Scale[j] * f;
                sp.scaleX = g.Written[j].x;
                sp.scaleY = g.Written[j].y;
                sp.SetPosition(center + (o - center) * f);
            }
        }

        private static void Assign(RoomCamera.SpriteLeaser s, Gone g, Vector2[] at)
        {
            int Owner(Vector2 p)
            {
                int best = -1;
                float bestD = float.MaxValue;
                for (int i = 0; i < at.Length; i++)
                {
                    float d = (at[i] - p).sqrMagnitude;
                    if (!g.Folded[i] && d < bestD) { best = i; bestD = d; }
                }
                return best;
            }
            bool Keep(int k) => k >= 0 && g.Folded[k];
            for (int j = 0; j < s.sprites.Length; j++)
            {
                FSprite sp = s.sprites[j];
                Vector2 o = new Vector2(sp.x, sp.y);
                Vector2[] verts = sp is TriangleMesh m ? m.vertices : sp is CustomFSprite cf ? cf.vertices : null;
                if (verts == null)
                {
                    if (!Keep(g.SpriteOwner[j])) g.SpriteOwner[j] = Owner(o);
                    continue;
                }
                if (g.VertexOwner[j] == null || g.VertexOwner[j].Length != verts.Length)
                {
                    g.VertexOwner[j] = new int[verts.Length];
                    for (int i = 0; i < verts.Length; i++) g.VertexOwner[j][i] = -1;
                }
                for (int i = 0; i < verts.Length; i++)
                    if (!Keep(g.VertexOwner[j][i])) g.VertexOwner[j][i] = Owner(verts[i] + o);
            }
            Creature c = (Creature)((GraphicsModule)s.drawableObject).owner;
            for (int i = 0; i < g.Eaten.Length; i++)
            {
                if (!g.Eaten[i] || g.Folded[i]) continue;
                g.Folded[i] = true;
                foreach (PhysicalObject.BodyChunkConnection bc in c.bodyChunkConnections)
                    if (bc.chunk1.index == i || bc.chunk2.index == i) bc.active = false;
            }
            g.Pending = false;
        }
    }
}
