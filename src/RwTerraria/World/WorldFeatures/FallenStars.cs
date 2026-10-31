using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 坠落之星：区域配置 starfall 的区域入夜后，在玩家所在房间从顶上开天的列落下；冬眠结算时地上的全部消失。
    // 入夜只看全局时刻（周期结束后过黄昏，同 Phenomena.Night），不要求房间带 DayNight 效果：雨世界高墙的房间都没有该效果。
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
            string region = room?.world?.region?.name;
            return region == null ? 0 : ContentDb.Int(Stages.Region(region), "starfall", 0);
        }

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
                float x = Random.Range(0, 15) == 0 ? px + Random.Range(-640f, 640f) : Random.Range(16f, g.Width * 16f - 16f);
                int sx = Mathf.FloorToInt(x / 16f);
                if (sx < 1 || sx >= g.Width - 1 || g.Solid(sx, g.Height - 1) || g.Solid(sx, g.Height - 2)) continue;
                float vx = Random.Range(-100, 101), vy = Random.Range(0, 200) + 100;
                Vector2 v = new Vector2(vx, vy) * (12f / Mathf.Sqrt(vx * vx + vy * vy));
                Proj s = ProjectileHost.For(p).Spawn(StarProj, new Vector2(x, 10f), v, Damage, 10f, 0, null);
                if (s != null) AutoTest.Runner.Trace($"star falls in {p.room.abstractRoom.name} at x {x:0}");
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

    /// <summary>伤害 &gt; 500 的落星（天上落下的）掉坠落之星；星星炮的不掉。</summary>
    [ProjTypes(FallenStars.StarProj)]
    internal sealed class FallenStarDrop : ProjType
    {
        internal override bool OnKill(Proj p)
        {
            FineGrid g = FineGrid.For(p.Room);
            if (p.Damage > 500 && g != null && p.Center.x >= 0f && p.Center.y >= 0f && p.Center.x < g.Width * 16f && p.Center.y < g.Height * 16f)
            {
                WorldItem.Spawn(p.Room, p.Center, FallenStars.Item, 1);
                AutoTest.Runner.Trace($"fallen star lands at ({p.Center.x:0},{p.Center.y:0})");
            }
            return false;
        }
    }
}
