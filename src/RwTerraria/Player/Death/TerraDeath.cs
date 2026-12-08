using RwTerraria.Core;
using RwTerraria.UI;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>玩家死亡的表现与结算；联机时倒下改为等待复活。</summary>
    internal static class TerraDeath
    {
        internal const int RespawnImmune = 120;

        internal sealed class State
        {
            internal RainWorldGame Game;
            internal int Ticks, Total;
            internal string Message;
            internal bool Respawning;

            internal int ImmuneAlpha => Mathf.Min(255, (int)(Ticks * TerraScale.FramesPerTick * 2f));

            internal int SecondsLeft => (int)(1f + Mathf.Max(0, Total - Ticks) * TerraScale.FramesPerTick / 60f);
        }

        internal static State Current { get; private set; }

        internal static bool Downed => Current != null && Online.OnlineModule.InLobby;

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
                Player p = TerraPlayers.Any(self, x => x.isNPC || !PlayerHealth.For(x).Dead) ? null : TerraPlayers.Prefer(self, x => x == _lastHitPlayer);
                if (p == null) { orig(self, grasp); return; }
                Begin(self, p);
                if (!Online.OnlineModule.InLobby) orig(self, grasp);
            };
            On.RainWorldGame.GoToDeathScreen += (orig, self) =>
            {
                Projectiles.MinionRespawner.Arm();
                orig(self);
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                Tick(self);
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                orig(self);
                if (Current?.Game == self) Current = null;
            };
            On.Room.PlaySound_SoundID_BodyChunk += (orig, self, id, chunk) =>
                id == SoundID.UI_Slugcat_Die && Current != null && Current.Game == self.game && chunk?.owner is Player ? null : orig(self, id, chunk);
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                orig(self, cam);
                if (self.owner is Player) self.AddPart(new DeathHud(self));
            };
        }

        internal static void Down(Player p)
        {
            RainWorldGame game = p.abstractCreature.world.game;
            if (Current != null && Current.Game == game) return;
            Begin(game, p);
        }

        private static void Begin(RainWorldGame game, Player p)
        {
            string source = _lastHitPlayer == p ? _lastFatal : null;
            if (source == null && p.bodyChunks[0].pos.y < 0f) source = "Fall";
            _lastHitPlayer = null;
            _lastFatal = null;
            Tombstones.Last = Tombstones.Pick(p);
            var s = new State
            {
                Game = game,
                Total = Mathf.RoundToInt(ContentDb.Float(DeathText.Config, "respawnSeconds", 5f) * 40f),
                Message = DeathText.Build(source),
            };
            Current = s;
            if (Online.OnlineModule.InLobby) game.manager.musicPlayer?.DeathEvent();
            UI.TerraChat.Add(s.Message, new Color32(225, 25, 25, 255));
            if (p.room != null)
            {
                PlayerSound.At(p, Audio.TerraSoundID.PlayerKilled);
                DeathBurst.Spawn(p);
            }
            Log.Info($"terra death: '{source ?? "none"}' -> {s.Message}; tombstone {Tombstones.Last}");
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
            if (TerraPlayers.Local(game) is Player me && me.room != null) RwHolds.BreakFree(me);
            if (++s.Ticks >= s.Total && Downed && game.manager.upcomingProcess == null) RespawnOnline(game, s);
        }

        private static void RespawnOnline(RainWorldGame game, State s)
        {
            Player p = TerraPlayers.Local(game);
            // 要看整个大厅：只看本机加载的玩家会漏掉别的房间的队友
            if (!Online.OnlineModule.AnyoneUp)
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
            if (p == null) return;
            PlayerHealth h = PlayerHealth.For(p);
            h.Revive(h.MaxLife, RespawnImmune);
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
