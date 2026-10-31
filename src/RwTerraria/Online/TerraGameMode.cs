using System;
using RainMeadow;

namespace RwTerraria.Online
{
    // Terraria 联机模式：存档、避难所、过门、雨周期沿用 Meadow 剧情模式；菜单换成泰拉的选角色 / 选世界，化身另外同步泰拉外观与动作。
    internal sealed class TerraGameMode : StoryGameMode
    {
        internal static readonly OnlineGameModeType Type = new OnlineGameModeType("Terraria", true);
        internal static readonly ProcessManager.ProcessID MenuId = new ProcessManager.ProcessID(OnlineModule.LobbyMenuName, true);

        internal string WorldName, WorldOptions;

        // 偶有一两秒的卡顿（某种怪第一次出现时转换泰拉贴图）：断线判定从默认 3 秒放宽，只改内存不写设置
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

        // 本机新建的生物带上血量与泰拉身体状态，别人收到时自动带上同一份数据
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
