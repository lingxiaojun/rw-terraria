using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RWCustom;

namespace RwTerraria.PlayerSys
{
    // 避难所按雨世界规则自动关门；"按住下冬眠"雨世界看的是其输入包（已被移动层清零），这里按泰拉的 Down 判断，空闲计数用泰拉输入的。
    internal static class ShelterAuto
    {
        private sealed class Counter { internal int Value; }

        private const int StarveTicks = 260, EntranceDistance = 6;
        private static readonly ConditionalWeakTable<Player, Counter> Counters = new ConditionalWeakTable<Player, Counter>();

        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                StarveUpdate(self);
            };
        }

        private static void StarveUpdate(Player p)
        {
            if (!TerraPlayerState.For(p).DrivenByTerraMovement) return;
            Counter c = Counters.GetOrCreateValue(p);
            Room room = p.room;
            if (room == null || !room.abstractRoom.shelter || p.AI != null || !room.game.IsStorySession || p.dead || p.Sleeping
                || room.shelterDoor == null || room.shelterDoor.Broken)
            {
                c.Value = 0;
                return;
            }
            SaveState save = room.game.GetStorySession.saveState;
            int food = p.FoodInRoom(room, false);
            RainCycle rc = room.world.rainCycle;
            bool ready = (!p.stillInStartShelter && food >= (save.malnourished ? p.slugcatStats.maxFood : p.slugcatStats.foodToHibernate))
                || (rc.timer > rc.cycleLength && (!ModManager.MSC || p.SlugCatClass != MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Saint));
            bool down = TerraInput.IsHeld(TerraAction.Down) && !TerraInput.IsHeld(TerraAction.Jump) && !TerraInput.IsHeld(TerraAction.Left)
                && !TerraInput.IsHeld(TerraAction.Right) && !TerraInput.IsHeld(TerraAction.UseItem) && !TerraInput.IsHeld(TerraAction.Interact)
                && TerraPlayerState.For(p).Grounded;
            bool starving = !save.malnourished && food > 0 && food < p.slugcatStats.foodToHibernate;
            c.Value = !ready && down && starving ? c.Value + 1 : 0;
            p.forceSleepCounter = c.Value;

            IntVector2 tile = p.abstractCreature.pos.Tile;
            if (c.Value > StarveTicks && Custom.ManhattanDistance(tile, room.LocalCoordinateOfNode(0).Tile) > EntranceDistance
                && (!ModManager.MMF || p.timeSinceInCorridorMode > 10) && ShelterDoor.IsTileInsideShelterRange(room.abstractRoom, tile))
            {
                if (ModManager.CoopAvailable) p.ReadyForStarveJolly = true;
                Log.Info($"shelter: starving hibernation (food {food})");
                p.sleepCounter = -24;
                room.shelterDoor.Close();
            }
        }
    }
}
