using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.Saves;

namespace RwTerraria.AutoTest
{
    // 角色与世界存档的测试步骤
    internal static class SaveSteps
    {
        // 启动时雨世界存档文件的修改时间，vanillaSaves 用来确认没被写过
        private static readonly Dictionary<string, DateTime> VanillaStamps = new Dictionary<string, DateTime>();

        internal static void Register()
        {
            foreach (string f in Directory.GetFiles(UnityEngine.Application.persistentDataPath))
            {
                string name = Path.GetFileName(f);
                if (name.StartsWith("sav") || name.StartsWith("exp")) VanillaStamps[f] = File.GetLastWriteTimeUtc(f);
            }

            // vanillaSaves：雨世界存档槽文件自启动以来没有被改写
            Steps.Register("vanillaSaves", a =>
            {
                int changed = 0;
                foreach (var kv in VanillaStamps)
                    if (!File.Exists(kv.Key) || File.GetLastWriteTimeUtc(kv.Key) != kv.Value) { changed++; Runner.Write($"vanillaSaves: {kv.Key} changed"); }
                Runner.Write($"vanillaSaves: {VanillaStamps.Count} files, {changed} changed");
                if (changed > 0) Runner.Fail("vanillaSaves: vanilla save files were written");
                return () => true;
            });

            // session [active world character]：当前会话
            Steps.Register("session", a =>
            {
                string w = TerraSession.World?.Name, c = CharacterStore.Current.Name;
                Runner.Write($"session: active {TerraSession.Active}, world '{w}', character '{c}'");
                if (a.Has("active") && TerraSession.Active != a.Bool("active")) Runner.Fail("session: active mismatch");
                if (a.Has("world") && w != a.Str("world", "")) Runner.Fail($"session: world '{w}'");
                if (a.Has("character") && c != a.Str("character", "")) Runner.Fail($"session: character '{c}'");
                return () => true;
            });

            // exitToMenu [clock]：设定本周期已过 tick 后经 ExitToMenu 退出到主菜单（clock > 1200 时雨世界按死亡扣业力）
            Steps.Register("exitToMenu", a =>
            {
                RainWorldGame game = Runner.Game;
                if (a.Has("clock")) game.clock = a.Int("clock", 0);
                Runner.Write($"exitToMenu: clock {game.clock}");
                game.ExitToMenu();
                return () => true;
            });

            // awaitGame [timeout]：等到换成新的一局（退出到菜单再进入、死亡重开之后）
            Steps.Register("awaitGame", a =>
            {
                RainWorldGame old = Runner.Game;
                int t = a.Int("timeout", 2400);
                return () =>
                {
                    if (Runner.Game != old && Runner.Player?.room != null) { Runner.Write("awaitGame: new game"); return true; }
                    if (--t > 0) return false;
                    Runner.Fail("awaitGame: timeout");
                    return true;
                };
            });

            // characterFile [name maxLife maxMana item min max]：读磁盘上的当前角色文件并断言；item 统计背包里该物品的数量
            Steps.Register("characterFile", a =>
            {
                string path = CharacterStore.PathOf(CharacterStore.Current);
                if (!File.Exists(path)) { Runner.Fail($"characterFile: {path} missing"); return () => true; }
                CharacterData c = CharacterStore.Read(path);
                int n = 0, item = a.Int("item", 0);
                if (item > 0 && c.Inventory != null)
                    foreach (ItemStack s in InventorySave.Decode(c.Inventory).Slots)
                        if (s?.Type == item) n += s.Stack;
                Runner.Write($"characterFile '{c.Name}': life {c.MaxLife}, mana {c.MaxMana}, world {c.LastWorld}{(item > 0 ? $", item {item} x{n}" : "")}");
                if (a.Has("name") && c.Name != a.Str("name", "")) Runner.Fail($"characterFile: name '{c.Name}'");
                if (a.Has("maxLife") && c.MaxLife != a.Int("maxLife", 0)) Runner.Fail($"characterFile: max life {c.MaxLife}, expected {a.Int("maxLife", 0)}");
                if (a.Has("maxMana") && c.MaxMana != a.Int("maxMana", 0)) Runner.Fail($"characterFile: max mana {c.MaxMana}, expected {a.Int("maxMana", 0)}");
                if (item > 0 && (n < a.Int("min", 1) || n > a.Int("max", int.MaxValue))) Runner.Fail($"characterFile: item {item} x{n}");
                // appearance：外观模板里这些键应为这些值
                Dictionary<string, object> look = c.Look.Template();
                Runner.Write($"characterFile appearance: {Json.Serialize(look)}");
                if (a.Obj("appearance") is Dictionary<string, object> want)
                    foreach (var kv in want)
                        if (!look.TryGetValue(kv.Key, out object v) || Convert.ToString(v, CultureInfo.InvariantCulture) != Convert.ToString(kv.Value, CultureInfo.InvariantCulture))
                            Runner.Fail($"characterFile: appearance {kv.Key} {v}, expected {kv.Value}");
                return () => true;
            });

            // saveKey key [value]：直接写存档标记（给 value 时写键值），造测试状态用
            Steps.Register("saveKey", a =>
            {
                string key = a.Str("key", "");
                if (a.Has("value")) SaveFlags.SetValue(Runner.Game, key, a.Str("value", ""));
                else SaveFlags.Set(Runner.Game, key);
                Runner.Write($"saveKey: {key}");
                return () => true;
            });

            // saveKeys [has] [lacks]：存档里必须有 / 不能有这些键（迁移测试用）
            Steps.Register("saveKeys", a =>
            {
                HashSet<string> keys = SaveFlags.Keys(Runner.Game);
                foreach (string k in a.Strs("has")) if (!keys.Contains(k)) Runner.Fail($"saveKeys: missing {k}");
                foreach (string k in a.Strs("lacks")) if (keys.Contains(k)) Runner.Fail($"saveKeys: unexpected {k}");
                Runner.Write($"saveKeys: {keys.Count} key(s)");
                return () => true;
            });

            // saveAudit [written]：迁移表自洽、存档里的引用都认得；written 时另查磁盘上的角色与世界已记成当前版本
            Steps.Register("saveAudit", a =>
            {
                var problems = new List<string>();
                SaveAudit.CheckTable(problems);
                SaveAudit.CheckSave(Runner.Game, problems);
                if (a.Bool("written"))
                {
                    string stamp = SaveVersion.Stamp, c = CharacterStore.Read(CharacterStore.PathOf(CharacterStore.Current)).SavedBy;
                    WorldInfo w = WorldStore.Read(TerraSession.World.Id);
                    if (c != stamp || w?.SavedBy != stamp || w.SavNewest != stamp || w.SavOldest != stamp)
                        problems.Add($"写盘后版本：角色 {c}，世界 {w?.SavedBy}，sav {w?.SavOldest}~{w?.SavNewest}，应为 {stamp}");
                }
                Runner.Write($"saveAudit: {problems.Count} problem(s)");
                foreach (string m in problems) Runner.Fail("saveAudit: " + m);
                return () => true;
            });

            // contentAudit：重读 content/ 下全部 json，物品名都认得
            Steps.Register("contentAudit", a =>
            {
                int files = 0;
                foreach (string f in Directory.GetFiles(Core.ContentDb.Dir, "*.json", SearchOption.AllDirectories))
                {
                    Core.ContentDb.Read(f.Substring(Core.ContentDb.Dir.Length + 1).Replace('\\', '/'));
                    files++;
                }
                Runner.Write($"contentAudit: {files} files, {ItemNames.Errors.Count} problem(s)");
                foreach (string m in ItemNames.Errors) Runner.Fail("contentAudit: " + m);
                return () => true;
            });

            // migrateWorld [from] [deadResident]：当前世界存档两段的版本改记成 from（缺省当前版本，即 next 段都没执行过）后重新迁移，造老存档用；
            // deadResident 先加一个死去、没有入住时间戳的住户
            Steps.Register("migrateWorld", a =>
            {
                RainWorldGame game = Runner.Game;
                SaveState save = game.GetStorySession.saveState;
                if (a.Has("deadResident")) Npcs.NpcWorld.For(game).Residents.Add(new Npcs.Resident { Id = a.Str("deadResident", ""), Name = "test", DiedCycle = 0 });
                string from = a.Str("from", SaveVersion.Current);
                foreach (var part in new[] { (save.unrecognizedSaveStrings, "<svB>"), (save.deathPersistentSaveData.unrecognizedSaveStrings, "<dpB>") })
                {
                    part.Item1.RemoveAll(e => e.StartsWith(Migrations.VersionKey + part.Item2));
                    part.Item1.Add(Migrations.VersionKey + part.Item2 + from);
                }
                Migrations.World(save, false);
                Runner.Write($"migrateWorld from {from} -> {SaveVersion.Stamp}");
                return () => true;
            });

            // worldFile [tier cycle ended]：读磁盘上的当前世界元数据并断言
            Steps.Register("worldFile", a =>
            {
                WorldInfo w = TerraSession.Active ? WorldStore.Read(TerraSession.World.Id) : null;
                if (w == null) { Runner.Fail("worldFile: no world"); return () => true; }
                Runner.Write($"worldFile '{w.Name}': tier {w.Tier}, cycle {w.Cycle}, options {w.Options}, save {w.HasSave}, ended {(w.Ended != null ? Json.Serialize(w.Ended) : "no")}");
                if (a.Has("ended") && (w.Ended != null) != a.Bool("ended")) Runner.Fail($"worldFile: ended {w.Ended != null}");
                if (a.Has("tier") && w.Tier != a.Int("tier", 0)) Runner.Fail($"worldFile: tier {w.Tier}");
                if (a.Has("cycle") && w.Cycle != a.Int("cycle", 0)) Runner.Fail($"worldFile: cycle {w.Cycle}");
                return () => true;
            });
        }
    }
}
