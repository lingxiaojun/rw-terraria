using Menu;
using RainMeadow;

namespace RwTerraria.Online
{
    // 联机房间里的菜单进程；离开它（进游戏除外）即退出房间。
    internal sealed class TerraLobbyMenu : Menu.Menu
    {
        internal TerraLobbyMenu(ProcessManager manager) : base(manager, TerraGameMode.MenuId)
        {
            pages.Add(new Page(this, null, "main", 0));
            TerraGameMode mode = Meadow.Mode;
            mode.Sanitize();
            // 大厅状态里的战役、化身用哪只猫不能空着（Meadow 自己的剧情菜单一进来就设），否则房主每帧同步失败，客户端收不到大厅
            Meadow.PrepareLaunch(manager);
            if (OnlineManager.lobby.isOwner)
            {
                mode.saveToDisk = true;
                mode.WorldName = mode.WorldOptions = null;
            }
            UI.TerraMenu.Open(this);
        }

        public override void Update()
        {
            base.Update();
            UI.TerraMenu.Tick(this);
        }

        public override void ShutDownProcess()
        {
            if (manager.upcomingProcess != ProcessManager.ProcessID.Game) OnlineManager.LeaveLobby();
            base.ShutDownProcess();
        }
    }
}
