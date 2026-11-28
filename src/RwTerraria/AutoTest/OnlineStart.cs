using System.IO;
using System.Net;
using System.Runtime.CompilerServices;
using RainMeadow;

namespace RwTerraria.AutoTest
{
    // 联机测试开局：本机两个游戏进程走 Meadow 局域网，经同步目录里的文件对齐。
    internal static class OnlineStart
    {
        internal static string Role, SyncDir;
        private static int _stage;

        internal static bool Active => Role != null;
        internal static bool IsHost => Role == "host";

        internal static string SyncFile(string name) => Path.Combine(SyncDir, name);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Tick(ProcessManager m)
        {
            switch (_stage)
            {
                case 0:
                    if (!(m.currentMainLoop is Menu.MainMenu) || m.upcomingProcess != null || OnlineManager.instance == null) return false;
                    m.RequestMainProcessSwitch(RainMeadow.RainMeadow.Ext_ProcessID.LobbySelectMenu);
                    _stage = 10;
                    return false;
                case 10:
                    if (!(m.currentMainLoop is RainMeadow.UI.Menus.LobbySelectMenu) || m.upcomingProcess != null) return false;
                    MatchmakingManager.currentDomain = MatchmakingManager.MatchMakingDomain.LAN;
                    if (IsHost)
                    {
                        MatchmakingManager.currentInstance.CreateLobby(MatchmakingManager.LobbyVisibility.Public, Online.TerraGameMode.Type.value, null, 4);
                        // 大厅的时间线不能空，否则同步失败
                        OnlineManager.lobby.meadowTimeline = "";
                        int port = ((LANNetIO)OnlineManager.netIO).manager.port;
                        File.WriteAllText(SyncFile("host.port"), port.ToString());
                        Runner.Write($"online: lobby created on port {port}");
                        _stage = 2;
                    }
                    else _stage = 1;
                    return false;
                case 1:
                    string portFile = SyncFile("host.port");
                    if (!File.Exists(portFile) || !int.TryParse(File.ReadAllText(portFile), out int host)) return false;
                    if (MatchmakingManager.currentDomain != MatchmakingManager.MatchMakingDomain.LAN) MatchmakingManager.currentDomain = MatchmakingManager.MatchMakingDomain.LAN;
                    var lobby = new LANMatchmakingManager.LANLobbyInfo(new IPEndPoint(IPAddress.Loopback, host), "test", Online.TerraGameMode.Type.value, 1, false, 4);
                    MatchmakingManager.currentInstance.RequestJoinLobby(lobby, "");
                    Runner.Write($"online: joining lobby on port {host}");
                    _stage = 2;
                    return false;
                case 2:
                    if (!(m.currentMainLoop is Online.TerraLobbyMenu) || m.upcomingProcess != null) return false;
                    if (!IsHost && !File.Exists(SyncFile("client.lobby"))) File.WriteAllText(SyncFile("client.lobby"), "");
                    if (IsHost)
                    {
                        if (!File.Exists(SyncFile("client.lobby"))) return false;
                        Saves.CharacterData c = Saves.CharacterStore.Create("房主", new PlayerSys.TerraAppearance());
                        Saves.WorldInfo w = Saves.WorldStore.Create(Runner.Name, Progression.WorldOptions.Pending);
                        Runner.Write($"online: {OnlineManager.players.Count} players, host starts world '{w.Name}'");
                        UI.TerraMenu.Start(c, w);
                    }
                    else
                    {
                        if (!Online.OnlineModule.CanJoin) return false;
                        Saves.CharacterData c = Saves.CharacterStore.Create("客户端", new PlayerSys.TerraAppearance());
                        Runner.Write($"online: client joins world '{Online.OnlineModule.HostWorld()?.Name}'");
                        UI.TerraMenu.Start(c, Online.OnlineModule.HostWorld());
                    }
                    _stage = 3;
                    return false;
                default:
                    return m.currentMainLoop is RainWorldGame;
            }
        }
    }
}
