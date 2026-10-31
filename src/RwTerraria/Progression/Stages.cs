using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 阶段 = 业力上限等级（1 起，等级 n = 雨世界 karmaCap n-1），最高 maxStage。上限随冬眠存档：冬眠成功或里程碑（SaveFlags.Milestone）时作数，死亡回退。
    internal static class Stages
    {
        private static Dictionary<string, object> Cfg => ContentDb.Game;
        private static readonly Dictionary<string, Dictionary<string, object>> Regions = new Dictionary<string, Dictionary<string, object>>();

        internal static int StartCap => ContentDb.Int(Cfg, "startCap", 1);
        internal static int MaxCap => Mathf.Clamp(ContentDb.Int(Cfg, "maxCap", 10), 1, 10);
        internal static int MaxStage => ContentDb.Layers.MaxStage;
        internal static int DefaultTier => ContentDb.Int(Cfg, "defaultTier", 6);
        /// <summary>打败的 Boss 过几个周期重生；单个 Boss 可覆盖。</summary>
        internal static int BossRespawnCycles => ContentDb.Int(Cfg, "bossRespawnCycles", 3);
        /// <summary>[最小, 最大]；每次刷新后在其中随机取下一次。</summary>
        internal static int[] RefreshCycles
        {
            get
            {
                int[] r = ContentDb.Ints(Cfg, "refreshCycles");
                if (r.Length != 2) return new[] { 1, 2 };
                int lo = Math.Max(1, r[0]);
                return new[] { lo, Math.Max(lo, r[1]) };
            }
        }

        internal static void Enable()
        {
            On.DeathPersistentSaveData.ctor += (orig, self, slugcat) =>
            {
                orig(self, slugcat);
                // 读档时 FromString 会覆盖，这里只决定新游戏
                self.karmaCap = StartCap - 1;
                self.karma = Math.Min(self.karma, self.karmaCap);
            };
            // 按死亡写盘（死亡、饿着冬眠、每周期开局的预写）只让磁盘回退；内存里接着玩的状态不动，真死亡时会从磁盘重读
            On.DeathPersistentSaveData.SaveToString += (orig, self, died, quit) =>
            {
                if (!died) return orig(self, died, quit);
                int cap = self.karmaCap, karma = self.karma;
                string undo = SaveFlags.Value(self, UndoKey);
                Undo(self);
                string s = orig(self, died, quit);
                self.karmaCap = cap;
                self.karma = karma;
                SaveFlags.SetValue(self, UndoKey, undo);
                return s;
            };
            On.DeathPersistentSaveData.FromString += (orig, self, s) =>
            {
                orig(self, s);
                Undo(self);
            };
            On.PlayerProgression.SaveWorldStateAndProgression += (orig, self, malnourished) =>
            {
                if (!malnourished) SaveFlags.SetValue(self.currentSaveState?.deathPersistentSaveData, UndoKey, null);
                return orig(self, malnourished);
            };
            On.SaveState.GhostEncounter += (orig, self, ghost, rw) =>
            {
                int cap = self.deathPersistentSaveData.karmaCap;
                orig(self, ghost, rw);
                self.deathPersistentSaveData.karmaCap = cap;
                self.deathPersistentSaveData.karma = Math.Min(self.deathPersistentSaveData.karma, cap);
            };
        }

        internal static int RegionTier(string region) => ContentDb.Layers.RegionTier(region);

        internal static Dictionary<string, object> Region(string code, int tier = 0)
        {
            if (tier <= 0) tier = Tier();
            string key = code + "@" + tier;
            if (!Regions.TryGetValue(key, out Dictionary<string, object> d))
            {
                d = ContentDb.Layers.Region(code, tier);
                if (ContentDb.Str(d, "requires") == "msc" && !ModManager.MSC) d = new Dictionary<string, object>();
                Regions[key] = d;
            }
            return d;
        }

        internal static int EntryTier(string region, string gate) => ContentDb.Layers.EntryTier(region, gate);

        internal static DeathPersistentSaveData Data(RainWorldGame game) =>
            game != null && game.session is StoryGameSession s ? s.saveState.deathPersistentSaveData : null;

        internal static int Cycle(RainWorldGame game = null) =>
            (game ?? CurrentGame)?.session is StoryGameSession s ? s.saveState.cycleNumber : 0;

        internal static RainWorldGame CurrentGame => Custom.rainWorld?.processManager?.currentMainLoop as RainWorldGame;

        private static RainWorldGame _overrideGame;
        private static int _overrideStage;
        internal static bool HasOverride(RainWorldGame game) => _overrideGame == game && _overrideStage > 0;
        internal static void SetOverride(RainWorldGame game, int stage)
        {
            _overrideGame = stage > 0 ? game : null;
            _overrideStage = stage > 0 ? Mathf.Clamp(stage, 1, MaxStage) : 0;
        }
        internal static int ActualTier(RainWorldGame game = null)
        {
            DeathPersistentSaveData d = Data(game ?? CurrentGame);
            return d == null ? 1 : Math.Min(d.karmaCap + 1, MaxStage);
        }

        internal static int Tier(RainWorldGame game = null)
        {
            game = game ?? CurrentGame;
            return HasOverride(game) ? _overrideStage : ActualTier(game);
        }

        /// <summary>阶段的等效成长级数（game.json 的 growthSteps，缺项为阶段 − 1）。</summary>
        internal static int GrowthStep(int tier)
        {
            int[] t = ContentDb.Ints(Cfg, "growthSteps");
            int i = Mathf.Clamp(tier, 1, MaxStage) - 1;
            return i < t.Length ? t[i] : i;
        }

        internal static float GrowthDefault(string stat) => ContentDb.Float(ContentDb.Obj(Cfg, "growth"), stat, 0f);

        private const string UndoKey = "capUndo";

        private static void Undo(DeathPersistentSaveData d)
        {
            string[] v = SaveFlags.Value(d, UndoKey)?.Split(',');
            if (v == null) return;
            SaveFlags.SetValue(d, UndoKey, null);
            if (v.Length != 2 || !int.TryParse(v[0], out int cap) || !int.TryParse(v[1], out int karma)) return;
            Log.Info($"stages: rolling karma cap back {d.karmaCap + 1} -> {cap + 1}, karma {karma + 1}");
            d.karmaCap = cap;
            d.karma = Math.Min(karma, cap);
        }

        /// <summary>只升不降，业力加满到新上限；tier ≥ MaxCap 即雨世界的业力上限最大值。</summary>
        internal static void RaiseCap(RainWorldGame game, int tier)
        {
            DeathPersistentSaveData d = Data(game);
            if (d == null) return;
            int before = d.karmaCap + 1;
            if (SaveFlags.InMilestone) SaveFlags.SetValue(d, UndoKey, null);
            else if (tier > before && SaveFlags.Value(d, UndoKey) == null) SaveFlags.SetValue(d, UndoKey, d.karmaCap + "," + d.karma);
            d.karmaCap = Mathf.Clamp(Math.Max(d.karmaCap, tier - 1), 0, MaxCap - 1);
            d.karma = d.karmaCap;
            foreach (RoomCamera cam in game.cameras)
                if (cam.hud?.karmaMeter != null)
                {
                    cam.hud.karmaMeter.UpdateGraphic();
                    cam.hud.karmaMeter.forceVisibleCounter = Math.Max(cam.hud.karmaMeter.forceVisibleCounter, 200);
                }
            Log.Info($"stages: karma cap now {d.karmaCap + 1}, karma {d.karma + 1}");
        }

        internal static int ParseCap(string s) =>
            string.Equals(s, "max", StringComparison.OrdinalIgnoreCase) ? MaxCap : int.TryParse(s, out int n) ? n : 0;

        internal static int ParseStage(string s) =>
            string.Equals(s, "max", StringComparison.OrdinalIgnoreCase) ? MaxStage : int.TryParse(s, out int n) ? n : 0;
    }
}
