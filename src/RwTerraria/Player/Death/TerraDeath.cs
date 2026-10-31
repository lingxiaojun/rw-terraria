using RWCustom;
using RwTerraria.Core;
using RwTerraria.UI;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 拦下雨世界 GameOver，代之以身体碎块、死亡文字与重生倒计时；倒计时结束后走雨世界死亡“继续”的存档路径，回到上次冬眠的避难所。只接管故事模式里全员死亡。
    /// 联机时玩家倒下（Down）不走雨世界死亡，倒计时后回满血、到本区域最近的避难所；全员倒下时由房主进死亡界面。
    /// </summary>
    internal static class TerraDeath
    {
        internal sealed class State
        {
            internal RainWorldGame Game;
            internal int Ticks, Total;
            internal int Room;
            internal Vector2 Pos;
            internal string Message;
            internal bool Respawning;

            internal int ImmuneAlpha => Mathf.Min(255, (int)(Ticks * TerraScale.FramesPerTick * 2f));

            internal int SecondsLeft => (int)(1f + Mathf.Max(0, Total - Ticks) * TerraScale.FramesPerTick / 60f);
        }

        internal static State Current { get; private set; }

        private static Player _lastHitPlayer;
        private static string _lastFatal;

        internal static void Enable()
        {
            PlayerHealth.OnHit += h =>
            {
                if (!PlayerHealth.For(h.Player).Dead) return;
                _lastHitPlayer = h.Player;
                _lastFatal = h.Source;
            };
            On.RainWorldGame.GameOver += (orig, self, grasp) =>
            {
                if (Current != null && Current.Game == self) return;
                Player p = TerraPlayers.Any(self, x => x.AI != null || !PlayerHealth.For(x).Dead) ? null : TerraPlayers.Prefer(self, x => x == _lastHitPlayer);
                if (!Handles(self) || p == null) { orig(self, grasp); return; }
                Begin(self, p);
            };
            // 避难所关门时玩家已死等情形会直接要死亡界面：死亡流程中由倒计时接手
            On.RainWorldGame.GoToDeathScreen += (orig, self) =>
            {
                if (Current != null && Current.Game == self && !Online.OnlineModule.InLobby) return;
                orig(self);
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                Tick(self);
            };
            // 联机倒地与传送冻结的输入不能带进下一局
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                orig(self);
                if (Current?.Game == self) Current = null;
                TerraInput.Frozen = false;
            };
            On.Room.PlaySound_SoundID_BodyChunk += (orig, self, id, chunk) =>
                id == SoundID.UI_Slugcat_Die && Current != null && Current.Game == self.game && chunk?.owner is Player ? null : orig(self, id, chunk);
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                orig(self, cam);
                if (self.owner is Player) self.AddPart(new DeathHud(self));
            };
        }

        private static bool Handles(RainWorldGame g) =>
            g.IsStorySession && !(ModManager.Expedition && g.rainWorld.ExpeditionMode) && !(ModManager.MSC && g.manager.artificerDreamNumber > -1) && !g.GetStorySession.RedIsOutOfCycles;

        internal static void Down(Player p)
        {
            RainWorldGame game = p.abstractCreature.world.game;
            if (Current != null && Current.Game == game) return;
            Begin(game, p);
            TerraInput.Frozen = true;
        }

        private static void Begin(RainWorldGame game, Player p)
        {
            string source = _lastHitPlayer == p ? _lastFatal : null;
            if (source == null && p.bodyChunks[0].pos.y < 0f) source = "Fall";
            _lastHitPlayer = null;
            _lastFatal = null;
            var s = new State
            {
                Game = game,
                Total = Mathf.RoundToInt(ContentDb.Float(DeathText.Config, "respawnSeconds", 5f) * 40f),
                Room = p.abstractCreature.pos.room,
                Pos = p.room != null ? Custom.RestrictInRect(p.mainBodyChunk.pos, p.room.RoomRect.Grow(50f)) : p.mainBodyChunk.pos,
                Message = DeathText.Build(source),
            };
            Current = s;
            if (!Online.OnlineModule.InLobby) game.GetStorySession.PlaceKarmaFlowerOnDeathSpot();
            game.manager.musicPlayer?.DeathEvent();
            UI.TerraChat.Add(s.Message, new Color32(225, 25, 25, 255));
            if (p.room != null)
            {
                PlayerSound.At(p, Audio.TerraSoundID.PlayerKilled);
                DeathBurst.Spawn(p);
            }
            Log.Info($"terra death: '{source ?? "none"}' -> {s.Message}; respawn in {s.Total} ticks");
        }

        private static void Tick(RainWorldGame game)
        {
            State s = Current;
            if (s == null) return;
            if (s.Game != game) { Current = null; return; }
            if (game.GamePaused || s.Respawning) return;
            foreach (AbstractCreature ac in game.Players)
                if (ac.realizedCreature is Player p)
                    for (int i = p.grabbedBy.Count - 1; i >= 0; i--) p.grabbedBy[i].Release();
            if (++s.Ticks >= s.Total) Respawn(game, s);
        }

        private static void Respawn(RainWorldGame game, State s)
        {
            if (game.manager.upcomingProcess != null) return;
            if (Online.OnlineModule.InLobby) { RespawnOnline(game, s); return; }
            s.Respawning = true;
            Projectiles.MinionRespawner.Arm();
            HUD.TextPrompt prompt = game.cameras[0].hud?.textPrompt;
            if (prompt != null)
            {
                prompt.deathRoom = s.Room;
                prompt.deathPos = s.Pos;
            }
            game.GetStorySession.saveState.SessionEnded(game, false, false);
            game.manager.menuSetup.startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.Load;
            game.manager.RequestMainProcessSwitch(ProcessManager.ProcessID.Game);
            Log.Info("terra death: respawning from the last save");
        }

        private static void RespawnOnline(RainWorldGame game, State s)
        {
            Player p = TerraPlayers.Local(game);
            if (!TerraPlayers.Any(game, x => !x.dead && !PlayerHealth.For(x).Dead))
            {
                if (Online.OnlineModule.IsHost)
                {
                    s.Respawning = true;
                    game.GoToDeathScreen();
                    Log.Info("terra death: everyone is down, back to the last save");
                }
                else s.Ticks = s.Total - 40;
                return;
            }
            Current = null;
            TerraInput.Frozen = false;
            if (p == null) return;
            PlayerHealth h = PlayerHealth.For(p);
            h.SetLife(h.MaxLife);
            h.Immune = Mathf.RoundToInt(ContentDb.Float(DeathText.Config, "respawnImmuneSeconds", 3f) * 40f);
            string shelter = NearestShelter(p);
            if (shelter != null) WorldSys.RoomWarp.Start(p, shelter, r => Developer.DeveloperTravel.Landing(r, null));
            Log.Info($"terra death: respawned online at {shelter ?? p.room?.abstractRoom.name}");
        }

        private static string NearestShelter(Player p)
        {
            World w = p.room?.world;
            if (w == null) return null;
            Vector2 at = p.room.abstractRoom.mapPos;
            string best = null;
            float bestD = float.MaxValue;
            foreach (AbstractRoom a in w.abstractRooms)
            {
                if (a == null || !a.shelter || a.gate || w.DisabledMapRooms.Contains(a.name)) continue;
                float d = (a.mapPos - at).sqrMagnitude;
                if (d < bestD) { bestD = d; best = a.name; }
            }
            return best;
        }
    }
}
