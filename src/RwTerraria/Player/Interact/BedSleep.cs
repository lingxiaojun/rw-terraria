using RWCustom;
using RwTerraria.Bosses;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Npcs;
using RwTerraria.Progression;
using RwTerraria.UI;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 自建房过夜：雨前右键合格房屋的床即冬眠，下周期在床边醒来。
    internal static class BedSleep
    {
        internal const int BedTile = 79;
        private const string Key = "bedDen";
        private static readonly Color Notice = new Color32(255, 240, 20, 255);

        private static string _sleeping;

        /// <summary>全员就绪后先等客户端交出房间记录再结束循环。</summary>
        private const int HostDelay = 40, ClientDelay = 160;
        private static Items.PlacedObject _lying;
        private static Room _lyingRoom;
        private static Hurt _lyingHurt;
        private static int _waited, _shownWaiting;

        internal static void Enable()
        {
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                string bed = survived ? _sleeping : null;
                string room = bed?.Split(',')[0] ?? (survived ? _lyingRoom?.abstractRoom.name : null);
                _sleeping = null;
                _lying = null;
                _lyingRoom = null;
                // 联机时存档键由发起冬眠的一方写好并同步，其他人这里不能清
                if (survived && !Online.OnlineModule.InLobby && SaveFlags.Value(game, Key) != bed) SaveFlags.SetValue(game, Key, bed);
                if (room != null) SaveState.forcedEndRoomToAllowwSave = room;
                orig(self, game, survived, malnourished);
                if (room != null) SaveState.forcedEndRoomToAllowwSave = "";
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (_lying != null && TerraPlayers.IsLocal(self)) Lying(self);
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                _lying = null;
                _lyingRoom = null;
                orig(self);
            };
            On.RainWorldGame.TryGetPlayerStartPos += (On.RainWorldGame.orig_TryGetPlayerStartPos orig, string room, out IntVector2 pos) =>
            {
                string[] v = SaveFlags.Value(Custom.rainWorld.progression.currentSaveState, Key)?.Split(',');
                if (v != null && v[0] == room)
                {
                    pos = new IntVector2(int.Parse(v[3]), int.Parse(v[4]));
                    return true;
                }
                return orig(room, out pos);
            };
        }

        internal static void Try(Player p, Items.PlacedObject bed)
        {
            Room room = p.room;
            RainWorldGame game = room.game;
            if (!game.IsStorySession || game.manager.upcomingProcess != null) return;
            if (BossDirector.Arena(room.abstractRoom) != null) { TerraChat.Add(Lang.Get("msg.bed.boss"), Notice); return; }
            FineGrid g = FineGrid.For(room);
            var said = new List<string>();
            if (!Housing.Check(g, bed.X, bed.Y, null, null, said))
            {
                TerraChat.Add(said.Count > 0 ? said[0] : TerraLang.Interface(40), Notice);
                return;
            }
            if (!ShelterAuto.Open(room))
            {
                float open = ShelterAuto.OpenSeconds, wait = room.world.rainCycle.TimeUntilRain / 40f - open;
                TerraChat.Add(Lang.Get("msg.bed.notYet", "open", Mathf.RoundToInt(open / 60f), "n", Mathf.Max(1, Mathf.CeilToInt(wait / 60f))), new Color(0.8f, 0.8f, 0.8f));
                return;
            }
            if (Online.OnlineModule.InLobby)
            {
                LieDown(p, bed, g);
                return;
            }
            _sleeping = Entry(room, bed, g);
            Sleep(p);
        }

        private static string Entry(Room room, Items.PlacedObject bed, FineGrid g)
        {
            int tx = (bed.X + bed.W / 2) >> 1, ty = (g.Height - 1 - bed.Y) >> 1;
            SaveState save = room.game.GetStorySession.saveState;
            string[] old = SaveFlags.Value(save, Key)?.Split(',');
            string shelter = old != null && old[0] == save.denPosition ? old[5] : save.denPosition;
            return $"{room.abstractRoom.name},{bed.X},{bed.Y},{tx},{ty},{shelter}";
        }

        private static void Sleep(Player p)
        {
            p.playerState.foodInStomach = p.MaxFoodInStomach;
            Log.Info($"bed sleep: {_sleeping}");
            p.room.game.Win(false, false);
        }

        private static void LieDown(Player p, Items.PlacedObject bed, FineGrid g)
        {
            if (_lying != null) return;
            _lying = bed;
            _lyingRoom = p.room;
            _lyingHurt = PlayerHealth.For(p).LastHurt;
            _waited = 0;
            _shownWaiting = 0;
            p.SuperHardSetPosition(p.room.MiddleOfTile(new IntVector2((bed.X + bed.W / 2) >> 1, (g.Height - 1 - bed.Y) >> 1)));
            TerraChat.Add(Lang.Get("msg.bed.lying"), Notice);
        }

        private static bool Moving => TerraInput.IsHeld(TerraAction.Left) || TerraInput.IsHeld(TerraAction.Right) || TerraInput.IsHeld(TerraAction.Jump);

        private static void Lying(Player p)
        {
            Room room = p.room;
            if (p.dead || PlayerHealth.For(p).Dead || PlayerHold.Grabbed(p) || PlayerHealth.For(p).LastHurt != _lyingHurt || room != _lyingRoom || Moving || Stations.At(room, _lying.X, _lying.Y) != _lying)
            {
                _lying = null;
                _lyingRoom = null;
                TerraChat.Add(Lang.Get("msg.bed.up"), Notice);
                return;
            }
            Online.OnlineModule.MarkReady();
            if (!Online.OnlineModule.AllReady)
            {
                int n = Online.OnlineModule.WaitingFor;
                if (n > 0 && n != _shownWaiting) TerraChat.Add(Lang.Get("msg.bed.waiting", "n", n), Notice);
                _shownWaiting = n;
                return;
            }
            if (_waited == 0) Online.OnlineModule.HandOverRooms(room.game);
            if (++_waited < (Online.OnlineModule.IsHost ? HostDelay : ClientDelay) || room.game.manager.upcomingProcess != null) return;
            _sleeping = Entry(room, _lying, FineGrid.For(room));
            SaveFlags.SetValue(room.game, Key, _sleeping);
            Online.OnlineModule.SleepHere(room.abstractRoom.name);
            Sleep(p);
        }

        internal static bool Spot(RainWorldGame game, out string room, out Vector2 pos)
        {
            string[] v = SaveFlags.Value(game, Key)?.Split(',');
            room = v?[0];
            pos = v == null ? default : new Vector2(int.Parse(v[3]) * 20f + 10f, int.Parse(v[4]) * 20f + 10f);
            return v != null;
        }

        internal static string DenFor(SaveState save, string den)
        {
            // 联机时客户端没有房间记录，房主那边床不在的情况照常按床的房间走
            string[] v = Online.OnlineModule.InLobby ? null : SaveFlags.Value(save, Key)?.Split(',');
            return v == null || v[0] != den || BedInRecord(save, v) || !RainWorld.roomNameToIndex.ContainsKey(v[5]) ? den : v[5];
        }

        private static bool BedInRecord(SaveState save, string[] v)
        {
            RoomRecord rec = RoomStore.Peek(save, v[0]);
            if (rec == null) return false;
            foreach (RoomRecord.Furniture f in rec.Furnitures)
                if (f.X == int.Parse(v[1]) && f.Y == int.Parse(v[2]) && ItemDef.Get(f.Item)?.CreateTile == BedTile) return true;
            return false;
        }

        internal static void OnWake(Player p)
        {
            string[] v = SaveFlags.Value(p.room.game, Key)?.Split(',');
            if (v == null || v[0] != p.room.abstractRoom.name) return;
            if (Online.OnlineModule.InLobby || Stations.At(p.room, int.Parse(v[1]), int.Parse(v[2]))?.Tile == BedTile)
                PlayerHealth.For(p).Immune = TerraDeath.RespawnImmune;
            else if (Developer.DeveloperTravel.Landing(p.room, null) is Vector2 at)
                p.SuperHardSetPosition(at);
        }
    }
}
