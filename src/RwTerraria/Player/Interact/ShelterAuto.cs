using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 泰拉玩家没有饱食度：临雨时避难所里的算吃饱，关门与冬眠交给雨世界。
    internal static class ShelterAuto
    {
        private static readonly GameTable<Player, StrongBox<Room>> LastRoom = new GameTable<Player, StrongBox<Room>>();

        private const int IdleToSleep = 40;

        internal static float OpenSeconds => ContentDb.Float(ContentDb.Game, "shelterOpenSeconds", 120f);

        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                bool terra = TerraPlayerState.For(self).DrivenByTerraMovement;
                if (terra) Feed(self);
                orig(self, eu);
                if (!terra || !self.readyForWin || self.touchedNoInputCounter <= IdleToSleep || self.room?.shelterDoor == null) return;
                IntVector2 tile = self.abstractCreature.pos.Tile;
                if (Custom.ManhattanDistance(tile, self.room.LocalCoordinateOfNode(0).Tile) <= 6 || !ShelterDoor.IsTileInsideShelterRange(self.room.abstractRoom, tile)) return;
                // Meadow 自己的判定要求全员在同一个避难所，这里改为各自就绪
                if (Online.OnlineModule.InLobby && TerraPlayers.IsLocal(self)) Online.OnlineModule.MarkReady();
                // Remix 下雨世界关门要求不在爬行姿态，而泰拉角色的 bodyMode 一直是爬行，所以替它关
                if (ModManager.MMF)
                {
                    if (ModManager.CoopAvailable) self.ReadyForWinJolly = true;
                    self.room.shelterDoor.Close();
                }
            };
        }

        internal static bool Open(Room room)
        {
            RainCycle rc = room.world.rainCycle;
            return rc.TimeUntilRain <= OpenSeconds * 40f;
        }

        private static void Feed(Player p)
        {
            Room room = p.room;
            bool open = room != null && room.abstractRoom.shelter && room.game.IsStorySession && Open(room);
            p.playerState.foodInStomach = open ? p.MaxFoodInStomach : 0;
            p.playerState.quarterFoodPoints = 0;
            if (open) p.stillInStartShelter = false;
            StrongBox<Room> last = LastRoom.GetOrCreateValue(p);
            if (room == null || room == last.Value) return;
            bool woke = last.Value == null;
            last.Value = room;
            if (woke) BedSleep.OnWake(p);
            if (open || woke || !room.abstractRoom.shelter || !room.game.IsStorySession || !TerraPlayers.IsLocal(p)) return;
            float wait = room.world.rainCycle.TimeUntilRain / 40f - OpenSeconds;
            UI.TerraChat.Add(Lang.Get("msg.shelter.notYet", "open", Mathf.RoundToInt(OpenSeconds / 60f), "n", Mathf.Max(1, Mathf.CeilToInt(wait / 60f))), new Color(0.8f, 0.8f, 0.8f));
        }
    }
}
