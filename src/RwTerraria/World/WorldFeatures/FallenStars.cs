using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 坠落之星：入夜后（只看全局时刻，有的房间没有 DayNight 效果）在玩家所在的有雨房间落下，冬眠结算时消失。
    internal static class FallenStars
    {
        internal const int StarProj = 12, Item = 75, Damage = 1000;

        private static float _acc;

        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.room != null && PlayerSys.TerraBody.Of(self) != null && !self.dead) Tick(self);
            };
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                if (survived) Dawn(game);
                orig(self, game, survived, malnourished);
            };
        }

        internal static int Rate(Room room)
        {
            if (room?.world?.region == null || !Rains(room)) return 0;
            return ContentDb.Int(ContentDb.Game, "starfall", 0);
        }

        private static bool Rains(Room room)
        {
            RoomRain.DangerType t = room.roomSettings.DangerType;
            return room.roomRain?.rainReach != null && t != RoomRain.DangerType.None && t != RoomRain.DangerType.Flood;
        }

        private static int Reach(Room room, float x) =>
            room.roomRain.rainReach[Mathf.Clamp(room.GetTilePosition(new Vector2(x * TerraScale.Px, 0f)).x, 0, room.TileWidth - 1)];

        private static void Tick(Player p)
        {
            int rate = Rate(p.room);
            if (rate <= 0 || !Night(p.room.world) || Aftermath.Closed(p.room.game)) return;
            float chance = Boost(p.room.game) / rate;
            for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f)
                if (Random.value < chance) Fall(p);
        }

        internal static bool Night(World world)
        {
            RainCycle rc = world?.rainCycle;
            return rc != null && rc.timer >= rc.cycleLength && rc.dayNightCounter >= 1320f * 1.47f;
        }

        private static float Boost(RainWorldGame game)
        {
            var r = new System.Random(WorldGen.Hash(WorldGen.Seed(game), "starfall:" + Stages.Cycle(game)));
            if (r.Next(10) == 0) return r.Next(300, 501) * 0.01f;
            if (r.Next(3) == 0) return r.Next(100, 151) * 0.01f;
            return 1f;
        }

        internal static Proj Fall(Player p)
        {
            FineGrid g = FineGrid.For(p.room);
            float px = p.mainBodyChunk.pos.x / TerraScale.Px;
            for (int tries = 0; tries < 8; tries++)
            {
                float x = Random.Range(0, 15) == 0 ? px + Random.Range(-640f, 640f) : Random.Range(1f, g.Width - 1f) * TerraTiles.Tile;
                int sx = Mathf.FloorToInt(x / TerraTiles.Tile);
                if (sx < 1 || sx >= g.Width - 1 || g.Solid(sx, g.Height - 1) || g.Solid(sx, g.Height - 2) || Reach(p.room, x) >= p.room.TileHeight - 1) continue;
                float vx = Random.Range(-100, 101), vy = Random.Range(0, 200) + 100;
                Vector2 v = new Vector2(vx, vy) * (12f / Mathf.Sqrt(vx * vx + vy * vy));
                Proj s = ProjectileHost.For(p).Spawn(StarProj, new Vector2(x, 10f), v, Damage, 10f, null);
                return s;
            }
            return null;
        }

        private static void Dawn(RainWorldGame game)
        {
            int n = 0;
            foreach (WorldItem w in new List<WorldItem>(WorldItem.Live))
                if (w.Stack.Type == Item && !w.slatedForDeletetion) { w.Destroy(); n++; }
            RoomStore store = RoomStore.For(game);
            if (store != null)
                foreach (RoomRecord rec in store.Records) n += rec.Drops.RemoveAll(d => d.Type == Item);
            if (n > 0) Log.Info($"fallen stars: {n} vanished at cycle end");
        }
    }

    /// <summary>伤害 &gt; 500 的是天上落下的星，星星炮的不掉。</summary>
    [ProjTypes(FallenStars.StarProj)]
    internal sealed class FallenStarDrop : ProjType
    {
        internal override bool OnKill(Proj p)
        {
            FineGrid g = FineGrid.For(p.Room);
            if (p.Damage > 500 && g != null && p.Center.x >= 0f && p.Center.y >= 0f && p.Center.x < g.Width * TerraTiles.Tile && p.Center.y < g.Height * TerraTiles.Tile)
            {
                WorldItem.Spawn(p.Room, p.Center, FallenStars.Item, 1);
            }
            return false;
        }
    }
}
