using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 现象层：泰拉怪在玩家所在与相邻房间按区域条件刷出，不存档、离远就消散；刷什么由怪的 appear 决定，参数见 base/phenomena.json。
    internal static partial class Phenomena
    {
        internal sealed class Settings
        {
            internal int SpawnRate = 600, MaxPerRoom = 2, Attempts = 30;
            internal float MinDistance = 30f, HomeRadius = 30f, DespawnDistance = 120f;
            internal float Margin = 4f;
            internal float DespawnSeconds = 10f;
        }

        private sealed class Live
        {
            internal AbstractCreature Ac;
            internal int Away;
        }

        /// <summary>总开关：自动测试缺省关，怪物测试器里关。</summary>
        internal static bool Enabled = true;
        internal static Settings Config = Load();
        private static System.Random _rng = new System.Random();
        private static readonly List<Live> Spawned = new List<Live>();
        private static RainWorldGame _game;
        private static float _acc;

        internal static Settings Load()
        {
            Dictionary<string, object> d = ContentDb.Read("base/phenomena.json");
            var s = new Settings();
            if (d == null) return s;
            s.SpawnRate = Mathf.Max(1, ContentDb.Int(d, "spawnRate", s.SpawnRate));
            s.MaxPerRoom = ContentDb.Int(d, "maxPerRoom", s.MaxPerRoom);
            s.Attempts = ContentDb.Int(d, "attempts", s.Attempts);
            s.MinDistance = ContentDb.Float(d, "minDistance", s.MinDistance);
            s.HomeRadius = ContentDb.Float(d, "homeRadius", s.HomeRadius);
            s.DespawnDistance = ContentDb.Float(d, "despawnDistance", s.DespawnDistance);
            s.Margin = ContentDb.Float(d, "margin", s.Margin);
            s.DespawnSeconds = ContentDb.Float(d, "despawnSeconds", s.DespawnSeconds);
            return s;
        }

        // 只有带 DayNight 效果的房间有夜晚：周期结束后过黄昏即为夜里。
        internal static bool Night(Room room)
        {
            RainCycle rc = room?.world?.rainCycle;
            if (rc == null || room.roomSettings.GetEffectAmount(RoomSettings.RoomEffect.Type.DayNight) <= 0f) return false;
            return rc.timer >= rc.cycleLength && rc.dayNightCounter >= NightCounter;
        }

        private const float NightCounter = 1320f * 1.47f;

        internal static void Enable()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (!self.GamePaused && self.IsStorySession) Tick(self);
            };
        }

        internal static List<AbstractCreature> Current()
        {
            var l = new List<AbstractCreature>();
            foreach (Live x in Spawned) l.Add(x.Ac);
            return l;
        }

        private static void Tick(RainWorldGame game)
        {
            if (game != _game)
            {
                _game = game;
                Spawned.Clear();
                _acc = 0f;
            }
            Player p = PlayerSys.TerraPlayers.Local(game);
            if (p?.room == null || p.dead) p = null;
            Cleanup(p);
            if (p == null || !Enabled || Progression.Aftermath.Closed(game) || Unsafe(p.room) || game.cameras[0].room != p.room) return;
            int rate = Meteorites.Zone(p.room) ? Mathf.Max(1, (int)(Config.SpawnRate * 0.4)) : Config.SpawnRate;
            for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f)
                if (_rng.Next(rate) == 0) TrySpawn(p);
        }
    }
}
