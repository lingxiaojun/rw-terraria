using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 手持的部分物品各保留一个雨世界实体，让雨世界照常识别抓取；手里的实体不画（管虫除外）。
    internal static class HeldRwObject
    {
        private sealed class State { internal PhysicalObject Obj; internal ItemStack Stack; internal bool Held; }
        private static readonly GameTable<Player, State[]> All = new GameTable<Player, State[]>();
        private static readonly GameTable<PhysicalObject, object> Hidden = new GameTable<PhysicalObject, object>();

        internal static PhysicalObject Of(Player p) => All.TryGetValue(p, out State[] s) ? s[0].Obj : null;
        // 联机时别人的面具实体由 Meadow 同步，在其化身的 1 号手里
        internal static VultureMask WornMask(Player p) =>
            All.TryGetValue(p, out State[] s) ? s[1].Obj as VultureMask : TerraBody.Of(p) == null ? p.grasps?[1]?.grabbed as VultureMask : null;
        internal static bool Owns(Player p, PhysicalObject o) => o != null && (o == Of(p) || o == WornMask(p));

        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Update(self);
            };
            // 雨世界画面更新后会把它挪回蛞蝓猫手上，所以之后再摆一次
            On.Player.GraphicsModuleUpdated += (orig, self, actuallyViewed, eu) =>
            {
                orig(self, actuallyViewed, eu);
                if (!All.TryGetValue(self, out State[] states)) return;
                for (int i = 0; i < 2; i++)
                    if (states[i].Held && states[i].Obj != null && states[i].Obj.room == self.room) Place(self, states[i].Obj, i == 1);
            };
            On.RoomCamera.SpriteLeaser.Update += (orig, self, timeStacker, rCam, camPos) =>
            {
                orig(self, timeStacker, rCam, camPos);
                PhysicalObject o = self.drawableObject as PhysicalObject ?? (self.drawableObject as GraphicsModule)?.owner;
                if (o == null) return;
                bool hide = !(o is TubeWorm) && o.grabbedBy.Count > 0 && o.grabbedBy[0].grabber is Player p && Of(p) == o;
                if (hide) Hidden.GetValue(o, _ => null);
                else if (!Hidden.Remove(o)) return;
                foreach (FSprite sp in self.sprites) sp.isVisible = !hide;
            };
            // 泰拉玩家手里的蝇诱花引到的蝠蝇一直跟着，不因怕玩家而逃开
            On.FlyAI.Update += (orig, self) =>
            {
                if (self.lure != null && self.lure.grabbedBy.Count > 0 && self.lure.grabbedBy[0].grabber is Player p && Of(p) == self.lure) self.luredCounter = Mathf.Max(self.luredCounter, 2);
                orig(self);
            };
            On.BigNeedleWormAI.IUseARelationshipTracker_UpdateDynamicRelationship += (orig, self, rel) =>
            {
                CreatureTemplate.Relationship r = orig(self, rel);
                if (!rel.trackerRep.VisualContact || !(rel.trackerRep.representedCreature.realizedCreature is Player p) || TerraBody.Of(p) == null || !CarriesChild(PlayerInventory.For(p))) return r;
                ((NeedleWormAI.NeedleWormTrackState)rel.state).holdingChild = true;
                return new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Attacks, 1f);
            };
            On.SaveState.BringUpToDate += (orig, self, game) =>
            {
                foreach (AbstractCreature ac in game.Players)
                    if (ac.realizedCreature is Player p && All.TryGetValue(p, out State[] states))
                        foreach (State s in states) Remove(s);
                orig(self, game);
            };
        }

        private static bool CarriesChild(PlayerInventory inv)
        {
            return inv.HasInMain(RwItems.NeedleEgg) || inv.Mouse?.Type == RwItems.NeedleEgg;
        }

        private static void Update(Player p)
        {
            if (TerraBody.Of(p) == null) return;
            State[] states = All.GetValue(p, _ => new[] { new State(), new State() });
            PlayerInventory inv = PlayerInventory.For(p);
            bool active = !p.dead && p.room != null && !p.inShortcut;
            ItemStack worn = active && inv.Armor[0]?.Type == RwItems.VultureMask ? inv.Armor[0] : null;
            Update(p, states[1], inv, worn, 1);
            Update(p, states[0], inv, active ? inv.Held : null, 0);
            if (states[0].Obj is global::FlyLure lure && p.room?.fliesRoomAi != null) CatchFly(p, lure);
        }

        private const float CatchReach = 40f;

        // 不经手抓：抓蝠蝇会让手里的蝇诱花实体被松开
        private static void CatchFly(Player p, global::FlyLure lure)
        {
            foreach (Fly fly in p.room.fliesRoomAi.flies)
                if (!fly.dead && !fly.slatedForDeletetion && fly.grabbedBy.Count == 0 && RWCustom.Custom.DistLess(fly.mainBodyChunk.pos, lure.firstChunk.pos, CatchReach))
                {
                    RwItem r = RwItems.For(fly);
                    if (r == null || PlayerInventory.For(p).Add(new ItemStack(r.Type) { Data = RwItems.DataOf(r, fly) }) > 0) return;
                    p.room.PlaySound(SoundID.Slugcat_Pick_Up_Creature, p.mainBodyChunk);
                    RwItems.Delete(fly);
                    return;
                }
        }

        private static void Update(Player p, State s, PlayerInventory inv, ItemStack want, int grasp)
        {
            RwItem r = want?.Base?.Rw;
            if (r == null || (grasp == 0 && !r.HeldEffect)) want = null;
            if (s.Obj != null)
            {
                if (s.Obj.grabbedBy.Exists(g => g.grabber != p))
                {
                    Take(p, inv, s.Stack);
                    s.Obj = null;
                    return;
                }
                if (s.Obj is Creature c && c.dead)
                {
                    Take(p, inv, s.Stack);
                    p.ReleaseGrasp(grasp);
                    s.Obj = null;
                    return;
                }
                else if (want != s.Stack || s.Obj.room != p.room || s.Obj.slatedForDeletetion || (s.Held && s.Obj.grabbedBy.Count == 0)) Remove(s);
                else
                {
                    s.Held = true;
                    Place(p, s.Obj, grasp == 1);
                }
            }
            if (want == null || s.Obj != null) return;
            PhysicalObject o = RwItems.SpawnObject(p.room, r, p.mainBodyChunk.pos, want.Data);
            s.Obj = o;
            s.Stack = want;
            s.Held = false;
            if (!p.Grab(o, grasp, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 0.5f, true, false)) Remove(s);
        }

        private static void Place(Player p, PhysicalObject o, bool worn)
        {
            TerraPlayerState st = TerraPlayerState.For(p);
            Vector2 at = worn
                ? st.Feet + new Vector2(st.Direction * 4f, (TerraScale.PlayerH - 12f) * st.GravDir) * TerraScale.Px
                : st.Feet + new Vector2(st.Direction * 9f, 21f * st.GravDir) * TerraScale.Px;
            foreach (BodyChunk ch in o.bodyChunks)
            {
                ch.HardSetPosition(at);
                ch.vel = Vector2.zero;
            }
            if (o is TubeWorm worm && !worm.tongues[0].Attached) worm.bodyChunks[0].HardSetPosition(at + new Vector2(st.Direction * 5f, 5f * st.GravDir));
        }

        private static void Remove(State s)
        {
            if (s.Obj == null) return;
            RwItems.Delete(s.Obj);
            s.Obj = null;
        }

        internal static PhysicalObject TakeOut(Player p, ItemStack stack, out int grasp)
        {
            grasp = 0;
            State s = All.GetValue(p, _ => new[] { new State(), new State() })[0];
            if (s.Obj == null || s.Stack != stack)
            {
                Remove(s);
                s.Obj = RwItems.SpawnObject(p.room, stack.Base.Rw, p.mainBodyChunk.pos, stack.Data);
                s.Stack = stack;
                Place(p, s.Obj, false);
                if (!p.Grab(s.Obj, grasp, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 0.5f, true, false)) Remove(s);
            }
            PhysicalObject o = s.Obj;
            s.Obj = null;
            if (o == null) return null;
            grasp = System.Array.FindIndex(p.grasps, g => g?.grabbed == o);
            if (grasp >= 0) return o;
            RwItems.Delete(o);
            return null;
        }

        private static void Take(Player p, PlayerInventory inv, ItemStack stack)
        {
            for (int i = 0; i < inv.Slots.Length; i++)
                if (ReferenceEquals(inv.Slots[i], stack))
                {
                    if (--stack.Stack <= 0) inv.Slots[i] = null;
                    return;
                }
            if (ReferenceEquals(inv.Armor[0], stack))
            {
                inv.Armor[0] = null;
                PlayerStats.Invalidate(p);
            }
        }
    }
}
