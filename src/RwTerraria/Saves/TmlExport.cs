extern alias AssetBundles;
using System;
using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Saves
{
    // 角色导出成 tModLoader 能导入的 JSON，并从本机雨世界导出它用到的素材；每步先写临时文件再换名，素材目录最后写 stamp，stamp 不对就重装。
    internal static class TmlExport
    {
        private static readonly string Root = Path.Combine(Path.Combine(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games"), "Terraria"), "tModLoader");

        internal static string Dir => Path.Combine(Path.Combine(Root, "Players"), "RwImport");

        private static string Bundled => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(TmlExport).Assembly.Location)), "tml");

        private static string Stamp
        {
            get
            {
                var ship = new FileInfo(Path.Combine(Bundled, "RwTerraria.tmod"));
                return $"{ship.Length}|{ship.LastWriteTimeUtc.Ticks}|{TmlRenders.Done}";
            }
        }

        internal static void Refresh()
        {
            string stamp = Path.Combine(Path.Combine(Root, "RwTerraria"), "stamp.txt");
            if (Directory.Exists(Dir) && File.Exists(Path.Combine(Bundled, "RwTerraria.tmod")) && (!File.Exists(stamp) || File.ReadAllText(stamp) != Stamp)) Install();
        }

        internal static void Install()
        {
            string tmod = Path.Combine(Bundled, "RwTerraria.tmod");
            if (!File.Exists(tmod)) { Log.Warn("tml install: no bundled " + tmod); return; }
            try
            {
                string mods = Path.Combine(Root, "Mods");
                Directory.CreateDirectory(mods);
                string to = Path.Combine(mods, "RwTerraria.tmod");
                File.Copy(tmod, to + ".tmp", true);
                if (File.Exists(to)) File.Delete(to);
                File.Move(to + ".tmp", to);
                string enabled = Path.Combine(mods, "enabled.json");
                var list = File.Exists(enabled) ? Json.Deserialize(File.ReadAllText(enabled)) as List<object> ?? new List<object>() : new List<object>();
                if (!list.Contains("RwTerraria")) list.Add("RwTerraria");
                FileUtil.WriteAtomic(enabled, Json.Serialize(list));
                string assets = Path.Combine(Root, "RwTerraria");
                ExportAssets(assets + ".tmp");
                File.WriteAllText(Path.Combine(assets + ".tmp", "stamp.txt"), Stamp);
                if (Directory.Exists(assets)) Directory.Delete(assets, true);
                Directory.Move(assets + ".tmp", assets);
                Log.Info("tml install: -> " + Root);
            }
            catch (Exception e)
            {
                Log.Error("tml install failed: " + e);
            }
        }

        private static Color[] Shrink(Color[] px, int w0, int h0, int max, out int w, out int h)
        {
            float k = Mathf.Min(1f, (float)max / Mathf.Max(w0, h0));
            w = Mathf.Max(1, Mathf.RoundToInt(w0 * k));
            h = Mathf.Max(1, Mathf.RoundToInt(h0 * k));
            var o = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int x0 = x * w0 / w, x1 = Mathf.Max(x0 + 1, (x + 1) * w0 / w), y0 = y * h0 / h, y1 = Mathf.Max(y0 + 1, (y + 1) * h0 / h);
                    Color sum = Color.clear;
                    for (int sy = y0; sy < y1; sy++)
                        for (int sx = x0; sx < x1; sx++)
                        {
                            Color c = px[sy * w0 + sx];
                            sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                        }
                    o[y * w + x] = sum.a > 0f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a / ((x1 - x0) * (y1 - y0))) : Color.clear;
                }
            return o;
        }

        private static void ExportAssets(string dir)
        {
            var sounds = new HashSet<string>();
            var sprites = new List<string>();
            foreach (string line in File.ReadAllLines(Path.Combine(Bundled, "assets.txt")))
            {
                if (line.StartsWith("Sounds/")) sounds.Add(line.Substring(7));
                else if (line.StartsWith("RwSprites/")) sprites.Add(line.Substring(10));
            }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(Path.Combine(Path.Combine(dir, "Icons"), "World"));
            if (TmlRenders.Done != null)
                foreach (string f in Directory.GetFiles(TmlRenders.Dir, "*.png")) File.Copy(f, Path.Combine(Path.Combine(Path.Combine(dir, "Icons"), "World"), Path.GetFileName(f)));
            ExportSounds(Path.Combine(dir, "Sounds"), sounds);
            Directory.CreateDirectory(Path.Combine(dir, "RwSprites"));
            foreach (string entry in sprites)
            {
                int at = entry.IndexOf('@');
                string name = at < 0 ? entry : entry.Substring(0, at);
                Color[] px = RwItems.ReadElement(name, out int w, out int h);
                if (px == null && Resources.Load<Texture2D>("Palettes/" + name) is Texture2D p)
                    px = RwItems.ReadTexture(p, new Rect(0f, 0f, 1f, 1f), w = p.width, h = p.height);
                if (px == null) { Log.Error("tml assets: no atlas element " + name); continue; }
                if (Futile.atlasManager.DoesContainElementWithName(name) && Futile.atlasManager.GetElementWithName(name) is FAtlasElement e && e.isTrimmed)
                    px = Untrim(px, e, ref w, ref h);
                if (at >= 0) px = Shrink(px, w, h, int.Parse(entry.Substring(at + 1)), out w, out h);
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                t.SetPixels(px);
                Png(t, Path.Combine(Path.Combine(dir, "RwSprites"), entry + ".png"));
            }
            string icons = Path.Combine(dir, "Icons");
            Directory.CreateDirectory(icons);
            foreach (KeyValuePair<string, object> kv in RwItems.Entries)
            {
                int type = RwItems.Keys[kv.Key];
                if (!(RwItems.Get(type) is RwItem r)) continue;
                if (ContentDb.Str(kv.Value as Dictionary<string, object>, "sprite") != null) continue;
                if (r.Object == null && r.Dlc == null) continue;
                Png(RwItems.Icon(RwItems.Asset(type, null), type == RwItems.DataPearl), Path.Combine(icons, kv.Key + ".png"));
                if (type == RwItems.VultureMask)
                    for (int v = 1; v <= 2; v++) Png(RwItems.Icon(RwItems.AssetPrefix + type + ":" + v), Path.Combine(icons, kv.Key + "_" + v + ".png"));
            }
        }

        // 图集裁掉的透明边补回去，tml 按原图尺寸定锚点
        private static Color[] Untrim(Color[] px, FAtlasElement e, ref int w, ref int h)
        {
            int fw = Mathf.RoundToInt(e.sourcePixelSize.x), fh = Mathf.RoundToInt(e.sourcePixelSize.y);
            float scale = e.sourcePixelSize.x / e.sourceSize.x;
            int ox = Mathf.RoundToInt(e.sourceRect.x * scale), oy = fh - Mathf.RoundToInt(e.sourceRect.y * scale) - h;
            var full = new Color[fw * fh];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (x + ox >= 0 && x + ox < fw && y + oy >= 0 && y + oy < fh) full[(y + oy) * fw + x + ox] = px[y * w + x];
            w = fw;
            h = fh;
            return full;
        }

        private static void Png(Texture2D t, string path)
        {
            if (t == null) { Log.Error("tml assets: no image for " + path); return; }
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
        }

        // 文件名：同名一个，否则 名_1、名_2… 几个变体。
        private static void ExportSounds(string dir, HashSet<string> names)
        {
            Directory.CreateDirectory(dir);
            AssetBundles::UnityEngine.AssetBundle bundle = null;
            foreach (AssetBundles::UnityEngine.AssetBundle b in AssetBundles::UnityEngine.AssetBundle.GetAllLoadedAssetBundles())
                if (b.name == "loadedsoundeffects") bundle = b;
            if (bundle == null) { Log.Error("tml assets: sound bundle not loaded"); return; }
            var lines = new List<string>();
            foreach (string line in File.ReadAllLines(AssetManager.ResolveFilePath("soundeffects/sounds.txt")))
            {
                int colon = line.IndexOf(':');
                if (colon < 0 || !names.Contains(line.Substring(0, colon).Split('/')[0].Trim())) continue;
                lines.Add(line);
                foreach (string part in line.Substring(colon + 1).Split(','))
                {
                    string file = part.Trim().Split('/')[0];
                    var files = new List<string>();
                    if (bundle.Contains(file)) files.Add(file);
                    else for (int i = 1; bundle.Contains(file + "_" + i); i++) files.Add(file + "_" + i);
                    if (files.Count == 0) Log.Error("tml assets: no sound " + file);
                    foreach (string f in files) Wav(bundle.LoadAsset<AudioClip>(f), Path.Combine(dir, f + ".wav"));
                }
            }
            File.WriteAllLines(Path.Combine(dir, "sounds.txt"), lines.ToArray());
        }

        private static void Wav(AudioClip clip, string path)
        {
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) { Log.Error($"tml assets: can't read {clip.name} ({clip.loadType})"); return; }
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int bytes = data.Length * 2;
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)clip.channels); w.Write(clip.frequency); w.Write(clip.frequency * clip.channels * 2);
                w.Write((short)(clip.channels * 2)); w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (float s in data) w.Write((short)(Mathf.Clamp(s, -1f, 1f) * short.MaxValue));
            }
        }

        private static Dictionary<int, string> _names;

        // 导出文件即结档的提交点：写成后，结束世界、删雨世界角色这两步没做完的由 Settle 在下次进主菜单时补上。
        internal static void Write(CharacterData c, PlayerInventory inv, DeathPersistentSaveData karma, WorldInfo world)
        {
            var main = new List<object>();
            foreach (ItemStack s in inv.Slots) main.Add(Item(s));
            var b = new List<object>();
            if (inv.Mouse != null)
            {
                int free = main.FindIndex(o => o == null);
                if (free >= 0 && free < PlayerInventory.MainSlots) main[free] = Item(inv.Mouse);
                else b.Add(Item(inv.Mouse));
            }
            List<object> armor = Armor(inv.Armor, inv.Accessories, inv.VanityArmor, inv.VanityAccessories, inv.HideAccessory, out int hideAcc);
            var loadouts = new List<object>();
            foreach (PlayerInventory.Outfit o in inv.Outfits)
                loadouts.Add(new Dictionary<string, object> { ["armor"] = Armor(o.Armor, o.Accessories, o.VanityArmor, o.VanityAccessories, o.HideAccessory, out int h), ["hideAccessory"] = h });
            var misc = new List<object>();
            foreach (ItemStack s in inv.Misc) misc.Add(Item(s));
            var d = new Dictionary<string, object>
            {
                ["name"] = c.Name,
                ["look"] = c.Look.Template(),
                ["maxLife"] = c.MaxLife,
                ["maxMana"] = c.MaxMana,
                ["coins"] = c.PendingCoins,
                ["inventory"] = main,
                ["armor"] = armor,
                ["loadout"] = inv.Loadout,
                ["loadouts"] = loadouts,
                ["misc"] = misc,
                ["trash"] = Item(inv.Trash),
                ["hideMisc"] = (inv.HideMisc[0] ? 1 : 0) | (inv.HideMisc[1] ? 2 : 0),
                ["hideAccessory"] = hideAcc,
                ["hotbarLocked"] = inv.HotbarLocked,
                ["blockReplaceOff"] = inv.BlockReplaceOff,
                ["rulerOn"] = inv.RulerOn,
                ["karma"] = karma.karma,
                ["karmaCap"] = karma.karmaCap,
                ["karmaFlower"] = karma.reinforcedKarma,
                ["echoes"] = c.Echoes.Count,
            };
            foreach (ItemStack s in inv.Bank) if (s != null) b.Add(Item(s));
            foreach (ItemStack s in inv.Safe) if (s != null) b.Add(Item(s));
            if (b.Count > 0) d["bank"] = b;
            d["rwChar"] = c.Id;
            if (!world.IsRemote)
            {
                d["rwWorld"] = world.Id;
                d["ended"] = world.Ended;
            }
            Directory.CreateDirectory(Dir);
            string path = Path.Combine(Dir, c.Id + ".json");
            FileUtil.WriteAtomic(path, Json.Serialize(d));
            Log.Info($"tml export: '{c.Name}' -> {path}");
        }

        internal static void Settle()
        {
            if (!Directory.Exists(Dir)) return;
            var files = new List<string>(Directory.GetFiles(Dir, "*.json"));
            string done = Path.Combine(Dir, "done");
            if (Directory.Exists(done)) files.AddRange(Directory.GetFiles(done, "*.json"));
            foreach (string f in files)
            {
                try
                {
                    var d = Json.Deserialize(File.ReadAllText(f)) as Dictionary<string, object>;
                    string id = ContentDb.Str(d, "rwChar", null);
                    if (id == null) continue;
                    var who = new CharacterData { Id = id };
                    if (File.Exists(CharacterStore.PathOf(who)))
                    {
                        CharacterStore.Delete(who);
                        Log.Warn($"tml export: finished moving character {id} out");
                    }
                    if (ContentDb.Str(d, "rwWorld", null) is string wid && WorldStore.Read(wid) is WorldInfo w && w.Ended == null)
                    {
                        w.Ended = ContentDb.Obj(d, "ended");
                        WorldStore.Write(w);
                        Log.Warn($"tml export: finished ending world {wid}");
                    }
                }
                catch (Exception e) { Log.Error($"tml export settle {f}: {e.Message}"); }
            }
        }

        // 雨世界模组的第 6 格饰品是大师栏，对应 tML 的第 10 格（第 9 格是恶魔之心栏）
        private static List<object> Armor(ItemStack[] armor, ItemStack[] accs, ItemStack[] vanity, ItemStack[] vanityAccs, bool[] hide, out int hideAcc)
        {
            var a = new object[20];
            hideAcc = 0;
            for (int i = 0; i < 3; i++)
            {
                a[i] = Item(armor[i]);
                a[10 + i] = Item(vanity[i]);
            }
            for (int i = 0; i < PlayerInventory.AccessorySlots; i++)
            {
                int k = i < 5 ? 3 + i : 9;
                a[k] = Item(accs[i]);
                if (hide[i]) hideAcc |= 1 << k;
                a[10 + k] = Item(vanityAccs[i]);
            }
            return new List<object>(a);
        }

        private static object Item(ItemStack s)
        {
            if (s == null || s.Stack <= 0 || CritterItems.Is(s.Type)) return null;
            var d = new Dictionary<string, object> { ["stack"] = s.Stack };
            if (s.Prefix != 0) d["prefix"] = (int)s.Prefix;
            if (s.Favorited) d["fav"] = true;
            if (s.Type < RwItems.FirstId)
            {
                d["id"] = s.Type;
                return d;
            }
            if (!Names().TryGetValue(s.Type, out string name)) return null;
            d["rw"] = name;
            int icon = RwItems.IconData(s.Data);
            if (s.Type == RwItems.DataPearl)
            {
                d["color"] = Hex(ItemSymbol.ColorForItem(RwItems.Get(s.Type).Object, icon));
                string variant = UI.UiStrings.Variant(s);
                if (variant.Length > 0) d["pearl"] = variant.Substring(1);
            }
            if (s.Type == RwItems.VultureMask) Mask(d, icon, s);
            if (s.Type == RwItems.OverseerCarcass) d["color"] = Hex(OverseerColor(s.Data));
            if (CentiItems.Segments(s) > 0) d["segments"] = CentiItems.Segments(s);
            return d;
        }

        private static Color OverseerColor(string data)
        {
            string[] f = (data ?? "").Split(new[] { "<oA>" }, StringSplitOptions.None);
            float C(int i) => float.Parse(f[f.Length - i], System.Globalization.CultureInfo.InvariantCulture);
            return data?.IndexOf('|') > 0 && f.Length >= 5 ? new Color(C(4), C(3), C(2)) : RwItems.FpOverseerColor;
        }

        // 面具配色要与掉落面具一致；酋长款不上色。
        private static void Mask(Dictionary<string, object> d, int variant, ItemStack s)
        {
            d["variant"] = variant;
            if (variant == 2 || (s.Data?.IndexOf('|') ?? -1) < 0) return;
            PlayerSys.VultureMaskHelmet.Look look = PlayerSys.VultureMaskHelmet.Of(s);
            d["shell"] = Hex(look.Shell);
            if (variant == 1) d["mark"] = Hex(look.Mark);
        }

        private static string Hex(Color c) => PlayerSys.TerraAppearance.Hex(c);

        private static Dictionary<int, string> Names()
        {
            if (_names != null) return _names;
            _names = new Dictionary<int, string>();
            foreach (KeyValuePair<string, int> kv in RwItems.Keys) _names[kv.Value] = kv.Key;
            return _names;
        }
    }
}
