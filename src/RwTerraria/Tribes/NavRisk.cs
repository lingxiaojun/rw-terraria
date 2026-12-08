using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 会抓猫的植物（触手草、杆拟态）按位置和醒度折成风险
    internal static class NavWorms
    {
        internal const float Lethal = 1e5f;
        internal static float Rate(float h) => h * Lethal;

        internal sealed class Plants { internal int Version; internal long At = -1; internal (Vector2 a, Vector2 b, float r, float w)[] Parts = new (Vector2, Vector2, float, float)[0]; internal string State = ""; }
        private static readonly GameTable<Room, Plants> plants = new GameTable<Room, Plants>();

        // 主线程每拍至多刷新一次，后台只读刷新好的那份
        internal static Plants PlantsOf(Room room, bool refresh = false)
        {
            Plants pl = plants.GetOrCreateValue(room);
            if (!refresh) return pl;
            long now = room.game.clock;
            lock (pl)
            {
                if (pl.At == now) return pl;
                pl.At = now;
                var found = room.abstractRoom.creatures.Select(a => a.realizedCreature).Where(c => c != null && c.room == room && !c.dead && (c is PoleMimic || c is TentaclePlant)).ToList();
                string state = string.Join(",", found.Select(c => c.abstractCreature.ID.number + ":" + (c is PoleMimic m ? Mathf.RoundToInt(m.WakeUp * 4f) : 0)));
                if (state == pl.State) return pl;
                var parts = new List<(Vector2, Vector2, float, float)>();
                foreach (Creature c in found)
                    if (c is TentaclePlant t) parts.Add((t.rootPos, t.rootPos, t.tentacle.idealLength, CatHunt.W("clutchKelp")));
                    else if (c is PoleMimic m)
                    {
                        float r = Mathf.Lerp(14f, 20f + 5f * m.WakeUp, m.AnyWakeUp) + m.WakeUp * CatHunt.W("mimicSpread"), w = Mathf.Lerp(CatHunt.W("clutchPole"), CatHunt.W("clutchMimic"), m.WakeUp);
                        var ch = m.tentacle.tChunks;
                        for (int i = 0; i < ch.Length; i++) parts.Add((i == 0 ? m.rootPos : ch[i - 1].pos, ch[i].pos, r, w));
                    }
                pl.Parts = parts.ToArray(); pl.State = state; pl.Version++;
                return pl;
            }
        }

        internal static float PlantShares(Plants pl, float rad0, float rad1, Vector2 head, Vector2 foot)
        {
            if (pl.Parts.Length == 0) return 0f;
            float rad = Mathf.Max(rad0, rad1), n = 0f;
            foreach (var (a, b, r, w) in pl.Parts) if (Custom.DistLess(Custom.ClosestPointOnLineSegment(a, b, head), head, r + rad) || Custom.DistLess(Custom.ClosestPointOnLineSegment(a, b, foot), foot, r + rad)) n = Mathf.Max(n, w);
            return n;
        }
    }
}
