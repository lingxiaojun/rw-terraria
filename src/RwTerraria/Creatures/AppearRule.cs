using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Creatures
{
    // 现象层出现条件（monster.json 的 appear 项）。
    internal sealed class AppearRule
    {
        internal string[] Regions, Subregions;
        internal string Time;
        internal float Weight;
        internal int Max;
        internal bool Meteorite, NoRain;
        internal object When;

        internal static AppearRule Parse(Dictionary<string, object> d) => new AppearRule
        {
            Regions = ContentDb.Strs(d, "regions"),
            Subregions = ContentDb.Strs(d, "subregions"),
            Time = ContentDb.Str(d, "time", "any"),
            Weight = ContentDb.Float(d, "weight", 1f),
            Max = ContentDb.Int(d, "max", 0),
            Meteorite = ContentDb.Bool(d, "meteorite"),
            NoRain = ContentDb.Bool(d, "noRain"),
            When = ContentDb.Has(d, "when") ? d["when"] : null,
        };

        internal bool Matches(Room room, bool meteorZone)
        {
            if (Meteorite != meteorZone) return false;
            string region = room.world.region?.name ?? "", sub = room.abstractRoom.subregionName ?? "";
            if (Regions.Length > 0 && System.Array.IndexOf(Regions, region) < 0) return false;
            if (Subregions.Length > 0 && System.Array.IndexOf(Subregions, sub) < 0) return false;
            if (NoRain && room.roomSettings.DangerType != RoomRain.DangerType.None) return false;
            if (When != null && !Progression.Conditions.Check(When, room.game)) return false;
            switch (Time)
            {
                case "day": return !Phenomena.Night(room);
                case "night": return Phenomena.Night(room);
                case "worldNight": return WorldSys.FallenStars.Night(room.world);
                default: return true;
            }
        }
    }
}
