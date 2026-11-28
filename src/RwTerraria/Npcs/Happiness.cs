using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;
using RwTerraria.PlayerSys;

namespace RwTerraria.Npcs
{
    /// <summary>价格倍率与心情台词；没有生物群系，不算群系好恶。</summary>
    internal static class Happiness
    {
        internal struct Mood
        {
            internal float Adjust;
            internal string Report;
        }

        internal static readonly Mood Neutral = new Mood { Adjust = 1f, Report = "" };

        private static readonly (string Key, string Kind, float Mult)[] Relations =
            { ("loves", "LoveNPC", 0.88f), ("likes", "LikeNPC", 0.94f), ("dislikes", "DislikeNPC", 1.06f), ("hates", "HateNPC", 1.12f) };

        internal static Mood Of(TownNpc n)
        {
            Resident me = n.R;
            string prefix = "TownNPCMood_" + n.Def.NameKey + ".";
            var report = new List<string>();
            float adj = 1f;
            Vector2 at = Tile(n.World, me);
            if (me.Homeless) { report.Add(TerraLang.Get(prefix + "NoHome")); adj = 1000f; }
            else if (Vector2.Distance(at, new Vector2(n.CenterX / TerraTiles.Tile, (n.Pos.y + TownNpc.H / 2f) / TerraTiles.Tile)) > 120f)
            {
                report.Add(TerraLang.Get(prefix + "FarFromHome"));
                adj = 1000f;
            }
            var near = new HashSet<string>();
            int village = 0;
            foreach (Resident o in n.World.Residents)
            {
                if (o == me || !o.Alive || o.Room != me.Room || o.Def == null) continue;
                float d = Vector2.Distance(at, Tile(n.World, o));
                if (d < 25f) near.Add(o.Id);
                else if (d < 120f) village++;
            }
            if (near.Count > 3)
            {
                for (int i = 3; i < near.Count; i++) adj *= 1.05f;
                report.Add(TerraLang.Get(prefix + (near.Count > 6 ? "HateCrowded" : "DislikeCrowded")));
            }
            if (near.Count <= 2 && village < 4)
            {
                report.Add(TerraLang.Get(prefix + "LoveSpace"));
                adj *= 0.95f;
            }
            foreach (var (key, kind, mult) in Relations)
                foreach (object id in ContentDb.List(n.Def.Raw, key))
                {
                    string who = System.Convert.ToString(id);
                    if (!near.Contains(who)) continue;
                    report.Add(TerraLang.Get(prefix + kind).Replace("{NPCName}", n.World.Get(who)?.FullName ?? NpcDefs.Get(who)?.TypeName ?? who));
                    adj *= mult;
                }
            if (report.Count == 0) report.Add(TerraLang.Get(prefix + "Content"));
            adj = Mathf.Round(Mathf.Clamp(adj, 0.75f, 1.5f) * 100f) / 100f;
            return new Mood { Adjust = adj, Report = string.Join(" ", report.ToArray()) };
        }

        private static Vector2 Tile(NpcWorld w, Resident r)
        {
            if (!r.Homeless) return new Vector2(r.HomeX, r.HomeY);
            if (w.Live.TryGetValue(r, out TownNpc live) && !live.slatedForDeletetion) return new Vector2(live.CenterX / TerraTiles.Tile, (live.Pos.y + TownNpc.H / 2f) / TerraTiles.Tile);
            return new Vector2(r.X / TerraTiles.Tile, (r.Y - TownNpc.H / 2f) / TerraTiles.Tile);
        }
    }
}
