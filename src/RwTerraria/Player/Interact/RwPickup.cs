using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 右键拾取雨世界实物进背包；先真抓住一 tick 再删，按"被玩家抓着"判定的偷窃才会生效。
    internal static class RwPickup
    {
        private const float HoverSlack = 6f, SpearHalf = 20f;
        private const int DropCooldownTicks = 400, RealCap = 200;
        private static readonly UI.RoomOutline Outline = new UI.RoomOutline();
        internal static int PickedAt = -1;

        private sealed class Held { internal PhysicalObject Obj; internal bool Ticked; internal HashSet<PhysicalObject> Touching = new HashSet<PhysicalObject>(); internal readonly Dictionary<PhysicalObject, int> DroppedUntil = new Dictionary<PhysicalObject, int>(); }
        private static readonly GameTable<Player, Held> Holds = new GameTable<Player, Held>();

        internal static PhysicalObject Holding(Player p) => Holds.TryGetValue(p, out Held h) ? h.Obj : null;

        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                Release(self);
                if (!TerraPlayers.IsLocal(self) || self.room == null || !TerraPlayerState.For(self).DrivenByTerraMovement) return;
                WalkOver(self);
                if (self.room.game.clock % 40 == 0)
                {
                    CritterItems.Spoil(PlayerInventory.For(self));
                    Fold(self.room);
                }
                PlayerStats st = PlayerStats.Of(self);
                if (!TerraInput.Pressed(TerraAction.Interact) || TerraInput.UiCapturesMouse || !st.CanInteract || st.CCed) return;
                RoomCamera cam = self.room.game.cameras[0];
                if (cam.room != self.room) return;
                Vector2 mouse = TerraInput.MouseRoom(cam);
                if (City.Shop.Take(self, mouse) || Find(self, mouse) is PhysicalObject o && Pickup(self, o) || Tribes.PupCarry.Click(self, mouse)) PickedAt = TerraInput.Ticks;
            };
            On.RoomCamera.DrawUpdate += RoomCamera_DrawUpdate;
            On.SporePlant.Update += (orig, self, eu) =>
            {
                float before = (float)Angry.GetValue(self);
                orig(self, eu);
                float after = (float)Angry.GetValue(self);
                if (after > before && self.grabbedBy.Count == 0 && !self.deployOnCollision && !self.Swarming && TerraNear(self))
                    Angry.SetValue(self, before + (after - before) / 2f);
            };
        }

        private static readonly System.Reflection.FieldInfo Angry = typeof(global::SporePlant).GetField("angry", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static bool TerraNear(global::SporePlant sp)
        {
            foreach (AbstractCreature ac in sp.room.game.Players)
                if (ac.realizedCreature is Player p && p.room == sp.room && TerraBody.Of(p) != null && RWCustom.Custom.DistLess(p.mainBodyChunk.pos, sp.firstChunk.pos, 400f)) return true;
            return false;
        }

        internal static bool TakesRightClick(Player p, Vector2 mouseRoom) => PickedAt == TerraInput.Ticks || Find(p, mouseRoom) != null || Tribes.PupCarry.Target(p, mouseRoom) != null || City.Shop.Takes(p, mouseRoom);

        internal static bool Pickable(PhysicalObject o, Room room) => Free(o, room) && RwItems.For(o) != null && !City.CityDecor.IsWare(room, o);

        private static bool Free(PhysicalObject o, Room room)
        {
            if (o.room != room || o.slatedForDeletetion || o.grabbedBy.Count > 0 || Items.ThrownObject.Flying(o)) return false;
            if (o is Creature c && c.inShortcut) return false;
            return !(o is Weapon w && (w.mode == Weapon.Mode.Thrown || w.mode == Weapon.Mode.StuckInCreature || w.mode == Weapon.Mode.Carried || w.mode == Weapon.Mode.OnBack));
        }

        private static bool Counted(PhysicalObject o, Room room) =>
            !o.slatedForDeletetion && (o is Creature c ? c.dead : RwItems.For(o) != null) && Loose(o) && !ScavProperty(room, o) && !City.CityDecor.IsWare(room, o);

        /// <summary>房间里散放的实物离上限还差几个；实物两两碰撞，耗时随数量平方涨。</summary>
        internal static int RealRoom(Room room)
        {
            int n = RealCap;
            foreach (var layer in room.physicalObjects)
                foreach (PhysicalObject o in layer)
                    if (Counted(o, room)) n--;
            return n;
        }

        private static void Fold(Room room)
        {
            int over = -RealRoom(room);
            if (over <= 0 || !Online.OnlineModule.OwnsRoom(room)) return;
            float roomH = WorldSys.FineGrid.For(room).Height * 10f;
            int folded = 0;
            foreach (var layer in room.physicalObjects)
                foreach (PhysicalObject o in layer)
                {
                    if (folded == over) break;
                    if (!Counted(o, room) || !Free(o, room) || o.firstChunk.vel.sqrMagnitude > 1f) continue;
                    if (RwItems.For(o) is RwItem r) WorldItem.Restore(room, TerraScale.ToTerra(o.firstChunk.pos, roomH) - new Vector2(8f, 8f), r.Type, 1, 0, RwItems.DataOf(r, o));
                    RwItems.Delete(o);
                    folded++;
                }
        }

        private static void WalkOver(Player p)
        {
            Held h = Holds.GetValue(p, _ => new Held());
            var now = new HashSet<PhysicalObject>();
            if (PlayerStats.Of(p).CanInteract)
            {
                TerraPlayerState s = TerraPlayerState.For(p);
                Rect box = new Rect(s.Feet.x - s.HitboxW * 0.5f, s.Feet.y, s.HitboxW, s.HitboxH);
                foreach (var layer in p.room.physicalObjects)
                    foreach (PhysicalObject o in layer)
                        if (!(o is Creature) && Touches(o, box) && RwItems.For(o) != null) now.Add(o);
            }
            int clock = p.room.game.clock;
            if (h.DroppedUntil.Count > 0)
                foreach (PhysicalObject o in new List<PhysicalObject>(h.DroppedUntil.Keys))
                    if (clock >= h.DroppedUntil[o] || o.slatedForDeletetion) h.DroppedUntil.Remove(o);
            foreach (PhysicalObject o in now)
                if (!h.Touching.Contains(o) && !h.DroppedUntil.ContainsKey(o) && Loose(o) && Pickable(o, p.room) && !ScavProperty(p.room, o) && UnderAutoCap(p, o) && Pickup(p, o)) PickedAt = TerraInput.Ticks;
            h.Touching = now;
        }

        internal static void JustDropped(Player p, PhysicalObject o)
        {
            Held h = Holds.GetValue(p, _ => new Held());
            h.Touching.Add(o);
            h.DroppedUntil[o] = p.room.game.clock + DropCooldownTicks;
        }

        private static bool Loose(PhysicalObject o)
        {
            if (City.CityDecor.IsHung(o.room, o)) return false;
            if (o.abstractPhysicalObject is AbstractConsumable c && !c.isConsumed) return false;
            if (o is OracleSwarmer || o is Weapon w && w.mode == Weapon.Mode.StuckInWall) return false;
            return !(o is ScavengerBomb b && b.ignited) && !(o is global::ExplosiveSpear e && e.Ignited) && !(o is FlareBomb f && f.burning > 0f)
                && !(o is FirecrackerPlant k && k.fuseCounter > 0);
        }

        private static bool Touches(PhysicalObject o, Rect box)
        {
            foreach (BodyChunk ch in o.bodyChunks)
            {
                Vector2 half = o is Spear sp ? sp.rotation * SpearHalf : Vector2.zero;
                for (float t = -1f; t <= 1f; t += 0.5f)
                {
                    Vector2 c = ch.pos + half * t;
                    float r = Mathf.Max(ch.rad, 4f), dx = c.x - Mathf.Clamp(c.x, box.xMin, box.xMax), dy = c.y - Mathf.Clamp(c.y, box.yMin, box.yMax);
                    if (dx * dx + dy * dy <= r * r) return true;
                }
            }
            return false;
        }

        private static bool ScavProperty(Room room, PhysicalObject o)
        {
            foreach (UpdatableAndDeletable u in room.updateList)
                if (u is ScavengerTreasury t && t.property.Contains(o.abstractPhysicalObject)
                    || u is ScavengerOutpost op && op.outPostProperty.Contains(o.abstractPhysicalObject)) return true;
            return false;
        }

        private static bool UnderAutoCap(Player p, PhysicalObject o)
        {
            RwItem r = RwItems.For(o);
            PlayerInventory inv = PlayerInventory.For(p);
            int n = inv.Mouse?.Type == r.Type ? inv.Mouse.Stack : 0;
            foreach (ItemStack s in inv.Slots)
                if (s?.Type == r.Type) n += s.Stack;
            return n < r.AutoPickup;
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
            TreasuryTheft(p, o);
            Held h = Holds.GetValue(p, _ => new Held());
            if (h.Obj != null) RwItems.Delete(h.Obj);
            h.Obj = o;
            h.Ticked = false;
            int free = p.grasps[0] == null || p.grasps[1]?.grabbed == HeldRwObject.WornMask(p) ? 0 : 1;
            if (!p.Grab(o, free, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 0.5f, true, false)) Release(p, true);
            return true;
        }

        private static void TreasuryTheft(Player p, PhysicalObject o)
        {
            foreach (UpdatableAndDeletable u in p.room.updateList)
                if (u is ScavengerTreasury t && t.property.Remove(o.abstractPhysicalObject)) Theft(p, o);
        }

        internal static void Theft(Player p, PhysicalObject o)
        {
            Room room = p.room;
            if (p.scavengerImmunity > 0 && Bosses.LcKing.LcKingBoss.Route(room.game) == Bosses.LcKing.LcKingBoss.Fear) return;
            room.socialEventRecognizer.AddStolenProperty(o.abstractPhysicalObject.ID);
            City.Settlement.Theft(room.game);
            int player = p.playerState.playerNumber;
            CreatureCommunities cc = room.game.session.creatureCommunities;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                if (ac.creatureTemplate.type != CreatureTemplate.Type.Scavenger || ac.realizedCreature == null || !ac.realizedCreature.Consious) continue;
                float like = cc.LikeOfPlayer(CreatureCommunities.CommunityID.Scavengers, room.world.RegionNumber, player);
                if (like < 0.9f) cc.InfluenceLikeOfPlayer(CreatureCommunities.CommunityID.Scavengers, room.world.RegionNumber, player, RWCustom.Custom.LerpMap(like, -0.5f, 0.9f, -0.3f, 0f), 0.5f, 0f);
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
            Rect? box = null;
            if (p != null && TerraPlayerState.For(p).DrivenByTerraMovement && !TerraInput.UiCapturesMouse)
            {
                Vector2 mouse = TerraInput.MouseRoom(self);
                box = City.Shop.HoverBox(p, mouse) ?? ((Find(p, mouse) ?? Tribes.PupCarry.Target(p, mouse)) is PhysicalObject o ? Box(o, timeStacker) : (Rect?)null);
            }
            Outline.Draw(self, box, timeStacker);
        }

        internal static Rect Box(PhysicalObject o, float timeStacker)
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
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }
    }
}
