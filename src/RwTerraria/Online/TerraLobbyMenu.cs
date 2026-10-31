using Menu;
using RainMeadow;

namespace RwTerraria.Online
{
    // 联机房间里的菜单进程：挂上泰拉的选角色 / 选世界界面；离开它（进游戏除外）即退出房间。
    internal sealed class TerraLobbyMenu : Menu.Menu
    {
        internal TerraLobbyMenu(ProcessManager manager) : base(manager, TerraGameMode.MenuId)
        {
            pages.Add(new Page(this, null, "main", 0));
            TerraGameMode mode = Meadow.Mode;
            mode.Sanitize();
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
