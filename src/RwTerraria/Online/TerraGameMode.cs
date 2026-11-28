using System;
using RainMeadow;

namespace RwTerraria.Online
{
    // Terraria 联机模式：沿用 Meadow 剧情模式，菜单换成泰拉的，化身另外同步泰拉外观与动作。
    internal sealed class TerraGameMode : StoryGameMode
    {
        internal static readonly OnlineGameModeType Type = new OnlineGameModeType("Terraria", true);
        internal static readonly ProcessManager.ProcessID MenuId = new ProcessManager.ProcessID(OnlineModule.LobbyMenuName, true);

        internal string WorldName, WorldOptions;

        // 首次转换泰拉贴图会卡一两秒，断线判定从默认 3 秒放宽，只改内存不写设置。
        private const int UdpTimeoutMs = 15000;

        public TerraGameMode(Lobby lobby) : base(lobby)
        {
            Configurable<int> timeout = RainMeadow.RainMeadow.rainMeadowOptions.UdpTimeout;
            if (timeout._typedValue < UdpTimeoutMs) timeout._typedValue = UdpTimeoutMs;
        }

        internal bool CanJoin => canJoinGame && WorldName != null;

        public override ProcessManager.ProcessID MenuProcessId() => MenuId;

        public override void ResourceAvailable(OnlineResource onlineResource)
        {
            base.ResourceAvailable(onlineResource);
            if (onlineResource is Lobby l) l.AddData(new TerraLobbyData());
        }

        public override void ConfigureAvatar(OnlineCreature onlineCreature)
        {
            base.ConfigureAvatar(onlineCreature);
            onlineCreature.AddData(new TerraAvatarData());
            onlineCreature.AddData(new TerraProjData());
        }

        // 泰拉式阵亡只是倒地、角色不算死，这里补上，别人才知道我倒下了
        public override void LobbyTick(uint tick)
        {
            base.LobbyTick(tick);
            if (PlayerSys.TerraDeath.Downed) storyClientData.isDead = true;
        }

        public override void NewEntity(OnlineEntity oe, OnlineResource inResource)
        {
            base.NewEntity(oe, inResource);
            if (oe is OnlineCreature oc && oc.isMine && oc.abstractCreature.creatureTemplate.type != CreatureTemplate.Type.Slugcat) oc.AddData(new TerraCreatureData());
        }
    }

    internal sealed class TerraLobbyData : OnlineResource.ResourceData
    {
        public override ResourceDataState MakeState(OnlineResource resource) => new State((TerraGameMode)((Lobby)resource).gameMode);

        internal sealed class State : ResourceDataState
        {
            [OnlineField(nullable = true)] private string worldName;
            [OnlineField(nullable = true)] private string worldOptions;

            public State() { }

            internal State(TerraGameMode g)
            {
                worldName = g.WorldName;
                worldOptions = g.WorldOptions;
            }

            public override void ReadTo(OnlineResource.ResourceData data, OnlineResource resource)
            {
                var g = (TerraGameMode)((Lobby)resource).gameMode;
                g.WorldName = worldName;
                g.WorldOptions = worldOptions;
            }

            public override Type GetDataType() => typeof(TerraLobbyData);
        }
    }
}
