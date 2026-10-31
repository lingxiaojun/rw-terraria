using System;
using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Online
{
    // 联机入口：启用了 Rain Meadow 时注册“Terraria”联机模式；没启用时这里的查询都按单人回答。
    // 引用 Meadow 类型的代码在本目录其余文件里，只经这里在 Available 时调用，没装 Meadow 也不会加载它的程序集。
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

        /// <summary>远端玩家的外观；本机玩家为 null。</summary>
        internal static PlayerSys.TerraAppearance LookOf(Player p) => InLobby ? Meadow.LookOf(p) : null;

        internal static void SendStrike(AbstractCreature target, int damage, float knockBack, int dir, bool crit, float mult, bool deflected) =>
            TerraCombat.SendStrike(target, damage, knockBack, dir, crit, mult, deflected);

        internal static void SendBuff(AbstractCreature target, int type, int time) => TerraCombat.SendBuff(target, type, time);

        /// <summary>正在套用别人发来的改动：这期间的改动不再转发。</summary>
        internal static bool Applying;

        /// <summary>本游戏负责该房间（单人、联机时房间的控制者或还没人控制）。</summary>
        internal static bool OwnsRoom(Room room) => !InLobby || TerraWorldSync.OwnsRoom(room);

        internal static void ItemCreated(Items.WorldItem it)
        {
            if (InLobby && !Applying) TerraWorldSync.ItemCreated(it);
        }

        internal static void ItemDestroyed(Items.WorldItem it)
        {
            if (InLobby && !Applying) TerraWorldSync.ItemDestroyed(it);
        }

        /// <summary>该物品由别的游戏负责：已发出拾取申请，返回 true。</summary>
        internal static bool RequestPickup(Items.WorldItem it) => InLobby && TerraWorldSync.RequestPickup(it);

        internal static void RoomUnloaded(Room room)
        {
            if (InLobby) TerraWorldSync.RoomUnloaded(room);
        }

        /// <summary>别人控制的生物是哪个 Boss 的本体（控制者同步来的）；不是为 null。</summary>
        internal static string BossIdOf(Creature c) => InLobby ? Meadow.BossIdOf(c) : null;

        internal enum FlagOp { Set, Clear, Value, Add }

        /// <summary>本机改了剧情标记或键值（value 为 null 是删除）：发给所有人。</summary>
        internal static void FlagChanged(FlagOp op, string key, string value, bool everywhere, bool milestone)
        {
            if (InLobby && !Applying) TerraWorldSync.SendFlag((int)op, key, value, everywhere, milestone);
        }

        internal static void OpenLobbyBrowser(ProcessManager m) => Meadow.OpenLobbyBrowser(m);

        internal static void LeaveLobby(ProcessManager m) => Meadow.LeaveLobby(m);

        internal static IEnumerable<string> Members() => Meadow.Members();

        internal static bool CanJoin => Meadow.CanJoin;

        internal static void PublishWorld(Saves.WorldInfo w) => Meadow.PublishWorld(w);

        /// <summary>客户端看到的房主世界（不在本机存盘）；房主未开局时为 null。</summary>
        internal static Saves.WorldInfo HostWorld() => Meadow.HostWorld();

        internal static void PrepareLaunch(ProcessManager m)
        {
            if (InLobby) Meadow.PrepareLaunch(m);
        }
    }
}
