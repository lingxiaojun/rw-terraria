using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 手持的提灯、管虫和头盔栏的面具各保留一个雨世界实体，让原版识别抓取；换装、死亡、过管和存档时清理，偷走或手上的管虫死掉时同步扣物品。
    // 背包里有小面条蝇或面条蝇蛋时，母面条蝇照原版“抱着孩子”攻击。
    internal static class HeldRwObject
    {
        private sealed class State { internal PhysicalObject Obj; internal ItemStack Stack; internal bool Held; }
        private static readonly ConditionalWeakTable<Player, State[]> All = new ConditionalWeakTable<Player, State[]>();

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
            foreach (int t in new[] { CritterItems.NeedleWorm, RwItems.NeedleEgg })
                if (inv.HasInMain(t) || inv.Mouse?.Type == t) return true;
            return false;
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
        }

        private static void Update(Player p, State s, PlayerInventory inv, ItemStack want, int grasp)
        {
            RwItem r = want?.Base?.Rw;
            if (r == null || (grasp == 0 && !r.HeldEffect)) want = null;
            if (s.Obj != null)
            {
                if (s.Obj.grabbedBy.Exists(g => g.grabber != p))
                {
                    AutoTest.Runner.Trace($"held {r?.Name ?? s.Obj.abstractPhysicalObject.type.value} snatched by {s.Obj.grabbedBy.Find(g => g.grabber != p).grabber.Template.type}");
                    Take(p, inv, s.Stack);
                    s.Obj = null;
                    return;
                }
                if (s.Obj is Creature c && c.dead && RwItems.For(c)?.Type != r?.Type)
                {
                    AutoTest.Runner.Trace($"held {r?.Name} died");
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
                : st.Feet + new Vector2(st.Direction * (TerraScale.PlayerW * 0.5f + 6f), 18f * st.GravDir) * TerraScale.Px;
            foreach (BodyChunk ch in o.bodyChunks)
            {
                ch.HardSetPosition(at);
                ch.vel = Vector2.zero;
            }
        }

        private static void Remove(State s)
        {
            if (s.Obj == null) return;
            RwItems.Delete(s.Obj);
            s.Obj = null;
        }

        /// <summary>手上这件物品的实体交出去（扔、放下），之后不归手持管；不是手持实物的现放一个进手里。grasp 为它所在的手，放不进返回 null。</summary>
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
