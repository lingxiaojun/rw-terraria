using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RainMeadow;

namespace RwTerraria.Online
{
    // 所有直接用到 Rain Meadow 类型的代码；只经 OnlineModule 在 Meadow 启用时调用。
    internal static class Meadow
    {
        internal static void Enable()
        {
            TerraWorldSync.Enable();
            // Meadow 换主机时会直接要剧情菜单，换成本模式的
            On.ProcessManager.PostSwitchMainProcess += (orig, self, id) =>
            {
                if (InLobby && (id == TerraGameMode.MenuId || id == RainMeadow.RainMeadow.Ext_ProcessID.StoryMenu))
                {
                    id = TerraGameMode.MenuId;
                    self.currentMainLoop = new TerraLobbyMenu(self);
                }
                orig(self, id);
            };
            // 别人掌管的副本在本机进房加载时也会被抽象化一次，照删就看不到了，存亡交给掌管的人
            On.AbstractCreature.Abstractize += (orig, self, coord) =>
            {
                bool keep = self.destroyOnAbstraction && InLobby && self.creatureTemplate.type == Creatures.TerraTemplate.Type && !IsMine(self);
                if (keep) self.destroyOnAbstraction = false;
                orig(self, coord);
                if (keep) self.destroyOnAbstraction = true;
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (!InLobby || IsMine(self.abstractPhysicalObject)) return;
                OnlineCreature oc = Avatar(self);
                if (oc == null) return;
                if (oc.TryGetData(out TerraAvatarData a)) a.ApplyTo(self);
                if (oc.TryGetData(out TerraProjData pd)) pd.ApplyTo(self);
            };
            On.Creature.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (InLobby && !(self is Player) && !IsMine(self.abstractPhysicalObject) && self.abstractCreature.GetOnlineCreature()?.TryGetData(out TerraCreatureData d) == true) d.ApplyTo(self);
            };
            OnlineGameMode.RegisterType(TerraGameMode.Type, typeof(TerraGameMode), "Rain World with Terraria's characters, items, building and bosses. The host's world, everyone's own character.");
        }

        internal static TerraGameMode Mode { [MethodImpl(MethodImplOptions.NoInlining)] get => OnlineManager.lobby?.gameMode as TerraGameMode; }

        internal static bool InLobby { [MethodImpl(MethodImplOptions.NoInlining)] get => Mode != null; }

        internal static bool CanJoin { [MethodImpl(MethodImplOptions.NoInlining)] get => Mode.CanJoin; }

        internal static bool IsHost { [MethodImpl(MethodImplOptions.NoInlining)] get => OnlineManager.lobby.isOwner; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsMine(AbstractPhysicalObject o) => o.IsLocal();

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void MarkReady() => Mode.storyClientData.readyForWin = true;

        internal static bool AllReady { [MethodImpl(MethodImplOptions.NoInlining)] get => Mode.readyForWin; }

        internal static int WaitingFor
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get
            {
                int n = 0;
                foreach (ClientSettings cs in OnlineManager.lobby.clientSettings.Values)
                {
                    if (!cs.inGame || !cs.TryGetData(out StoryClientSettingsData d)) continue;
                    if (!d.readyForWin && !d.isDead) n++;
                }
                return n;
            }
        }

        /// <summary>含别的房间、本机没加载的队友。</summary>
        internal static bool AnyoneUp
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get
            {
                foreach (ClientSettings cs in OnlineManager.lobby.clientSettings.Values)
                    if (cs.inGame && cs.TryGetData(out StoryClientSettingsData d) && !d.isDead) return true;
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SleepHere(string room)
        {
            Mode.myLastDenPos = room;
            Mode.myLastWarp = null;
            Mode.hasSheltered = true;
        }

        private static OnlineCreature Avatar(Player p) => p.abstractCreature.GetOnlineCreature();

        internal static IEnumerable<Player> RemoteAvatars(RainWorldGame game)
        {
            foreach (ClientSettings cs in OnlineManager.lobby.clientSettings.Values)
            {
                if (cs.isMine) continue;
                foreach (OnlineEntity.EntityId id in cs.avatars)
                    if (id.FindEntity(true) is OnlinePhysicalObject opo && opo.apo.realizedObject is Player p && p.room?.game == game) yield return p;
            }
        }

        private static readonly PlayerSys.TerraAppearance DefaultLook = new PlayerSys.TerraAppearance();

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string BossIdOf(Creature c) =>
            c.abstractCreature.GetOnlineCreature()?.TryGetData(out TerraCreatureData d) == true ? d.Boss : null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float[] BossPartsOf(Creature c) =>
            c.abstractCreature.GetOnlineCreature()?.TryGetData(out TerraCreatureData d) == true ? d.Parts : null;

        internal static PlayerSys.TerraAppearance LookOf(Player p)
        {
            if (IsMine(p.abstractPhysicalObject)) return null;
            return Avatar(p)?.TryGetData(out TerraAvatarData d) == true && d.Look != null ? d.Look : DefaultLook;
        }

        internal static void OpenLobbyBrowser(ProcessManager m)
        {
            OnlineManager.LeaveLobby();
            m.RequestMainProcessSwitch(RainMeadow.RainMeadow.Ext_ProcessID.LobbySelectMenu);
        }

        // 在房间菜单里时 Meadow 把回主菜单改成回房间列表
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void LeaveLobby(ProcessManager m) => m.RequestMainProcessSwitch(ProcessManager.ProcessID.MainMenu);

        internal static IEnumerable<string> Members()
        {
            foreach (OnlinePlayer p in OnlineManager.players) yield return p.id.name;
        }

        internal static void PublishWorld(Saves.WorldInfo w)
        {
            Mode.WorldName = w.Name;
            Mode.WorldOptions = w.Difficulty.ToString();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Saves.WorldInfo HostWorld() =>
            Mode.WorldName == null ? null : Saves.WorldInfo.Remote(Mode.WorldName, Progression.WorldOptions.Parse(Mode.WorldOptions));

        internal static void PrepareLaunch(ProcessManager m)
        {
            TerraGameMode g = Mode;
            g.currentCampaign = SlugcatStats.Name.White;
            g.avatarCount = 1;
            foreach (SlugcatCustomization a in g.avatarSettings)
            {
                a.playingAs = g.currentCampaign;
                a.currentColors = m.rainWorld.progression.GetCustomColors(g.currentCampaign);
                a.fakePup = false;
            }
        }
    }
}
