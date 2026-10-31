using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 右键拾取光标下、交互距离内的雨世界实物与小动物，变成背包物品；优先于进管道。
    // 雨世界身体先真抓住它一 tick 再删，使按“被玩家抓着”判定的偷窃照常生效；宝库每 tick 只抽查一件，这里直接结算。
    internal static class RwPickup
    {
        private const float HoverSlack = 6f, SpearHalf = 20f;
        private static readonly UI.RoomOutline Outline = new UI.RoomOutline();
        internal static int PickedAt = -1;

        private sealed class Held { internal PhysicalObject Obj; internal bool Ticked; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, Held> Holds = new System.Runtime.CompilerServices.ConditionalWeakTable<Player, Held>();

        internal static PhysicalObject Holding(Player p) => Holds.TryGetValue(p, out Held h) ? h.Obj : null;

        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Release(self);
                if (!TerraPlayers.IsLocal(self) || self.room == null || !TerraPlayerState.For(self).DrivenByTerraMovement) return;
                if (!TerraInput.Pressed(TerraAction.Interact) || TerraInput.UiCapturesMouse || PlayerStats.Of(self).CCed) return;
                RoomCamera cam = self.room.game.cameras[0];
                if (cam.room != self.room) return;
                PhysicalObject o = Find(self, TerraInput.MouseRoom(cam));
                if (o != null && Pickup(self, o)) PickedAt = TerraInput.Ticks;
            };
            On.RoomCamera.DrawUpdate += RoomCamera_DrawUpdate;
        }

        /// <summary>这次右键归拾取（本 tick 已捡起，或光标下有可捡的东西），其它右键交互让开。</summary>
        internal static bool TakesRightClick(Player p, Vector2 mouseRoom) => PickedAt == TerraInput.Ticks || Find(p, mouseRoom) != null;

        internal static bool Pickable(PhysicalObject o, Room room)
        {
            if (o.room != room || o.slatedForDeletetion || o.grabbedBy.Count > 0) return false;
            if (o is Creature c && c.inShortcut) return false;
            if (o is PebblesPearl pp && pp.oracle != null && pp.oracle.ID == Oracle.OracleID.SS) return false;
            if (o is Weapon w && (w.mode == Weapon.Mode.Thrown || w.mode == Weapon.Mode.StuckInCreature || w.mode == Weapon.Mode.Carried)) return false;
            return RwItems.For(o) != null;
        }

        internal static PhysicalObject Find(Player p, Vector2 mouseRoom)
        {
            if (p.dead || p.room == null) return null;
            PhysicalObject best = null;
            float bestD = float.MaxValue;
            foreach (var layer in p.room.physicalObjects)
                foreach (PhysicalObject o in layer)
                {
                    if (o == p || !Pickable(o, p.room)) continue;
                    foreach (BodyChunk ch in o.bodyChunks)
                    {
                        Vector2 near = ch.pos;
                        if (o is Weapon w && o is Spear)
                        {
                            Vector2 a = ch.pos - w.rotation * SpearHalf, b = ch.pos + w.rotation * SpearHalf;
                            near = a + (b - a) * Mathf.Clamp01(Vector2.Dot(mouseRoom - a, b - a) / Mathf.Max(1e-4f, (b - a).sqrMagnitude));
                        }
                        float d = Vector2.Distance(near, mouseRoom) - Mathf.Max(ch.rad, 4f);
                        if (d > HoverSlack || d >= bestD || !PipeInteract.InReach(p, p.room.GetTilePosition(near))) continue;
                        best = o;
                        bestD = d;
                    }
                }
            return best;
        }

        internal static bool Pickup(Player p, PhysicalObject o)
        {
            RwItem r = RwItems.For(o);
            if (r == null) return false;
            PlayerInventory inv = PlayerInventory.For(p);
            if (inv.Add(new ItemStack(r.Type) { Data = RwItems.DataOf(r, o) }) > 0) return false;
            if (o is Spear sp && sp.hasHorizontalBeamState) sp.resetHorizontalBeamState();
            if (o.abstractPhysicalObject is AbstractConsumable ac && !ac.isConsumed) ac.Consume();
            p.room.PlaySound(o is Rock ? SoundID.Slugcat_Pick_Up_Rock : o is Spear ? SoundID.Slugcat_Pick_Up_Spear : o is Creature ? SoundID.Slugcat_Pick_Up_Creature : SoundID.Slugcat_Pick_Up_Misc_Inanimate, p.mainBodyChunk);
            Vector2 at = o.firstChunk.pos;
            TreasuryTheft(p, o);
            Held h = Holds.GetValue(p, _ => new Held());
            if (h.Obj != null) RwItems.Delete(h.Obj);
            h.Obj = o;
            h.Ticked = false;
            int free = p.grasps[0] == null || p.grasps[1]?.grabbed == HeldRwObject.WornMask(p) ? 0 : 1;
            if (!p.Grab(o, free, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 0.5f, true, false)) Release(p, true);
            AutoTest.Runner.Trace($"rw pickup {o.abstractPhysicalObject.type} at {at} -> {r.Name} ({r.Type})");
            return true;
        }

        private static void TreasuryTheft(Player p, PhysicalObject o)
        {
            Room room = p.room;
            foreach (UpdatableAndDeletable u in room.updateList)
            {
                if (!(u is ScavengerTreasury t) || !t.property.Remove(o.abstractPhysicalObject)) continue;
                room.socialEventRecognizer.AddStolenProperty(o.abstractPhysicalObject.ID);
                int player = p.playerState.playerNumber;
                CreatureCommunities cc = room.game.session.creatureCommunities;
                foreach (AbstractCreature ac in room.abstractRoom.creatures)
                {
                    if (ac.creatureTemplate.type != CreatureTemplate.Type.Scavenger || ac.realizedCreature == null || !ac.realizedCreature.Consious) continue;
                    float like = cc.LikeOfPlayer(CreatureCommunities.CommunityID.Scavengers, room.world.RegionNumber, player);
                    if (like < 0.9f) cc.InfluenceLikeOfPlayer(CreatureCommunities.CommunityID.Scavengers, room.world.RegionNumber, player, RWCustom.Custom.LerpMap(like, -0.5f, 0.9f, -0.3f, 0f), 0.5f, 0f);
                }
                AutoTest.Runner.Trace($"treasury theft: {o.abstractPhysicalObject.type} {o.abstractPhysicalObject.ID}");
            }
        }

        private static void Release(Player p, bool now = false)
        {
            if (!Holds.TryGetValue(p, out Held h) || h.Obj == null) return;
            if (!now && !h.Ticked) { h.Ticked = true; return; }
            RwItems.Delete(h.Obj);
            h.Obj = null;
        }

        private static void RoomCamera_DrawUpdate(On.RoomCamera.orig_DrawUpdate orig, RoomCamera self, float timeStacker, float timeSpeed)
        {
            orig(self, timeStacker, timeSpeed);
            if (self.cameraNumber != 0 || self.room == null) return;
            Player p = TerraPlayers.Local(self.room);
            PhysicalObject o = p != null && TerraPlayerState.For(p).DrivenByTerraMovement && !TerraInput.UiCapturesMouse
                ? Find(p, TerraInput.MouseRoom(self, timeStacker)) : null;
            Rect? box = null;
            if (o != null)
            {
                Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
                foreach (BodyChunk ch in o.bodyChunks)
                {
                    Vector2 c = Vector2.Lerp(ch.lastPos, ch.pos, timeStacker);
                    float r = Mathf.Max(ch.rad, 5f) + 3f;
                    Vector2 half = o is Spear sp ? sp.rotation * SpearHalf : Vector2.zero;
                    lo = Vector2.Min(lo, Vector2.Min(c - half, c + half) - new Vector2(r, r));
                    hi = Vector2.Max(hi, Vector2.Max(c - half, c + half) + new Vector2(r, r));
                }
                box = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            }
            Outline.Draw(self, box, timeStacker);
        }
    }
}
