using System;
using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Online
{
    // 联机入口：Meadow 类型只在本目录其余文件里引用、经这里在 Available 时调用，没装 Meadow 就不加载它的程序集。
    internal static class OnlineModule
    {
        internal const string MeadowId = "henpemaz_rainmeadow";
        internal const string LobbyMenuName = "TerrariaLobby";

        internal static bool Available { get; private set; }

        internal static void Init()
        {
            if (!ModManager.ActiveMods.Exists(m => m.id == MeadowId)) return;
            try
            {
                Meadow.Enable();
                Available = true;
                Log.Info("online: Rain Meadow found, Terraria game mode registered");
            }
            catch (Exception e) { Log.Error("online: Rain Meadow integration failed: " + e); }
        }

        internal static bool InLobby => Available && Meadow.InLobby;

        internal static bool IsHost => !InLobby || Meadow.IsHost;

        internal static bool IsMine(AbstractPhysicalObject o) => !InLobby || Meadow.IsMine(o);

        internal static IEnumerable<Player> RemoteAvatars(RainWorldGame game) => InLobby ? Meadow.RemoteAvatars(game) : Array.Empty<Player>();

        internal static PlayerSys.TerraAppearance LookOf(Player p) => InLobby ? Meadow.LookOf(p) : null;

        internal static void SendStrike(AbstractCreature target, int damage, float knockBack, int dir, bool crit, float mult, bool deflected) =>
            TerraCombat.SendStrike(target, damage, knockBack, dir, crit, mult, deflected);

        internal static void SendBuff(AbstractCreature target, int type, int time) => TerraCombat.SendBuff(target, type, time);

        internal static void SpendKarma(bool flowerFirst) => TerraWorldSync.SpendKarma(flowerFirst);

        /// <summary>正在套用别人发来的改动：这期间的改动不再转发。</summary>
        internal static bool Applying;

        internal static bool OwnsRoom(Room room) => !InLobby || TerraWorldSync.OwnsRoom(room);

        internal static void ItemCreated(Items.WorldItem it)
        {
            if (InLobby && !Applying) TerraWorldSync.ItemCreated(it);
        }

        internal static void ItemDestroyed(Items.WorldItem it)
        {
            if (InLobby && !Applying) TerraWorldSync.ItemDestroyed(it);
        }

        internal static void MarkReady() => Meadow.MarkReady();

        internal static bool AllReady => Meadow.AllReady;

        internal static int WaitingFor => Meadow.WaitingFor;

        internal static bool AnyoneUp => Meadow.AnyoneUp;

        internal static void SleepHere(string room) => Meadow.SleepHere(room);

        internal static void HandOverRooms(RainWorldGame game)
        {
            if (!IsHost) TerraWorldSync.HandOverRooms(game);
        }

        internal static bool RequestPickup(Items.WorldItem it) => InLobby && TerraWorldSync.RequestPickup(it);

        internal static void ShopRequest(Room room, int op, int slot, string seen, int paid, string item) => TerraWorldSync.ShopRequest(room, op, slot, seen, paid, item);

        internal static bool TryUseChest(Room room, Items.PlacedObject o) => !InLobby || TerraWorldSync.TryUseChest(room, o);

        internal static void ChestClosed(Room room, Items.PlacedObject o)
        {
            if (InLobby) TerraWorldSync.ChestClosed(room, o);
        }

        internal static bool StackOnOwner(Room room, UnityEngine.Vector2 pos, int[] slots, Items.ItemStack[] items, bool smart) =>
            InLobby && TerraWorldSync.StackOnOwner(room, pos, slots, items, smart);

        internal static bool StackPending => InLobby && TerraWorldSync.StackPending;

        internal static bool ChestBusy(Room room, Items.PlacedObject o) => InLobby && TerraWorldSync.ChestBusy(room, o);

        internal static void RoomUnloaded(Room room)
        {
            if (InLobby) TerraWorldSync.RoomUnloaded(room);
        }

        internal static string BossIdOf(Creature c) => InLobby ? Meadow.BossIdOf(c) : null;

        internal static float[] BossPartsOf(Creature c) => InLobby ? Meadow.BossPartsOf(c) : null;

        internal static void SendLeech(AbstractCreature head, AbstractCreature player, bool bit)
        {
            if (InLobby) TerraCombat.SendLeech(head, player, bit);
        }

        internal static void SendEmote(AbstractCreature player, int emote)
        {
            if (InLobby) TerraCombat.SendEmote(player, emote);
        }

        internal static void SendBossPart(AbstractCreature body, int part)
        {
            if (InLobby) TerraCombat.SendBossPart(body, part);
        }

        internal static void SendBossEvent(AbstractCreature body, string kind, UnityEngine.Vector2 at, UnityEngine.Vector2 look, AbstractCreature target)
        {
            if (InLobby) TerraCombat.SendBossEvent(body, kind, at, look, target ?? body);
        }

        internal static void SummonTo(string region, string room)
        {
            if (InLobby) TerraWorldSync.SendSummon(region, room);
        }

        internal enum FlagOp { Set, Clear, Value, Add }

        internal static void FlagChanged(FlagOp op, string key, string value, bool everywhere, bool milestone)
        {
            if (InLobby && !Applying) TerraWorldSync.SendFlag((int)op, key, value, everywhere, milestone);
        }

        internal static void OpenLobbyBrowser(ProcessManager m) => Meadow.OpenLobbyBrowser(m);

        internal static void LeaveLobby(ProcessManager m) => Meadow.LeaveLobby(m);

        internal static IEnumerable<string> Members() => Meadow.Members();

        internal static bool CanJoin => Meadow.CanJoin;

        internal static void PublishWorld(Saves.WorldInfo w) => Meadow.PublishWorld(w);

        internal static Saves.WorldInfo HostWorld() => Meadow.HostWorld();

        internal static void PrepareLaunch(ProcessManager m)
        {
            if (InLobby) Meadow.PrepareLaunch(m);
        }
    }
}
