using System;
using System.Collections.Generic;
using System.IO;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Saves
{
    // 临时存档：单人中途退出时记下现场，下次进世界读一次即删。
    internal static class Suspend
    {
        private const string File = "suspend.json";
        private static Dictionary<string, object> _resume;
        private static float _resumeStarted;
        private static bool _warping;
        private static MoreSlugcats.FadeOut _cover;

        private static string PathOf => Path.Combine(TerraSession.World.Dir, File);

        internal static void Enable()
        {
            Application.quitting += () =>
            {
                if (Custom.rainWorld?.processManager?.currentMainLoop is RainWorldGame game) Write(game);
            };
            On.PlayerProgression.GetOrInitiateSaveState += (orig, self, name, game, setup, asDeathOrQuit) =>
            {
                if (game == null || self.currentSaveState != null || !TerraSession.Active || !TryTake(out Dictionary<string, object> d)) return orig(self, name, game, setup, asDeathOrQuit);
                CharacterData c = CharacterData.FromJson(ContentDb.Str(d, "character", ""));
                // 换了角色，或角色退出后在别处冬眠过：只用一半现场会复制物品，整份作废，世界与角色都回到各自上次冬眠
                if (c.Id != CharacterStore.Current.Id || c.Saves != CharacterStore.Current.Saves)
                {
                    Log.Info($"suspend: discarded (character {c.Id}#{c.Saves}, playing {CharacterStore.Current.Id}#{CharacterStore.Current.Saves})");
                    return orig(self, name, game, setup, asDeathOrQuit);
                }
                self.currentSaveState = new SaveState(name, self);
                self.currentSaveState.LoadGame(ContentDb.Str(d, "save", ""), game);
                if (asDeathOrQuit) self.SaveDeathPersistentDataOfCurrentState(true, true);
                CharacterStore.Resume(c);
                _resume = d;
                _cover = null;
                _resumeStarted = Time.realtimeSinceStartup;
                Log.Info($"suspend: resumed {ContentDb.Str(d, "region", "")}/{ContentDb.Str(d, "room", "")}");
                return self.currentSaveState;
            };
            On.RainWorldGame.Update += (orig, game) =>
            {
                orig(game);
                if (_resume != null) Resume(game);
            };
        }

        internal static bool Possible(RainWorldGame game)
        {
            Player p = TerraPlayers.Local(game);
            return TerraSession.Active && game.IsStorySession && !Online.OnlineModule.InLobby && !AutoTest.Runner.OwnsSession
                && game.manager.upcomingProcess == null && game.overWorld.worldLoader == null && _resume == null
                && p?.room != null && !p.dead && !PlayerHealth.For(p).Dead && !EchoPowers.Lingering(p) && !p.inShortcut && TerraDeath.Current == null
                && (!RoomWarp.Busy || RoomWarp.CanCancel) && (!RegionWarp.Busy || RegionWarp.CanCancel) && !Progression.Gates.Cycling(p.room) && !(p.room.shelterDoor?.IsClosing ?? false);
        }

        internal static void Write(RainWorldGame game)
        {
            if (!Possible(game)) return;
            RegionWarp.Cancel();
            if (RoomWarp.CanCancel) RoomWarp.Cancel();
            try
            {
                Player p = TerraPlayers.Local(game);
                UI.NpcUi.ReturnSlots(p);
                SaveState save = game.GetStorySession.saveState;
                WorldRefresh.SaveAll(game, save);
                Npcs.NpcWorld.For(game)?.WriteTo(save);
                CharacterStore.Capture(game);
                RainCycle rc = game.world.rainCycle;
                var d = new Dictionary<string, object>
                {
                    ["version"] = SaveVersion.Stamp,
                    ["save"] = save.SaveToString(),
                    ["character"] = CharacterStore.Current.ToJson(),
                    ["region"] = p.room.world.region.name,
                    ["room"] = p.room.abstractRoom.name,
                    ["x"] = p.mainBodyChunk.pos.x,
                    ["y"] = p.mainBodyChunk.pos.y,
                    ["life"] = PlayerHealth.For(p).Life,
                    ["mana"] = PlayerMana.For(p).Mana,
                    ["buffs"] = string.Join(",", PlayerBuffs.For(p).Active.FindAll(b => !(VanillaDataSys.EquipData.Buff(b.Type)?.NoSave ?? false))
                        .ConvertAll(b => b.Type + ":" + Mathf.RoundToInt(b.Time)).ToArray()),
                    ["timer"] = rc.timer,
                    ["cycleLength"] = rc.cycleLength,
                    ["dayNight"] = rc.dayNightCounter,
                };
                StoreDeathRain(game, d);
                FileUtil.WriteAtomic(PathOf, Json.Serialize(d));
                Log.Info($"suspend: saved at {d["region"]}/{d["room"]}, timer {rc.timer}/{rc.cycleLength}");
            }
            catch (Exception e) { Log.Error("suspend: " + e); }
        }

        private static bool TryTake(out Dictionary<string, object> d)
        {
            d = null;
            string path = PathOf;
            if (!System.IO.File.Exists(path)) return false;
            try
            {
                d = Json.Deserialize(System.IO.File.ReadAllText(path)) as Dictionary<string, object>;
                System.IO.File.Delete(path);
            }
            catch (Exception e) { Log.Error("suspend: " + e); d = null; }
            if (d != null && ContentDb.Str(d, "version", "") == SaveVersion.Stamp) return true;
            Log.Info("suspend: discarded (unreadable or from another version)");
            d = null;
            return false;
        }

        // 先在复活点开局再搬回退出的位置，搬完才接上雨的进度，免得在复活点被判可以冬眠；搬的途中复活点用黑幕遮住。
        private static void Resume(RainWorldGame game)
        {
            Player p = TerraPlayers.Local(game);
            if (Time.realtimeSinceStartup - _resumeStarted > 60f) { Log.Error("suspend: gave up moving back"); Restore(game, p); return; }
            if (_cover == null && p?.room != null) p.room.AddObject(_cover = new MoreSlugcats.FadeOut(p.room, Color.black, 20f, false) { fade = 1f, lastFade = 1f });
            if (_warping || p?.room == null || p.inShortcut || !p.room.ReadyForPlayer) return;
            string region = ContentDb.Str(_resume, "region", ""), room = ContentDb.Str(_resume, "room", "");
            var pos = new Vector2(ContentDb.Float(_resume, "x", 0f), ContentDb.Float(_resume, "y", 0f));
            Action<bool, string> done = (ok, error) =>
            {
                if (!ok) Log.Error($"suspend: could not move back to {region}/{room}: {error}");
                Restore(game, TerraPlayers.Local(game));
            };
            string err = string.Equals(region, p.room.world.region.name, StringComparison.OrdinalIgnoreCase)
                ? RoomWarp.Start(p, room, r => pos, done)
                : RegionWarp.Start(p, region, room, r => pos, done: done);
            if (err == "busy") return;
            _warping = true;
            if (err != null) done(false, err);
        }

        internal static void StoreDeathRain(RainWorldGame game, Dictionary<string, object> d)
        {
            GlobalRain rain = game.globalRain;
            if (!game.world.rainCycle.deathRainHasHit || rain.deathRain == null) return;
            d["rainMode"] = rain.deathRain.deathRainMode.value;
            d["rainProgress"] = rain.deathRain.progression;
            d["rainModeTime"] = rain.deathRain.timeInThisMode;
            d["rainIntensity"] = rain.Intensity;
            d["flood"] = rain.flood;
        }

        internal static void ResumeDeathRain(RainWorldGame game, RainCycle rc, Dictionary<string, object> d)
        {
            GlobalRain rain = game.globalRain;
            var saved = new GlobalRain.DeathRain.DeathRainMode(ContentDb.Str(d, "rainMode", ""));
            if (saved.Index < 0) return;
            rain.InitDeathRain();
            rc.deathRainHasHit = true;
            rain.deathRain.deathRainMode = saved;
            rain.deathRain.progression = ContentDb.Float(d, "rainProgress", 0f);
            rain.deathRain.timeInThisMode = ContentDb.Float(d, "rainModeTime", rain.deathRain.timeInThisMode);
            rain.Intensity = ContentDb.Float(d, "rainIntensity", rain.Intensity);
            rain.flood = ContentDb.Float(d, "flood", rain.flood);
        }

        private static void Restore(RainWorldGame game, Player p)
        {
            Dictionary<string, object> d = _resume;
            _resume = null;
            _warping = false;
            // 跨区域时 RegionWarp 自己淡入；同一世界里（换房或没搬成）由这里淡入
            if (_cover != null && p?.room != null && _cover.room?.world == p.room.world) p.room.AddObject(new MoreSlugcats.FadeOut(p.room, Color.black, 20f, true));
            _cover?.Destroy();
            _cover = null;
            RainCycle rc = game.world.rainCycle;
            rc.cycleLength = ContentDb.Int(d, "cycleLength", rc.cycleLength);
            rc.timer = ContentDb.Int(d, "timer", rc.timer);
            rc.dayNightCounter = ContentDb.Int(d, "dayNight", rc.dayNightCounter);
            rc.preTimer = 0;
            if (d.ContainsKey("rainMode")) ResumeDeathRain(game, rc, d);
            if (p == null) return;
            PlayerHealth h = PlayerHealth.For(p);
            h.Life = Mathf.Clamp(ContentDb.Int(d, "life", h.Life), 1, h.MaxLife);
            PlayerMana m = PlayerMana.For(p);
            m.Mana = Mathf.Clamp(ContentDb.Int(d, "mana", m.Mana), 0, m.ManaMax2);
            PlayerBuffs buffs = PlayerBuffs.For(p);
            foreach (string b in ContentDb.Str(d, "buffs", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = b.Split(':');
                if (kv.Length == 2 && int.TryParse(kv[0], out int type) && int.TryParse(kv[1], out int time) && !buffs.Has(type))
                    buffs.Active.Add(new PlayerBuffs.Buff { Type = type, Time = time });
            }
        }
    }
}
