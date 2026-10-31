using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 物品、换房、雨世界物件拾取、生命上限、晶塔与陨石的自动测试步骤。
    internal static class WorldFeatureSteps
    {
        internal static void Register()
        {
            // giveItem item stack [select]：加进背包，select 时放进快捷栏并选中
            Steps.Register("giveItem", a =>
            {
                Player p = Runner.Player;
                PlayerInventory inv = PlayerInventory.For(p);
                int item = a.Int("item", 0), stack = a.Int("stack", 1);
                if (a.Bool("select")) Select(inv, item, stack);
                else inv.Add(item, stack);
                Runner.Write($"giveItem {item} x{stack}: have {Steps.CountItem(inv, item)}");
                return () => true;
            });

            // gotoRoom room|crystal|fruit near：换房到 room（crystal 时去首颗未取生命水晶的房间，fruit 时去首株已结果的生命果房间），站到 near 格附近
            Steps.Register("gotoRoom", a =>
            {
                Player p = Runner.Player;
                string target = a.Str("room", null);
                if (a.Bool("crystal"))
                    foreach (string r in LifeCrystals.Rooms(p.room.world))
                        if (!LifeCrystals.Taken(p.room.game, r)) { target = r; break; }
                if (a.Bool("fruit"))
                    foreach (string r in LifeFruits.Rooms(p.room.world))
                        if (LifeFruits.Ripe(p.room.game, r)) { target = r; break; }
                IntVector2? near = a.Has("near") ? a.Tile("near") : (IntVector2?)null;
                // meteor：去陨石房间，站到陨石堆左边
                if (a.Bool("meteor") && Meteorites.Mark(p.room.game, out string mr, out Vector2 mp))
                {
                    target = mr;
                    near = new IntVector2((int)(mp.x / 20f) - 9, (int)(mp.y / 20f));
                }
                if (target == null) { Runner.Fail("gotoRoom: no target room"); return () => true; }
                Runner.Write($"gotoRoom {target}; crystal rooms {string.Join(",", LifeCrystals.Rooms(p.room.world).ToArray())}");
                RoomWarp.Start(p, target, room =>
                {
                    LifeCrystal c = LifeCrystals.In(room);
                    LifeFruit f = LifeFruits.In(room);
                    IntVector2 n = near ?? (c != null ? new IntVector2(c.Sx / 2 + 2, c.Sy / 2) : f != null ? new IntVector2(f.Sx / 2 + 2, f.Sy / 2) : new IntVector2(room.TileWidth / 2, room.TileHeight / 2));
                    IntVector2? s = Steps.FindStandable(room, n);
                    return s.HasValue ? room.MiddleOfTile(s.Value) + new Vector2(0f, -5f) : (Vector2?)null;
                });
                return Warped(target);
            });

            // gotoRegion room [near]：共用传送流程和落点检查，保持完整区域。
            Steps.Register("gotoRegion", a =>
            {
                string room = a.Str("room", "");
                IntVector2? near = a.Has("near") ? a.Tile("near") : (IntVector2?)null;
                string why = RegionWarp.Start(Runner.Player, room.Split('_')[0], room, r => Developer.DeveloperTravel.Landing(r, near));
                if (why != null) { Runner.Fail($"gotoRegion {room}: {why}"); return () => true; }
                return () =>
                {
                    if (RegionWarp.LastResult == null) return false;
                    Player q = Runner.Player;
                    Runner.Write($"gotoRegion: {RegionWarp.LastResult}, in {q?.room?.abstractRoom.name}");
                    if (RegionWarp.LastResult == false || q?.room?.abstractRoom.name != room) Runner.Fail($"gotoRegion {room} failed");
                    return true;
                };
            });

            // useItem item ticks [at]：按住使用；at 为雨世界格时关掉智能光标、瞄准该格左下小格
            Steps.Register("useItem", a =>
            {
                Player p = Runner.Player;
                PlayerInventory inv = PlayerInventory.For(p);
                int item = a.Int("item", 0), ticks = a.Int("ticks", 40);
                if (!SelectExisting(inv, item)) { Runner.Fail($"useItem: no item {item}"); return () => true; }
                int slot = inv.Selected;
                IntVector2? at = a.Has("at") ? a.Tile("at") : (IntVector2?)null;
                if (at.HasValue) SmartCursor.On = false;
                return () =>
                {
                    // 上一件物品使用动画未完时选择会被改回，每 tick 重选
                    inv.Selected = slot;
                    Aim(p.room, at.HasValue ? new Vector2Int(at.Value.x * 2, at.Value.y * 2) : new Vector2Int((int)(p.mainBodyChunk.pos.x / 10f) + 2, (int)(p.mainBodyChunk.pos.y / 10f)));
                    TerraInput.HeldOverride = new HashSet<TerraAction> { TerraAction.UseItem };
                    if (--ticks > 0) return false;
                    Steps.ReleaseInput();
                    return true;
                };
            });

            // gateReq [expect]：当前门房间两侧的业力要求（[左往右, 右往左]），断言都已是数字、等于 expect
            Steps.Register("gateReq", a =>
            {
                RegionGate g = null;
                foreach (UpdatableAndDeletable u in Runner.Room.updateList) if (u is RegionGate rg) g = rg;
                if (g == null) { Runner.Fail("gateReq: no gate in the room"); return () => true; }
                string[] req = { g.karmaRequirements[0]?.value, g.karmaRequirements[1]?.value };
                Runner.Write($"gateReq: {Runner.Room.abstractRoom.name} requirements {req[0]} / {req[1]}");
                foreach (string r in req) if (!int.TryParse(r, out _)) Runner.Fail($"gateReq: requirement '{r}' is not a karma number");
                if (a.Has("expect"))
                {
                    IntVector2 e = a.Tile("expect");
                    if (req[0] != e.x.ToString() || req[1] != e.y.ToString()) Runner.Fail($"gateReq: expected {e.x} / {e.y}");
                }
                return () => true;
            });

        }

        private static Func<bool> Warped(string to)
        {
            int t = 0;
            return () =>
            {
                Player q = Runner.Player;
                if (RoomWarp.LastResult == false) { Runner.Fail($"warp to {to} failed"); return true; }
                if (RoomWarp.LastResult == true && q.room?.abstractRoom.name == to && TerraPlayerState.For(q).DrivenByTerraMovement && ++t > 20)
                {
                    Runner.Write($"warp: in {to} at {q.room.GetTilePosition(q.mainBodyChunk.pos)}");
                    return true;
                }
                return false;
            };
        }

        private static void Aim(Room room, Vector2Int sub)
        {
            RoomCamera cam = room.game.cameras[0];
            TerraInput.MouseScreenOverride = Core.TerraScale.RoomToScreen(cam, new Vector2(sub.x * 10f + 5f, sub.y * 10f + 5f), 1f);
        }

        // 放进快捷栏最后一格并选中
        private static void Select(PlayerInventory inv, int item, int stack)
        {
            int slot = PlayerInventory.HotbarSlots - 1;
            inv.Slots[slot] = new ItemStack(item, stack);
            inv.Selected = slot;
        }

        private static bool SelectExisting(PlayerInventory inv, int item)
        {
            for (int i = 0; i < PlayerInventory.MainSlots; i++)
                if (inv.Slots[i]?.Type == item)
                {
                    if (i >= PlayerInventory.HotbarSlots) { inv.Slots[PlayerInventory.HotbarSlots - 1] = inv.Slots[i]; inv.Slots[i] = null; i = PlayerInventory.HotbarSlots - 1; }
                    inv.Selected = i;
                    return true;
                }
            return false;
        }
    }
}
