using System;
using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;

namespace RwTerraria.Saves
{
    // 角色只在世界存档写盘（冬眠）时写盘，死亡或中途退出后的新局从磁盘重读，等于回到上次冬眠。
    internal static class CharacterStore
    {
        internal static string Dir => Path.Combine(TerraSession.Root, "players");

        internal static CharacterData Current { get; private set; } = CharacterData.New("");
        private static bool _saved;
        private static bool _keepMemory;

        internal static string PathOf(CharacterData c) => Path.Combine(Dir, c.Id + ".json");

        internal static void Enable()
        {
            On.StoryGameSession.ctor += (orig, self, slugcat, game) =>
            {
                OnSessionStart();
                orig(self, slugcat, game);
            };
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                if (survived)
                {
                    Capture(game);
                    _keepMemory = true;
                }
                orig(self, game, survived, malnourished);
            };
            On.PlayerProgression.SaveWorldStateAndProgression += (orig, self, malnourished) =>
            {
                RainWorldGame game = self.rainWorld.processManager?.currentMainLoop as RainWorldGame;
                if (!malnourished) Capture(game);
                bool ok = orig(self, malnourished);
                // 联机客户端的世界存档在房主那里，不写盘；角色照样存
                if (!malnourished && (ok || Online.OnlineModule.InLobby && !Online.OnlineModule.IsHost)) Commit(game);
                return ok;
            };
        }

        internal static void Use(CharacterData c)
        {
            Current = c ?? CharacterData.New("");
            _saved = c != null;
            _keepMemory = false;
        }

        private static void OnSessionStart()
        {
            bool keep = _keepMemory;
            _keepMemory = false;
            if (!_saved || keep) return;
            string path = PathOf(Current);
            if (File.Exists(path))
            {
                try { Current = Load(path); }
                catch (Exception e) { Log.Error($"character {Current.Id}: {e.Message}; keeping the one in memory"); }
            }
            if (Current.MigratedFrom != null)
            {
                FileUtil.Backup(path, Path.Combine(Path.Combine(Dir, "backups"), $"{Current.Id}@{Current.MigratedFrom}-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
                if (Current.MigrationNotes.Count > 0) UI.TerraChat.Add(Lang.Get("save.charUpdated", "notes", string.Join(Lang.Get("save.noteSep"), Current.MigrationNotes.ToArray())), new UnityEngine.Color(1f, 0.85f, 0.4f));
            }
            Current.LastPlayed = DateTime.Now;
            if (TerraSession.Active) Current.LastWorld = TerraSession.World.Id;
            Write(Current);
        }

        internal static void Resume(CharacterData c) => Current = c;

        internal static void Capture(RainWorldGame game)
        {
            if (game == null) return;
            foreach (AbstractCreature ac in game.Players)
                if (Items.PlayerInventory.TryGet(ac, out Items.PlayerInventory inv))
                {
                    Current.Inventory = Items.InventorySave.Encode(inv);
                    return;
                }
        }

        private static void Commit(RainWorldGame game)
        {
            if (!_saved) return;
            Current.Saves++;
            Write(Current);
            if (TerraSession.Active && game != null)
            {
                WorldInfo w = TerraSession.World;
                w.LastPlayed = DateTime.Now;
                w.Cycle = Progression.Stages.Cycle(game);
                WorldStore.Write(w);
            }
        }

        /// <summary>只解析不迁移：菜单里雨世界数据未必就绪。</summary>
        internal static CharacterData Read(string path) => CharacterData.FromJson(File.ReadAllText(path));

        private static CharacterData Load(string path)
        {
            CharacterData c = Read(path);
            if (SaveVersion.TooNew(c.SavedBy)) return c;
            List<string> notes = Migrations.Character(c);
            if (notes != null) { c.MigratedFrom = c.SavedBy; c.MigrationNotes = notes; }
            return c;
        }

        internal static void Write(CharacterData c)
        {
            if (SaveVersion.TooNew(c.SavedBy)) { Log.Error($"character {c.Id} is from {c.SavedBy}, not overwriting"); return; }
            c.SavedBy = SaveVersion.Stamp;
            Directory.CreateDirectory(Dir);
            FileUtil.WriteAtomic(PathOf(c), c.ToJson());
        }

        internal static List<CharacterData> List()
        {
            var r = new List<CharacterData>();
            if (!Directory.Exists(Dir)) return r;
            foreach (string f in Directory.GetFiles(Dir, "*.json"))
            {
                try { r.Add(Read(f)); }
                catch (Exception e)
                {
                    Log.Error($"character file {f}: {e.Message}");
                    if (FileUtil.RestoreBackup(f, s => CharacterData.FromJson(s)))
                    {
                        CharacterData c = Read(f);
                        Log.Warn($"character file {f}: restored from .bak");
                        Restored.Add(Lang.Get("menu.restored.char", "name", c.Name));
                        r.Add(c);
                    }
                    else r.Add(new CharacterData { Id = Path.GetFileNameWithoutExtension(f), Name = Lang.Get("menu.broken.name"), Broken = true });
                }
            }
            r.Sort((a, b) => b.LastPlayed.CompareTo(a.LastPlayed));
            return r;
        }

        internal static readonly List<string> Restored = new List<string>();

        internal static CharacterData Create(string name, PlayerSys.TerraAppearance look)
        {
            CharacterData c = CharacterData.New(name, look);
            Write(c);
            return c;
        }

        internal static void Delete(CharacterData c)
        {
            string path = PathOf(c);
            foreach (string f in new[] { path, path + ".bak" })
                if (File.Exists(f)) File.Delete(f);
        }
    }
}
