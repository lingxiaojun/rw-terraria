using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;

namespace RwTerraria.Saves
{
    // 角色：名字、外观与跟角色走的进度（背包、生命/魔力上限、恶魔之心），一个角色可进任意世界。
    internal sealed class CharacterData
    {
        internal string Id, Name;
        internal PlayerSys.TerraAppearance Look = new PlayerSys.TerraAppearance();
        internal bool Broken;
        internal int MaxLife = WorldSys.LifeCrystals.BaseLife, MaxMana = PlayerSys.PlayerMana.BaseMax;
        internal bool ExtraAccessory;
        internal string Inventory;
        internal DateTime Created, LastPlayed;
        internal string LastWorld;
        internal string SavedBy = SaveVersion.Stamp;
        internal long PendingCoins;
        internal string MigratedFrom;
        internal List<string> MigrationNotes;

        internal static CharacterData New(string name, PlayerSys.TerraAppearance look = null) =>
            new CharacterData { Id = NewId(), Name = name, Look = look ?? new PlayerSys.TerraAppearance(), Created = DateTime.Now, LastPlayed = DateTime.Now };

        internal static string NewId() => DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + UnityEngine.Random.Range(0, 0x10000).ToString("x4");

        internal string ToJson()
        {
            var d = new Dictionary<string, object>
            {
                ["id"] = Id,
                ["savedBy"] = SaveVersion.Stamp,
                ["name"] = Name,
                ["appearance"] = Look.Template(),
                ["maxLife"] = MaxLife,
                ["maxMana"] = MaxMana,
                ["extraAccessory"] = ExtraAccessory,
                ["created"] = Stamp(Created),
                ["lastPlayed"] = Stamp(LastPlayed),
            };
            if (Inventory != null) d["inventory"] = Inventory;
            if (LastWorld != null) d["lastWorld"] = LastWorld;
            if (PendingCoins > 0) d["pendingCoins"] = PendingCoins;
            return Json.Serialize(d);
        }

        internal static CharacterData FromJson(string json)
        {
            var d = Json.Deserialize(json) as Dictionary<string, object> ?? throw new FormatException("character file is not a JSON object");
            var c = new CharacterData
            {
                Id = ContentDb.Str(d, "id", null) ?? NewId(),
                Name = ContentDb.Str(d, "name", ""),
                MaxLife = UnityEngine.Mathf.Clamp(ContentDb.Int(d, "maxLife", WorldSys.LifeCrystals.BaseLife), WorldSys.LifeCrystals.BaseLife, WorldSys.LifeFruits.LifeCap),
                MaxMana = UnityEngine.Mathf.Clamp(ContentDb.Int(d, "maxMana", PlayerSys.PlayerMana.BaseMax), PlayerSys.PlayerMana.BaseMax, PlayerSys.PlayerMana.CrystalCap),
                ExtraAccessory = ContentDb.Bool(d, "extraAccessory"),
                Inventory = ContentDb.Str(d, "inventory", null),
                Created = Parse(ContentDb.Str(d, "created", null)),
                LastPlayed = Parse(ContentDb.Str(d, "lastPlayed", null)),
                LastWorld = ContentDb.Str(d, "lastWorld", null),
                SavedBy = ContentDb.Str(d, "savedBy", SaveVersion.Baseline),
                PendingCoins = d.TryGetValue("pendingCoins", out object pc) ? Convert.ToInt64(pc, CultureInfo.InvariantCulture) : 0,
            };
            Dictionary<string, object> look = ContentDb.Obj(d, "appearance");
            if (look != null) c.Look.Apply(look, false);
            return c;
        }

        private static string Stamp(DateTime t) => t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        private static DateTime Parse(string s) =>
            s != null && DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) ? t : DateTime.MinValue;
    }
}
