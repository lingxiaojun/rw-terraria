using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;

namespace RwTerraria.Bosses
{
    /// <summary>Boss 层（boss.json）：场地、触发与重生；身体、数值与招式在 monster.json。</summary>
    internal sealed class BossDef
    {
        internal string Id, Region, Room, Trigger;
        internal int DpsCap;
        internal bool PhaseFloor;
        internal int RespawnCycles;
        internal bool NoRespawn;
        internal bool Milestone;
        internal bool Solo;
        internal List<object> OnDefeat;
        internal IntVector2? Spawn;
        internal int Den = -1;
        /// <summary>脱战与出场走哪里：den 最近的巢、sky 天空出口、exit 最近的房间出口。</summary>
        internal string Home;
        internal List<Dictionary<string, object>> Phases = new List<Dictionary<string, object>>();
        internal int[] AllowPlace;
        internal bool Resident;
        internal Dictionary<string, object> Raw;

        internal string Name => CreatureNames.Get(Id);

        internal MonsterDef MonsterDef => MonsterDefs.Get(Id, Region);

        internal DropEntry Drops => MonsterDef?.Drops ?? new DropEntry(0);

        internal bool InRegion(string region) => region == Region;

        internal static BossDef Parse(string id, Dictionary<string, object> d)
        {
            var def = new BossDef
            {
                Raw = d,
                Id = id,
                Region = ContentDb.Str(d, "region", ""),
                Room = ContentDb.Str(d, "room", ""),
                Trigger = ContentDb.Str(d, "trigger", "enter"),
                RespawnCycles = ContentDb.Int(d, "respawnCycles", Progression.Stages.BossRespawnCycles),
                NoRespawn = ContentDb.Bool(d, "noRespawn"),
                Milestone = ContentDb.Bool(d, "milestone"),
                Solo = ContentDb.Bool(d, "solo"),
                OnDefeat = ContentDb.List(d, "onDefeat"),
                Den = ContentDb.Int(d, "den", -1),
                Home = ContentDb.Str(d, "home", null),
                DpsCap = ContentDb.Int(d, "dpsCap", 0),
                PhaseFloor = ContentDb.Bool(d, "phaseFloor"),
            };
            int[] spawn = ContentDb.Ints(d, "spawn");
            if (spawn.Length == 2) def.Spawn = new IntVector2(spawn[0], spawn[1]);
            foreach (object p in ContentDb.List(d, "phases"))
                if (p is Dictionary<string, object> pd) def.Phases.Add(pd);
            def.AllowPlace = ContentDb.Ints(ContentDb.Obj(d, "arena"), "allowPlace");
            def.Resident = ContentDb.Bool(d, "resident");
            return def;
        }
    }
}
