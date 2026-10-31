using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;

namespace RwTerraria.Bosses
{
    /// <summary>Boss 层：场地（或游荡型）、触发、阶段、进程与重生；本体的身体、数值、掉落与招式参数在它指向的怪（monster）上。</summary>
    internal sealed class BossDef
    {
        internal string Id, Region, Room, Trigger;
        internal int Stage;
        internal string[] Regions;
        internal string Monster;
        internal bool Main;
        internal int CapAfter;
        internal int DpsCap;
        internal bool PhaseFloor;
        internal int RespawnCycles;
        internal bool NoRespawn;
        internal bool Milestone;
        internal bool Disabled;
        internal List<object> OnDefeat;
        internal IntVector2? Spawn;
        internal int Den = -1;
        internal List<Dictionary<string, object>> Phases = new List<Dictionary<string, object>>();
        internal int[] AllowPlace;
        internal bool Roam;
        internal int SummonItem;
        internal float Follow;
        internal Dictionary<string, object> Raw;

        internal string Name => CreatureNames.Get(Monster);

        internal MonsterDef MonsterDef => MonsterDefs.Get(Monster, Region);

        internal DropEntry Drops => MonsterDef?.Drops ?? new DropEntry(0);

        internal bool InRegion(string region) => Regions.Length == 0 || System.Array.IndexOf(Regions, region) >= 0;

        internal static BossDef Parse(string dirName, Dictionary<string, object> d)
        {
            var def = new BossDef
            {
                Raw = d,
                Id = ContentDb.Str(d, "id", dirName),
                Stage = ContentDb.Int(d, "stage", 1),
                Region = ContentDb.Has(d, "region") && d["region"] is List<object> ? "" : ContentDb.Str(d, "region", ""),
                Room = ContentDb.Str(d, "room", ""),
                Main = ContentDb.Str(d, "kind", "main") == "main",
                CapAfter = Progression.Stages.ParseCap(ContentDb.Str(d, "capAfter", "0")),
                Trigger = ContentDb.Str(d, "trigger", "enter"),
                RespawnCycles = ContentDb.Int(d, "respawnCycles", Progression.Stages.BossRespawnCycles),
                NoRespawn = ContentDb.Bool(d, "noRespawn"),
                Milestone = ContentDb.Bool(d, "milestone"),
                Disabled = ContentDb.Bool(d, "disabled"),
                OnDefeat = ContentDb.List(d, "onDefeat"),
                Den = ContentDb.Int(d, "den", -1),
                DpsCap = ContentDb.Int(d, "dpsCap", 0),
                PhaseFloor = ContentDb.Bool(d, "phaseFloor"),
            };
            def.Monster = ContentDb.Str(d, "monster", def.Id);
            int[] spawn = ContentDb.Ints(d, "spawn");
            if (spawn.Length == 2) def.Spawn = new IntVector2(spawn[0], spawn[1]);
            foreach (object p in ContentDb.List(d, "phases"))
                if (p is Dictionary<string, object> pd) def.Phases.Add(pd);
            def.AllowPlace = ContentDb.Ints(ContentDb.Obj(d, "arena"), "allowPlace");
            def.Roam = ContentDb.Str(d, "mode", "arena") == "roam";
            // 游荡型的 region 可写区域列表
            def.Regions = def.Region != "" ? new[] { def.Region } : def.Roam ? ContentDb.Strs(d, "region") : new[] { "" };
            def.SummonItem = ContentDb.Int(d, "summonItem", 0);
            def.Follow = ContentDb.Float(d, "follow", 3f);
            return def;
        }
    }
}
