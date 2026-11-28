using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Text;
using System.Web.Script.Serialization;

// 用法: TerraDump <Terraria.exe> <输出.json>
// 反射加载泰拉、不开窗口，导出物品、配方、放置物、方块属性、弹幕默认值、装备/套装/增益效果、坐骑、物品/NPC 的声音与整理背包的分类。
static partial class Program
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    static Assembly _game;
    static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>();

    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("usage: TerraDump <Terraria.exe> <out.json>"); return 1; }
        try { return Run(args[0], args[1]); }
        catch (Exception e)
        {
            while (e.InnerException != null) e = e.InnerException;
            Console.WriteLine("FAILED " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace);
            return 2;
        }
    }

    // 泰拉的依赖（ReLogic 等）作为资源嵌在 exe 里
    static Assembly Resolve(object sender, ResolveEventArgs a)
    {
        string name = new AssemblyName(a.Name).Name;
        if (Loaded.TryGetValue(name, out Assembly found)) return found;
        Loaded[name] = null;
        foreach (string res in _game.GetManifestResourceNames())
        {
            if (!res.EndsWith(name + ".dll")) continue;
            using (Stream s = _game.GetManifestResourceStream(res))
            {
                var bytes = new byte[s.Length];
                int read = 0;
                while (read < bytes.Length) read += s.Read(bytes, read, bytes.Length - read);
                return Loaded[name] = Assembly.Load(bytes);
            }
        }
        return null;
    }

    static Type T(string name) => _game.GetType(name, true);

    static object Get(object o, string name)
    {
        Type t = o as Type ?? o.GetType();
        object inst = o is Type ? null : o;
        FieldInfo f = t.GetField(name, All);
        if (f != null) return f.GetValue(inst);
        PropertyInfo p = t.GetProperty(name, All);
        return p?.GetValue(inst, null);
    }

    static void Set(Type t, string name, object v) => t.GetField(name, All).SetValue(null, v);

    static object Call(Type t, string name, params object[] a)
    {
        foreach (MethodInfo m in t.GetMethods(All))
            if (m.Name == name && m.GetParameters().Length == a.Length) return m.Invoke(null, a);
        throw new MissingMethodException(t.Name + "." + name);
    }

    static void Try(string what, Action a)
    {
        try { a(); }
        catch (Exception e)
        {
            while (e.InnerException != null) e = e.InnerException;
            Console.WriteLine("warn: " + what + ": " + e.GetType().Name + " " + e.Message + "\n" + e.StackTrace);
        }
    }

    static int Run(string exe, string output)
    {
        _game = Assembly.LoadFrom(exe);
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Directory.SetCurrentDirectory(Path.GetDirectoryName(Path.GetFullPath(exe)));
        Type main = T("Terraria.Main"), itemT = T("Terraria.Item"), recipeT = T("Terraria.Recipe");
        Try("SavePath", () => Set(T("Terraria.Program"), "SavePath", Path.Combine(Path.GetTempPath(), "rwterraria-dump")));
        RuntimeHelpers.RunClassConstructor(itemT.TypeHandle);
        Call(T("Terraria.Lang"), "InitializeLegacyLocalization");
        ((Array)Get(main, "player")).SetValue(FormatterServices.GetUninitializedObject(T("Terraria.Player")), 0);
        Set(main, "rand", Activator.CreateInstance(T("Terraria.Utilities.UnifiedRandom")));
        Try("tile data 1", () => Call(main, "Initialize_TileAndNPCData1"));
        Try("tile data",() => Call(main, "Initialize_TileAndNPCData2"));
        Try("TileObjectData", () => Call(T("Terraria.ObjectData.TileObjectData"), "Initialize"));
        Try("item sets", () => Call(main, "Initialize_Items"));

        MethodInfo setDefaults = null;
        foreach (MethodInfo m in itemT.GetMethods())
            if (m.Name == "SetDefaults" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(int)) setDefaults = m;
        int count = Convert.ToInt32(Get(T("Terraria.ID.ItemID"), "Count"));
        var samples = (IDictionary)Get(T("Terraria.ID.ContentSamples"), "ItemsByType");
        var names = new Dictionary<int, string>();
        foreach (FieldInfo f in T("Terraria.ID.ItemID").GetFields(BindingFlags.Public | BindingFlags.Static))
            if (f.IsLiteral && f.FieldType == typeof(short)) names[Convert.ToInt32(f.GetValue(null))] = f.Name;

        var itemObjs = new object[count];
        for (int id = 1; id < count; id++)
        {
            object it = Activator.CreateInstance(itemT);
            setDefaults.Invoke(it, new object[] { id, null });
            samples[id] = it;
            itemObjs[id] = it;
        }

        Call(recipeT, "SetupRecipeGroups");
        var recipes = (Array)Get(main, "recipe");
        for (int i = 0; i < recipes.Length; i++) recipes.SetValue(Activator.CreateInstance(recipeT), i);
        Call(recipeT, "SetupRecipes");

        Func<int, int, string> tileName = (t, s) => null;
        Try("map names", () =>
        {
            Type mh = T("Terraria.Map.MapHelper");
            Call(mh, "Initialize");
            Call(T("Terraria.Lang"), "BuildMapAtlas");
            var cache = (Array)Get(T("Terraria.Lang"), "_mapLegendCache");
            tileName = (t, s) =>
            {
                object txt = cache.GetValue((int)Call(mh, "TileToLookup", t, s));
                string key = (string)Get(txt, "Key");
                return string.IsNullOrEmpty(key) ? null : key;
            };
        });

        var isMaterial = Get(T("Terraria.ID.ItemID+Sets"), "IsAMaterial") as bool[];
        var isStaff = Get(T("Terraria.Item"), "staff") as bool[];
        var skipUseSound = Get(T("Terraria.ID.ItemID+Sets"), "SkipsInitialUseSound") as bool[];
        var textureCopies = new Dictionary<string, object>();
        if (Get(T("Terraria.ID.ItemID+Sets"), "TextureCopyLoad") is int[] copies)
            for (int id = 1; id < copies.Length; id++)
                if (copies[id] > 0) textureCopies[id.ToString()] = copies[id];
        var itemFrames = new Dictionary<string, object>();
        var itemFrameAnim = new Dictionary<string, object>();
        Call(T("Terraria.Main"), "InitializeItemAnimations");
        if (Get(T("Terraria.Main"), "itemAnimations") is Array anims)
            for (int id = 1; id < anims.Length; id++)
                if (anims.GetValue(id) is object an && Convert.ToInt32(Get(an, "FrameCount")) > 1)
                {
                    itemFrames[id.ToString()] = Get(an, "FrameCount");
                    // 格子里播放用：每帧刻数、来回播、其实不动（DrawAnimationVertical）
                    itemFrameAnim[id.ToString()] = new object[] { Get(an, "TicksPerFrame"), Get(an, "PingPong") is true ? 1 : 0, Get(an, "NotActuallyAnimating") is true ? 1 : 0 };
                }
        var usedTiles = new SortedSet<int>();
        var items = new List<object>();
        for (int id = 1; id < count; id++)
        {
            object it = itemObjs[id];
            var row = new Dictionary<string, object> { ["id"] = id, ["name"] = names.TryGetValue(id, out string n) ? n : "Item" + id };
            foreach (string f in ItemFields)
            {
                object v = Get(it, f);
                if (!IsDefault(f, v)) row[f] = v is float fl ? Math.Round(fl, 4) : v;
            }
            // material 在 SetDefaults 时取自 IsAMaterial，而这张表要配方建好后才有
            if (isMaterial != null && isMaterial[id]) row["material"] = true; else row.Remove("material");
            if (isStaff != null && isStaff[id]) row["staff"] = true;
            Try("use sound " + id, () =>
            {
                object snd = SoundRow(Get(it, "UseSound"));
                if (snd != null) row["useSound"] = snd;
                if (skipUseSound != null && skipUseSound[id]) row["skipsInitialUseSound"] = true;
            });
            Try("prefix " + id, () =>
            {
                if (!(bool)itemT.GetMethod("CanHavePrefixes").Invoke(it, null)) return;
                row["prefixable"] = true;
                string set = PrefixSetName(itemT.GetMethod("GetRollablePrefixes").Invoke(it, null));
                if (set != null) row["prefixes"] = set;
            });
            int tile = Convert.ToInt32(Get(it, "createTile"));
            if (tile >= 0)
            {
                usedTiles.Add(tile);
                Try("place " + id, () => { object p = Placement(tile, Convert.ToInt32(Get(it, "placeStyle"))); if (p != null) row["place"] = p; });
            }
            items.Add(row);
        }

        int fake = Convert.ToInt32(Get(T("Terraria.RecipeGroup"), "FakeItemIdOffset"));
        var groups = new List<object>();
        foreach (DictionaryEntry e in (IDictionary)Get(T("Terraria.RecipeGroup"), "recipeGroups"))
        {
            object g = e.Value;
            groups.Add(new Dictionary<string, object> { ["id"] = (int)e.Key + fake, ["key"] = GroupKey(g), ["items"] = new List<int>((List<int>)Get(g, "Items")) });
        }

        int numRecipes = Convert.ToInt32(Get(recipeT, "numRecipes"));
        var recipeRows = new List<object>();
        for (int i = 0; i < numRecipes; i++)
        {
            object r = recipes.GetValue(i);
            object create = Get(r, "createItem");
            var req = new List<int[]>();
            foreach (object q in (Array)Get(r, "requiredItemQuickLookup"))
            {
                int idOrGroup = (int)Get(q, "itemIdOrRecipeGroup");
                if (idOrGroup == 0) break;
                req.Add(new[] { idOrGroup, (int)Get(q, "stack") });
            }
            var row = new Dictionary<string, object> { ["item"] = Get(create, "type"), ["stack"] = Get(create, "stack"), ["req"] = req };
            int tile = (int)Get(r, "requiredTile");
            if (tile >= 0) { row["tile"] = tile; usedTiles.Add(tile); }
            foreach (string f in RecipeFlags)
                if (Get(r, f) is bool b && b) row[f] = true;
            recipeRows.Add(row);
        }

        var tiles = new Dictionary<string, object>();
        foreach (int t in usedTiles)
        {
            var row = new Dictionary<string, object>();
            Try("tile name " + t, () => { string k = tileName(t, 0); if (k != null) row["nameKey"] = k; });
            foreach (string f in TileFlags)
            {
                var arr = Get(main, f) as bool[];
                if (arr != null && t < arr.Length && arr[t]) row[f] = true;
            }
            var counts = (Array)Get(recipeT, "TileCountsAs");
            if (counts.GetValue(t) is List<int> l) row["countsAs"] = l;
            tiles[t.ToString()] = row;
        }
        var water = Get(T("Terraria.ID.TileID+Sets"), "CountsAsWaterForCrafting") as bool[];
        var waterTiles = new List<int>();
        if (water != null) for (int t = 0; t < water.Length; t++) if (water[t]) waterTiles.Add(t);

        var projectiles = Projectiles();

        var doc = new Dictionary<string, object>
        {
            ["version"] = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion,
            ["items"] = items,
            ["itemTextureCopies"] = textureCopies,
            ["itemFrames"] = itemFrames,
            ["itemFrameAnim"] = itemFrameAnim,
            ["groups"] = groups,
            ["recipes"] = recipeRows,
            ["tiles"] = tiles,
            ["waterTiles"] = waterTiles,
            ["projectiles"] = projectiles,
        };
        DumpEquips(doc, itemObjs, count);
        DumpNpcs(doc);
        DumpSorting(doc, itemObjs);
        string json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(doc);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        File.WriteAllText(output + ".tmp", json, new UTF8Encoding(false));
        if (File.Exists(output)) File.Delete(output);
        File.Move(output + ".tmp", output);
        Console.WriteLine($"projectiles {projectiles.Count} items {items.Count} recipes {recipeRows.Count} groups {groups.Count} tiles {tiles.Count} -> {output}");
        return 0;
    }

    static List<object> Projectiles()
    {
        var list = new List<object>();
        Type projT = T("Terraria.Projectile"), sets = T("Terraria.ID.ProjectileID+Sets"), main = T("Terraria.Main");
        int count = Convert.ToInt32(Get(T("Terraria.ID.ProjectileID"), "Count"));
        MethodInfo setDefaults = projT.GetMethod("SetDefaults", new[] { typeof(int) });
        var frames = Get(main, "projFrames") as int[];
        var pet = Get(main, "projPet") as bool[];
        for (int id = 1; id < count; id++)
        {
            int type = id;
            Try("projectile " + id, () =>
            {
                object p = Activator.CreateInstance(projT);
                setDefaults.Invoke(p, new object[] { type });
                var row = new Dictionary<string, object> { ["id"] = type };
                foreach (KeyValuePair<string, object> f in ProjDefaults)
                {
                    object v = Get(p, f.Key);
                    if (v is float fl) v = Math.Round(fl, 4);
                    if (!Equals(Convert.ToString(v), Convert.ToString(f.Value))) row[f.Key] = v;
                }
                if (frames != null && frames[type] > 1) row["frames"] = frames[type];
                if (pet != null && pet[type]) row["pet"] = true;
                foreach (string s in ProjSets)
                {
                    object arr = Get(sets, s);
                    object v = arr is Array a ? a.GetValue(type) : null;
                    if (v == null) continue;
                    if (v is bool b) { if (b) row[s] = true; }
                    else if (v is float fv) { if (s == "YoyosLifeTimeMultiplier" ? fv != -1f : s == "YoyosMaximumRange" ? fv != 200f : s == "YoyosTopSpeed" ? fv != 10f : fv != 1f) row[s] = Math.Round(fv, 4); }
                    else if (v is int iv) { if (s == "TrailCacheLength" ? iv != 10 : iv != -1) row[s] = iv; }
                }
                list.Add(row);
            });
        }
        return list;
    }

    static readonly Dictionary<string, object> ProjDefaults = new Dictionary<string, object>
    {
        ["width"] = 0, ["height"] = 0, ["aiStyle"] = 0, ["penetrate"] = 1, ["timeLeft"] = 3600, ["extraUpdates"] = 0,
        ["tileCollide"] = true, ["ignoreWater"] = false, ["friendly"] = false, ["hostile"] = false, ["melee"] = false, ["ranged"] = false,
        ["magic"] = false, ["minion"] = false, ["minionSlots"] = 0f, ["sentry"] = false, ["usesLocalNPCImmunity"] = false,
        ["localNPCHitCooldown"] = -2, ["usesIDStaticNPCImmunity"] = false, ["idStaticNPCHitCooldown"] = -1, ["ownerHitCheck"] = false,
        ["scale"] = 1f, ["alpha"] = 0, ["light"] = 0f, ["hide"] = false, ["arrow"] = false,
        ["appliesImmunityTimeOnSingleHits"] = false, ["stopsDealingDamageAfterPenetrateHits"] = false, ["armorPenetration"] = 0,
    };

    static readonly string[] ProjSets =
    {
        "TrailCacheLength", "TrailingMode", "YoyosLifeTimeMultiplier", "YoyosMaximumRange", "YoyosTopSpeed", "IsAWhip",
        "MinionTargetingFeature", "MinionSacrificable", "SummonTagDamageMultiplier", "NoMeleeSpeedVelocityScaling",
        "MinionShot", "SentryShot", "IsDestroyedByWater",
    };

    static string PrefixSetName(object arr)
    {
        if (arr == null) return null;
        foreach (FieldInfo f in T("Terraria.GameContent.Prefixes.PrefixLegacy+Prefixes").GetFields(All))
            if (ReferenceEquals(f.GetValue(null), arr)) return f.Name.Replace("PrefixesFor", "");
        return null;
    }

    static readonly string[] ItemFields =
    {
        "width", "height", "maxStack", "damage", "knockBack", "useStyle", "useAnimation", "useTime", "reuseDelay", "holdStyle",
        "autoReuse", "useTurn", "consumable", "scale", "pick", "axe", "hammer", "tileBoost", "shoot", "shootSpeed",
        "createTile", "createWall", "placeStyle", "noMelee", "noUseGraphic", "accessory", "useAmmo", "ammo", "notAmmo",
        "rare", "value", "material", "defense", "crit", "mana", "healLife", "healMana", "potion", "melee", "ranged", "magic",
        "summon", "headSlot", "bodySlot", "legSlot", "vanity", "channel", "flame", "buffType", "buffTime", "tileWand", "lifeRegen",
        "fishingPole", "bait", "questItem", "expert", "expertOnly", "wingSlot", "balloonSlot", "shoeSlot", "backSlot", "frontSlot", "handOnSlot",
        "handOffSlot", "shieldSlot", "neckSlot", "faceSlot", "waistSlot",
        "glowMask", "stringColor", "mountType", "useSoundPitch",
    };

    static bool IsDefault(string field, object v)
    {
        switch (v)
        {
            case null: return true;
            case bool b: return !b;
            case float f: return field == "scale" ? f == 1f : f == 0f;
            default:
                int i = Convert.ToInt32(v);
                if (field == "createTile" || field == "createWall" || field == "tileWand" || field == "glowMask" || field == "mountType" || field.EndsWith("Slot")) return i == -1;
                if (field == "maxStack") return false;
                return i == 0;
        }
    }

    static readonly string[] RecipeFlags = { "needWater", "needLava", "needHoney", "needSnowBiome", "needGraveyardBiome", "needTorchGodsFavor", "needMechdusa", "alchemy", "crimson", "corruption", "notDecraftable" };
    static readonly string[] TileFlags = { "tileSolid", "tileSolidTop", "tileTable", "tileFrameImportant", "tileNoAttach", "tileLavaDeath", "tileCut", "tileAxe", "tileHammer" };

    // 组名由 "任何{0}" 格式和描述键组成；构造时的键藏在 GetText 闭包里
    static string GroupKey(object g)
    {
        var d = (Delegate)Get(g, "GetText");
        object target = d.Target;
        if (target != null)
            foreach (FieldInfo f in target.GetType().GetFields(All))
            {
                object v = f.GetValue(target);
                if (v != null && v.GetType().Name == "LocalizedText") return (string)Get(v, "Key");
            }
        try { return d.DynamicInvoke() as string; } catch { return null; }
    }

    // alts 为备选放法，依次尝试
    static object Placement(int tile, int style)
    {
        Type tod = T("Terraria.ObjectData.TileObjectData");
        object d = Call(tod, "GetTileData", tile, style, 0);
        if (d == null) return null;
        var row = Placement(tod, d, style);
        var alts = new List<object>();
        for (int a = 1; a <= (int)Get(d, "AlternatesCount"); a++) alts.Add(Placement(tod, Call(tod, "GetTileData", tile, style, a), style));
        if (alts.Count > 0) row["alts"] = alts;
        return row;
    }

    static Dictionary<string, object> Placement(Type tod, object d, int style)
    {
        int s = (int)tod.GetMethod("CalculatePlacementStyle").Invoke(d, new object[] { style, 0, 0 });
        int wrap = (int)Get(d, "StyleWrapLimit"), line = 0;
        if (wrap > 0) { line = s / wrap * (int)Get(d, "StyleLineSkip"); s %= wrap; }
        int fw = (int)Get(d, "CoordinateFullWidth"), fh = (int)Get(d, "CoordinateFullHeight");
        bool horiz = (bool)Get(d, "StyleHorizontal");
        object origin = Get(d, "Origin");
        return new Dictionary<string, object>
        {
            ["w"] = Get(d, "Width"),
            ["h"] = Get(d, "Height"),
            ["ox"] = Convert.ToInt32(Get(origin, "X")),
            ["oy"] = Convert.ToInt32(Get(origin, "Y")),
            ["cw"] = Get(d, "CoordinateWidth"),
            ["cp"] = Get(d, "CoordinatePadding"),
            ["ch"] = Get(d, "CoordinateHeights"),
            ["dy"] = Get(d, "DrawYOffset"),
            ["fx"] = horiz ? fw * s : fw * line,
            ["fy"] = horiz ? fh * line : fh * s,
            ["bottom"] = Anchor(Get(d, "AnchorBottom")),
            ["top"] = Anchor(Get(d, "AnchorTop")),
            ["left"] = Anchor(Get(d, "AnchorLeft")),
            ["right"] = Anchor(Get(d, "AnchorRight")),
            ["wall"] = Get(d, "AnchorWall"),
            ["dir"] = Convert.ToInt32(Get(d, "Direction")),
        };
    }

    static int[] Anchor(object a) => a == null ? null : new[] { Convert.ToInt32(Get(a, "type")), (int)Get(a, "tileCount"), (int)Get(a, "checkStart") };
}
