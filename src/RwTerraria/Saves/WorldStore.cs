using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Saves
{
    // 世界：一个目录 worlds/<id>/，内含雨世界存档 sav（生存者剧情线，雨世界存档机制不变）与 world.json（列表显示用的元数据）。
    internal sealed class WorldInfo
    {
        internal const string MetaFile = "world.json", SaveFile = "sav";

        internal string Id, Name;
        internal WorldChoice Options;
        internal DateTime Created, LastPlayed;
        internal int Cycle, Tier = 1;
        /// <summary>写入 world.json 的 mod 版本；sav 两段另各记各的（见 Migrations），死亡时只写 sav，所以 world.json 可能落后。</summary>
        internal string SavedBy = SaveVersion.Stamp;
        internal string SavNewest, SavOldest;

        internal Dictionary<string, object> Ended;

        internal bool Broken;

        internal bool IsRemote;

        internal static WorldInfo Remote(string name, WorldChoice options) =>
            new WorldInfo { Id = "online", Name = name, Options = options, Created = DateTime.Now, LastPlayed = DateTime.Now, IsRemote = true };

        internal bool TooNew => SaveVersion.TooNew(SavedBy) || SaveVersion.TooNew(SavNewest);

        internal string Oldest => SavOldest ?? SavedBy;

        internal string Dir => Path.Combine(WorldStore.Dir, Id);
        internal bool HasSave => File.Exists(Path.Combine(Dir, SaveFile));

        internal string ToJson()
        {
            var d = new Dictionary<string, object>
            {
                ["id"] = Id,
                ["savedBy"] = SaveVersion.Stamp,
                ["name"] = Name,
                ["options"] = Options.ToString(),
                ["created"] = Created.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["lastPlayed"] = LastPlayed.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["cycle"] = Cycle,
                ["tier"] = Tier,
            };
            if (Ended != null) d["ended"] = Ended;
            return Json.Serialize(d);
        }

        internal static WorldInfo FromJson(string id, string json)
        {
            var d = Json.Deserialize(json) as Dictionary<string, object> ?? throw new FormatException("world file is not a JSON object");
            DateTime.TryParseExact(ContentDb.Str(d, "created", ""), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime created);
            DateTime.TryParseExact(ContentDb.Str(d, "lastPlayed", ""), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime played);
            return new WorldInfo
            {
                Id = id,
                Name = ContentDb.Str(d, "name", id),
                Options = WorldChoice.Parse(ContentDb.Str(d, "options", "")),
                Created = created,
                LastPlayed = played,
                Cycle = ContentDb.Int(d, "cycle", 0),
                Tier = ContentDb.Int(d, "tier", 1),
                SavedBy = ContentDb.Str(d, "savedBy", SaveVersion.Baseline),
                Ended = ContentDb.Obj(d, "ended"),
            };
        }
    }

    internal static class WorldStore
    {
        internal static string Dir => Path.Combine(TerraSession.Root, "worlds");

        internal static List<WorldInfo> List()
        {
            var r = new List<WorldInfo>();
            if (!Directory.Exists(Dir)) return r;
            foreach (string d in Directory.GetDirectories(Dir))
            {
                string id = Path.GetFileName(d);
                WorldInfo w;
                try { w = Read(id); }
                catch (Exception e)
                {
                    Log.Error($"world {id}: {e.Message}");
                    if (FileUtil.RestoreBackup(Path.Combine(d, WorldInfo.MetaFile), s => WorldInfo.FromJson(id, s)))
                    {
                        w = Read(id);
                        Log.Warn($"world {id}: restored world.json from .bak");
                        CharacterStore.Restored.Add(Lang.Get("menu.restored.world", "name", w.Name));
                    }
                    else w = new WorldInfo { Id = id, Name = Lang.Get("menu.broken.name"), Broken = true };
                }
                if (w != null) r.Add(w);
            }
            r.Sort((a, b) => b.LastPlayed.CompareTo(a.LastPlayed));
            return r;
        }

        internal static WorldInfo Read(string id)
        {
            string path = Path.Combine(Path.Combine(Dir, id), WorldInfo.MetaFile);
            if (!File.Exists(path)) return null;
            WorldInfo w = WorldInfo.FromJson(id, File.ReadAllText(path));
            string sav = Path.Combine(w.Dir, WorldInfo.SaveFile);
            if (File.Exists(sav))
            {
                Migrations.PartVersions(File.ReadAllText(sav), out string a, out string b);
                a = a ?? SaveVersion.Baseline;
                b = b ?? SaveVersion.Baseline;
                w.SavNewest = SaveVersion.Newer(a, b);
                w.SavOldest = SaveVersion.Older(a, b);
            }
            return w;
        }

        internal static WorldInfo Create(string name, WorldChoice options, string id = null)
        {
            var w = new WorldInfo { Id = id ?? CharacterData.NewId(), Name = name, Options = options, Created = DateTime.Now, LastPlayed = DateTime.Now };
            Write(w);
            return w;
        }

        internal static void Write(WorldInfo w)
        {
            if (w.IsRemote) return;
            if (SaveVersion.TooNew(w.SavedBy)) { Log.Error($"world {w.Id} is from {w.SavedBy}, not overwriting"); return; }
            w.SavedBy = SaveVersion.Stamp;
            Directory.CreateDirectory(w.Dir);
            FileUtil.WriteAtomic(Path.Combine(w.Dir, WorldInfo.MetaFile), w.ToJson());
        }

        internal static void Delete(WorldInfo w)
        {
            if (Directory.Exists(w.Dir)) Directory.Delete(w.Dir, true);
        }
    }
}
