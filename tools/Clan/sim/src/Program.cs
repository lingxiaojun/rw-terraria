using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using MonoMod.RuntimeDetour;
using RWCustom;
using UnityEngine;

// 不启动游戏，照游戏载入真实房间和本模组逐拍更新，只把 Unity 原生调用换成空实现。
static class P
{
    const string RW = @"E:\steam\steamapps\common\Rain World";
    const string AllCs = @"D:\Code\apps\rw-terraria\local\decompiled\all.cs";
    internal const string PersistentData = @"C:\Users\patat\AppData\LocalLow\Videocult\Rain World";
    const string ModConfigs = PersistentData + @"\ModConfigs\";
    // simmod/plugins 放 SIMMOD 里的程序集，simmod/content 联到 SIMCONTENT（缺省仓库的 content）：内容按程序集目录的上一级找
    static readonly string SimMod = Path.Combine(Path.GetDirectoryName(typeof(P).Assembly.Location), "simmod");
    static readonly string ModBin = Path.Combine(SimMod, "plugins");
    static readonly string ModBuild = Environment.GetEnvironmentVariable("SIMMOD");
    static readonly string ModContent = Environment.GetEnvironmentVariable("SIMCONTENT") ?? @"D:\Code\apps\rw-terraria\content";

    static void LayOutMod()
    {
        Directory.CreateDirectory(ModBin);
        foreach (string f in new[] { "RwTerraria.dll", "RwTerraria.pdb", "RwTerraria.navkey" }) if (File.Exists(Path.Combine(ModBuild, f))) File.Copy(Path.Combine(ModBuild, f), Path.Combine(ModBin, f), true);
        string content = Path.Combine(SimMod, "content");
        if (!Directory.Exists(content)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{content}\" \"{ModContent}\"") { CreateNoWindow = true, UseShellExecute = false }).WaitForExit();
    }
    static readonly List<IDisposable> Keep = new List<IDisposable>();
    internal static System.Random Rng = new System.Random(int.Parse(Environment.GetEnvironmentVariable("RNGSEED") ?? "1"));

    static Assembly Resolve(object s, ResolveEventArgs a)
    {
        string n = new AssemblyName(a.Name).Name;
        if (n == "Assembly-CSharp") return Assembly.LoadFrom(Patched + @"\Assembly-CSharp.dll");
        foreach (string d in new[] { Patched, RW + @"\RainWorld_Data\Managed", RW + @"\BepInEx\core", RW + @"\BepInEx\plugins", @"E:\steam\steamapps\workshop\content\312520\3388224007\plugins", ModBin })
            if (File.Exists(d + "\\" + n + ".dll")) return Assembly.LoadFrom(d + "\\" + n + ".dll");
        return null;
    }
    internal static readonly string Patched = Path.Combine(Path.GetDirectoryName(typeof(P).Assembly.Location), "patched");
    static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        LayOutMod();
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        UnityPatch.Ensure(Patched, RW + @"\RainWorld_Data\Managed");
        if (args[0] == "patch") return;   // host 启动时要从 patched 找 Unity 程序集
        try { Run.Go(args); }
        catch (Exception e) { for (Exception x = e; x != null; x = x.InnerException) Console.WriteLine(x.GetType() + ": " + x.Message + Environment.NewLine + x.StackTrace); throw; }
    }
    internal static T New<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    internal static void Stub(Type t, string name, Type[] sig, Delegate to)
    {
        MethodBase m = sig == null ? t.GetMethod(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : t.GetMethod(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, sig, null);
        if (m == null) throw new Exception("no method " + t + "." + name);
        Keep.Add(new Hook(m, to));
    }
    internal static void SetConfig()
    {
        var defaults = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(File.ReadAllText(AllCs), @"(cfg\w+) = optionInterface\.config\.Bind\(""\w+"", defaultValue: ([^,]+),"))
            defaults[m.Groups[1].Value] = m.Groups[2].Value.Trim();
        foreach (string line in File.ReadAllLines(ModConfigs + "rwremix.txt"))
            if (Regex.Match(line, @"^(cfg\w+) = (.+)$") is Match c && c.Success) defaults[c.Groups[1].Value] = c.Groups[2].Value.Trim();
        foreach (Type t in new[] { typeof(MoreSlugcats.MMF), typeof(MoreSlugcats.MoreSlugcats) })
            foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public))
            {
                if (!f.FieldType.IsGenericType || f.FieldType.GetGenericTypeDefinition() != typeof(Configurable<>)) continue;
                object c = FormatterServices.GetUninitializedObject(f.FieldType);
                Type v = f.FieldType.GetGenericArguments()[0];
                object val = v.IsValueType ? Activator.CreateInstance(v) : "";
                if (defaults.TryGetValue(f.Name, out string d))
                    try { val = v == typeof(bool) ? (object)(d == "true") : Convert.ChangeType(d.TrimEnd('f'), v, System.Globalization.CultureInfo.InvariantCulture); } catch { }
                f.FieldType.GetField("_typedValue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(c, val);
                f.SetValue(null, c);
            }
    }
}

// 猫的控制器：按给定的键，或每拍问导航模块
sealed class Keys : Player.PlayerController
{
    public int X, Y; public bool Jmp;
    public Func<Player.InputPackage> Source;
    public override Player.InputPackage GetInput()
    {
        if (Source != null) return Source();
        var i = default(Player.InputPackage);
        i.x = X; i.y = Y; i.jmp = Jmp;
        return i;
    }
}

// 把 Unity 程序集里的原生调用改成空实现，Random 改成纯托管。
static class UnityPatch
{
    internal static void Ensure(string dir, string managed)
    {
        if (Directory.Exists(dir)) return;
        Directory.CreateDirectory(dir);
        var resolver = new Mono.Cecil.DefaultAssemblyResolver();
        resolver.AddSearchDirectory(managed);
        foreach (string f in Directory.GetFiles(managed, "UnityEngine*.dll"))
        {
            var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(f, new Mono.Cecil.ReaderParameters { AssemblyResolver = resolver });
            var m = asm.MainModule;
            foreach (var t in AllTypes(m))
                foreach (var md in t.Methods)
                {
                    if (!(md.IsInternalCall || md.IsPInvokeImpl || (md.ImplAttributes & Mono.Cecil.MethodImplAttributes.InternalCall) != 0)) continue;
                    md.PInvokeInfo = null;
                    md.IsPInvokeImpl = false;
                    md.ImplAttributes = Mono.Cecil.MethodImplAttributes.Managed;
                    Empty(m, md);
                }
            // 画面专用的类不参与玩法，整类换成空实现（构造函数保留）
            foreach (var t in AllTypes(m).Where(t => Graphic.Contains(t.FullName)))
                foreach (var md in t.Methods.Where(x => x.HasBody && !x.IsConstructor)) Empty(m, md);
            if (Path.GetFileName(f) == "UnityEngine.CoreModule.dll") Rand(m);
            asm.Write(Path.Combine(dir, Path.GetFileName(f)));
        }
        // 只把播放声音改成空实现，其余原版函数一律不动
        // 用 BepInEx 生成的那份（含预加载补丁），可见性改回原版：本模组按非公开反射找成员
        var game = Mono.Cecil.AssemblyDefinition.ReadAssembly(@"E:\steam\steamapps\common\Rain World\BepInEx\utils\PUBLIC-Assembly-CSharp.dll", new Mono.Cecil.ReaderParameters { AssemblyResolver = resolver });
        Privacy(game.MainModule, Mono.Cecil.AssemblyDefinition.ReadAssembly(managed + @"\Assembly-CSharp.dll", new Mono.Cecil.ReaderParameters { AssemblyResolver = resolver }).MainModule);
        var names = new HashSet<string> { "PlaySound" };
        var room = game.MainModule.Types.First(t => t.FullName == "Room");
        var made = new Dictionary<string, Mono.Cecil.FieldDefinition>();
        foreach (var md in room.Methods.ToList())
        {
            if (!names.Contains(md.Name)) continue;
            Empty(game.MainModule, md);
            if (md.ReturnType.IsValueType || md.ReturnType.FullName == "System.Void") continue;
            // 调用方会接着用返回的声音对象：给一个空壳
            if (!made.TryGetValue(md.ReturnType.FullName, out var fd))
            {
                fd = new Mono.Cecil.FieldDefinition("Sim_" + md.ReturnType.Name, Mono.Cecil.FieldAttributes.Public | Mono.Cecil.FieldAttributes.Static, md.ReturnType);
                room.Fields.Add(fd); made[md.ReturnType.FullName] = fd;
            }
            md.Body = new Mono.Cecil.Cil.MethodBody(md);
            var il = md.Body.GetILProcessor();
            il.Emit(Mono.Cecil.Cil.OpCodes.Ldsfld, fd); il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
        }
        // 循环音效、发声对象的每拍更新只管声音
        foreach (var t in AllTypes(game.MainModule).Where(t => Regex.IsMatch(t.Name, "(SoundLoop|SoundEmitter|LoopEmitter)$")))
            foreach (var md in t.Methods.Where(x => x.Name == "Update" && x.HasBody)) Empty(game.MainModule, md);
        game.Write(Path.Combine(dir, "Assembly-CSharp.dll"));
    }
    static readonly HashSet<string> Graphic = new HashSet<string> { "UnityEngine.Texture", "UnityEngine.Texture2D", "UnityEngine.RenderTexture", "UnityEngine.Material", "UnityEngine.Shader", "UnityEngine.Mesh", "UnityEngine.Graphics", "UnityEngine.ImageConversion" };

    static void Privacy(Mono.Cecil.ModuleDefinition to, Mono.Cecil.ModuleDefinition from)
    {
        var types = AllTypes(from).ToDictionary(t => t.FullName);
        foreach (var t in AllTypes(to))
        {
            if (!types.TryGetValue(t.FullName, out var o)) continue;
            t.Attributes = t.Attributes & ~Mono.Cecil.TypeAttributes.VisibilityMask | o.Attributes & Mono.Cecil.TypeAttributes.VisibilityMask;
            var ms = o.Methods.GroupBy(x => x.FullName).ToDictionary(g => g.Key, g => g.First());
            foreach (var md in t.Methods) if (ms.TryGetValue(md.FullName, out var om)) md.Attributes = md.Attributes & ~Mono.Cecil.MethodAttributes.MemberAccessMask | om.Attributes & Mono.Cecil.MethodAttributes.MemberAccessMask;
            var fs = o.Fields.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First());
            foreach (var fd in t.Fields) if (fs.TryGetValue(fd.Name, out var of)) fd.Attributes = fd.Attributes & ~Mono.Cecil.FieldAttributes.FieldAccessMask | of.Attributes & Mono.Cecil.FieldAttributes.FieldAccessMask;
        }
    }

    static IEnumerable<Mono.Cecil.TypeDefinition> AllTypes(Mono.Cecil.ModuleDefinition m)
    {
        var q = new Stack<Mono.Cecil.TypeDefinition>(m.Types);
        while (q.Count > 0) { var t = q.Pop(); yield return t; foreach (var n in t.NestedTypes) q.Push(n); }
    }
    static void Empty(Mono.Cecil.ModuleDefinition m, Mono.Cecil.MethodDefinition md)
    {
        var il = new Mono.Cecil.Cil.MethodBody(md); md.Body = il; il.InitLocals = true;
        var p = il.GetILProcessor();
        var r = md.ReturnType;
        if (r.FullName != "System.Void")
        {
            var v = new Mono.Cecil.Cil.VariableDefinition(r); il.Variables.Add(v);
            p.Emit(Mono.Cecil.Cil.OpCodes.Ldloc, v);
        }
        p.Emit(Mono.Cecil.Cil.OpCodes.Ret);
    }
    static void Rand(Mono.Cecil.ModuleDefinition m)
    {
        var rt = m.Types.First(t => t.FullName == "UnityEngine.Random");
        var rnd = m.ImportReference(typeof(System.Random));
        var field = new Mono.Cecil.FieldDefinition("SimRng", Mono.Cecil.FieldAttributes.Public | Mono.Cecil.FieldAttributes.Static, rnd);
        rt.Fields.Add(field);
        var next = m.ImportReference(typeof(System.Random).GetMethod("NextDouble"));
        var Op = typeof(Mono.Cecil.Cil.OpCodes);
        foreach (var md in rt.Methods)
        {
            if (md.Name == "get_value")
            {
                md.Body = new Mono.Cecil.Cil.MethodBody(md); var p = md.Body.GetILProcessor();
                p.Emit(Mono.Cecil.Cil.OpCodes.Ldsfld, field); p.Emit(Mono.Cecil.Cil.OpCodes.Callvirt, next); p.Emit(Mono.Cecil.Cil.OpCodes.Conv_R4); p.Emit(Mono.Cecil.Cil.OpCodes.Ret);
            }
            else if (md.Name == "Range" && md.Parameters[0].ParameterType.FullName == "System.Single")
            {
                md.Body = new Mono.Cecil.Cil.MethodBody(md); var p = md.Body.GetILProcessor();
                p.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0); p.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_1); p.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0); p.Emit(Mono.Cecil.Cil.OpCodes.Sub);
                p.Emit(Mono.Cecil.Cil.OpCodes.Ldsfld, field); p.Emit(Mono.Cecil.Cil.OpCodes.Callvirt, next); p.Emit(Mono.Cecil.Cil.OpCodes.Conv_R4); p.Emit(Mono.Cecil.Cil.OpCodes.Mul); p.Emit(Mono.Cecil.Cil.OpCodes.Add); p.Emit(Mono.Cecil.Cil.OpCodes.Ret);
            }
            else if (md.Name == "Range" && md.Parameters[0].ParameterType.FullName == "System.Int32")
            {
                md.Body = new Mono.Cecil.Cil.MethodBody(md); var p = md.Body.GetILProcessor();
                p.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0); p.Emit(Mono.Cecil.Cil.OpCodes.Conv_R8); p.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_1); p.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0); p.Emit(Mono.Cecil.Cil.OpCodes.Sub); p.Emit(Mono.Cecil.Cil.OpCodes.Conv_R8);
                p.Emit(Mono.Cecil.Cil.OpCodes.Ldsfld, field); p.Emit(Mono.Cecil.Cil.OpCodes.Callvirt, next); p.Emit(Mono.Cecil.Cil.OpCodes.Mul); p.Emit(Mono.Cecil.Cil.OpCodes.Add); p.Emit(Mono.Cecil.Cil.OpCodes.Conv_I4); p.Emit(Mono.Cecil.Cil.OpCodes.Ret);
            }
        }
    }
}

static class Run
{
    const string StreamingAssets = @"E:\steam\steamapps\common\Rain World\RainWorld_Data\StreamingAssets";
    static void Natives()
    {
        typeof(UnityEngine.Random).GetField("SimRng").SetValue(null, P.Rng);
        P.Stub(typeof(Player), "WatcherUpdate", null, new Action<Action<Player>, Player>((o, p) => { }));
        P.Stub(typeof(Application), "get_persistentDataPath", null, new Func<Func<string>, string>(o => Sandbox));
        // 现场建的图存 simmod/navcache（run.sh 联到 gcache 按导航键分的目录），各局共用
        P.Stub(typeof(RwTerraria.Tribes.NavStore), "get_CacheDir", null, new Func<Func<string>, string>(o => Path.Combine(Path.GetDirectoryName(typeof(P).Assembly.Location), "simmod", "navcache")));
        P.Stub(typeof(Application), "get_streamingAssetsPath", null, new Func<Func<string>, string>(o => StreamingAssets));
        // 给空目录：自动测试找不到配置就不启动，也碰不到真实游戏目录里别的会话的测试配置
        P.Stub(typeof(Application), "get_dataPath", null, new Func<Func<string>, string>(o => Path.Combine(Path.GetDirectoryName(typeof(P).Assembly.Location), "simgame", "RainWorld_Data")));
        Type platform = Assembly.Load("Assembly-CSharp-firstpass").GetType("Kittehface.Framework20.Platform");
        P.Stub(platform, "get_systemMenuShowingExplicit", null, new Func<Func<bool>, bool>(o => false));
        P.Stub(typeof(RoomCamera), "Update", null, new Action<Action<RoomCamera>, RoomCamera>((o, c) => { }));
        P.Stub(typeof(LizardVoice), "GetMyVoiceTrigger", null, new Func<Func<LizardVoice, SoundID>, LizardVoice, SoundID>((o, v) => SoundID.None));
        P.Stub(typeof(LizardVoice), "Update", null, new Action<Action<LizardVoice>, LizardVoice>((o, v) => { }));
        P.Stub(typeof(AssetManager), "SafeWWWLoadTexture", null, new LoadTexHook((LoadTex o, ref Texture2D t, string path, bool clamp, bool crisp) => t));
        P.Stub(typeof(RWInput), "PlayerRecentController", new[] { typeof(int) }, new Func<Func<int, Rewired.Controller>, int, Rewired.Controller>((o, i) => null));
        P.Stub(typeof(RWInput), "PlayerRecentController", new[] { typeof(int), typeof(RainWorld) }, new Func<Func<int, RainWorld, Rewired.Controller>, int, RainWorld, Rewired.Controller>((o, i, r) => null));
        // 房间在后台线程准备，第一次更新就等它准备完，每次运行才一样
        P.Stub(typeof(RoomPreparer), "Update", null, new Action<Action<RoomPreparer>, RoomPreparer>((o, p) => { do o(p); while (!p.done); NoCreatures(); }));
        P.Stub(typeof(FAtlasManager), "ActuallyLoadAtlasOrImage", null, new Func<Func<FAtlasManager, string, string, string, FAtlas>, FAtlasManager, string, string, string, FAtlas>((o, m, n, i, d) => { try { return o(m, n, i, d); } catch (FutileException) { return null; } }));
        P.Stub(typeof(FAtlasManager), "GetElementWithName", null, new Func<Func<FAtlasManager, string, FAtlasElement>, FAtlasManager, string, FAtlasElement>((o, m, n) => { try { return o(m, n); } catch (FutileException) { return new FAtlasElement { name = n, sourcePixelSize = new Vector2(10f, 10f), sourceSize = new Vector2(10f, 10f) }; } }));
        // 当作族群所在房一直在画面里
        P.Stub(typeof(GraphicsModule), "get_ShouldBeCulled", null, new Func<Func<GraphicsModule, bool>, GraphicsModule, bool>((o, g) => false));
        P.Stub(typeof(RainWorld), "GetPlayerHandler", null, new Func<Func<RainWorld, int, PlayerHandler>, RainWorld, int, PlayerHandler>((o, r, i) => null));
    }
    delegate Texture2D LoadTex(ref Texture2D t, string path, bool clamp, bool crisp);
    delegate Texture2D LoadTexHook(LoadTex orig, ref Texture2D t, string path, bool clamp, bool crisp);
    internal static World world; internal static RainWorldGame game;
    // 存档沙盒：每次启动复制一份玩家存档目录（除备份），写存档只写这份副本
    static readonly string Sandbox = Path.Combine(Path.GetDirectoryName(typeof(P).Assembly.Location), "simdata");

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (string d in Directory.GetDirectories(from)) if (Path.GetFileName(d) != "backup" && Path.GetFileName(d) != "navcache") CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    internal static void Init()
    {
        if (Directory.Exists(Sandbox)) Directory.Delete(Sandbox, true);
        CopyDir(P.PersistentData, Sandbox);
        Natives();
        ExtEnumInitializer.InitTypes();
        DLCSharedEnums.RegisterAllEnumExtensions();
        MoreSlugcats.MoreSlugcatsEnums.RegisterAllEnumExtensions();
        Watcher.WatcherEnums.RegisterAllEnumExtensions();
        ModManager.MSC = true; ModManager.MMF = true; ModManager.CoopAvailable = true;
        P.SetConfig();
        StaticWorld.InitStaticWorld();
        game = P.New<RainWorldGame>();
        var rw = P.New<RainWorld>();
        rw.options = P.New<Options>();
        rw.options.controls = new[] { P.New<Options.ControlSetup>(), P.New<Options.ControlSetup>(), P.New<Options.ControlSetup>(), P.New<Options.ControlSetup>() };
        rw.options.jollyPlayerOptionsArray = Enumerable.Range(0, 4).Select(i => P.New<JollyCoop.JollyMenu.JollyPlayerOptions>()).ToArray();
        foreach (var j in rw.options.jollyPlayerOptionsArray) j.customPlayerName = "";
        game.rainWorld = rw;
        game.cameras = new RoomCamera[0];
        foreach (var f in typeof(Room).GetFields(BindingFlags.Static | BindingFlags.Public))
            if (f.Name.StartsWith("Sim_")) f.SetValue(null, FormatterServices.GetUninitializedObject(f.FieldType));
        Custom.rainWorld = rw;
        world = P.New<World>();
        world.game = game;
        P.Stub(typeof(RainWorldGame), "GameOver", null, new Action<Action<RainWorldGame, Creature.Grasp>, RainWorldGame, Creature.Grasp>((o, g, gr) => { }));
        var sv = rw.setup; sv.lungs = 128; rw.setup = sv; // 默认值，耗气公式要除以它
        Futile.atlasManager = new FAtlasManager();
        Futile.stage = new FStage("Futile.stage");
        object plugin = FormatterServices.GetUninitializedObject(typeof(RwTerraria.Core.Plugin));
        typeof(RwTerraria.Core.Plugin).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(plugin, null);
        var log = new BepInEx.Logging.ManualLogSource("RwTerraria");
        log.LogEvent += (s, e) => { if (e.Level <= BepInEx.Logging.LogLevel.Info) Console.WriteLine($"LOG {e.Level} {e.Data}"); };
        RwTerraria.Core.Log.Source = log;
        RwTerraria.Saves.TerraSession.Begin(RwTerraria.Saves.CharacterStore.List()[0], RwTerraria.Saves.WorldStore.List()[0]);
    }

    internal static Room RealRoom(string name)
    {
        World w = LoadRegion(name.Split('_')[0]);
        return Realize(w.GetAbstractRoom(name) ?? throw new Exception("区域里没有这间房：" + name));
    }

    internal static World LoadRegion(string regionName)
    {
        typeof(Custom).GetField("rootFolderDirectory", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, StreamingAssets);
        ModManager.Expedition = true; ModManager.JollyCoop = true;
        string[] mods = { @"E:\steam\steamapps\workshop\content\312520\3388224007", "rwremix", "moreslugcats", "jollycoop", "rwterraria", "expedition" };
        ModManager.ActiveMods = mods.Select((m, i) => new ModManager.Mod { id = Path.GetFileName(m), path = m.Contains("\\") ? m : Path.Combine(StreamingAssets, "mods", m), enabled = true, loadOrder = i }).ToList();
        var rw = game.rainWorld;
        rw.setup = RainWorld.LoadSetupValues(true);
        game.manager = P.New<ProcessManager>();
        game.manager.rainWorld = rw;
        game.manager.menuSetup = new ProcessManager.MenuSetup(rw.setup) { startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.Load };
        rw.progression = new PlayerProgression(rw, true, false);
        game.session = new StoryGameSession(SlugcatStats.Name.White, game);
        game.globalRain = new GlobalRain(game);
        var timeline = SlugcatStats.SlugcatToTimeline(SlugcatStats.Name.White);
        game.overWorld = P.New<OverWorld>();
        game.overWorld.game = game;
        game.overWorld.regions = Region.LoadAllRegions(timeline);
        Region region = game.overWorld.regions.First(r => r.name == regionName);
        var wl = new WorldLoader(game, SlugcatStats.Name.White, timeline, false, regionName, region, game.setupValues);
        wl.NextActivity();
        for (int f = 0; !wl.Finished; f++)
        {
            if (f > 20000) throw new Exception("区域载入超时：" + wl.activity);
            wl.Update(); System.Threading.Thread.Sleep(1);
        }
        world = wl.ReturnWorld();
        game.overWorld.activeWorld = world;

        game.processActive = true;
        game.shortcuts = new ShortcutHandler(game);
        game.pathfinderResourceDivider = new PathfinderResourceDivider(game);
        game.abstractSpaceVisualizer = P.New<AbstractSpaceVisualizer>();
        // 游戏里总有一个镜头（影响线虫剔除等玩法），这里只给逻辑状态，看着别的房间
        if (game.cameras.Length == 0) { var cam = P.New<RoomCamera>(); cam.game = game; game.cameras = new[] { cam }; cam.spriteLeasers = new List<RoomCamera.SpriteLeaser>(); cam.SpriteLayerIndex = new Dictionary<string, int> { { "Items", 0 }, { "Background", 1 } }; cam.SpriteLayers = new FContainer[2]; }   // 扔出武器时要换绘制层
        // 藤蔓构造时要取调色板颜色
        game.cameras[0].currentPalette.texture = P.New<Texture2D>();
        return world;
    }

    internal static Room Realize(AbstractRoom ar)
    {
        ar.RealizeRoom(world, game);
        world.loadingRooms.First(p => p.room == ar.realizedRoom).Update();
        game.shortcuts.transportVessels.Clear(); game.shortcuts.betweenRoomsWaitingLobby.Clear(); game.shortcuts.borderTravelVessels.Clear();
        return ar.realizedRoom;
    }


    // 导航测试要受控：每间房准备好就清掉生物（测试的猫除外）
    internal static void NoCreatures()
    {
        if (world?.abstractRooms == null) return;   // 区域载入中也会跑 RoomPreparer，那时世界还没建好
        foreach (AbstractRoom r in world.abstractRooms.Concat(new[] { world.offScreenDen }).Where(r => r != null))
        {
            foreach (AbstractCreature c in r.creatures.Where(c => !(c.realizedCreature is Player)).ToList()) { c.realizedCreature?.Destroy(); r.RemoveEntity(c); }
            r.entitiesInDens.RemoveAll(e => e is AbstractCreature);
        }
    }

    internal static void Go(string[] args)
    {
        try { Init(); Host.Go(args); }
        catch (Exception e) { Dump("run", e); }
    }

    internal static void Dump(string what, Exception e)
    {
        while (e.InnerException != null) e = e.InnerException;
        Console.WriteLine($"FAIL {what}: {e.GetType().Name} {e.Message}");
        // 钩子改写过的方法在帧里没有类名，原始堆栈文本里带着 DMD<原方法名>
        foreach (string l in (e.StackTrace ?? "").Split('\n').Take(6)) Console.WriteLine("   | " + l.Trim());
        var st = new System.Diagnostics.StackTrace(e, false);
        for (int i = 0; i < Math.Min(9, st.FrameCount); i++)
        {
            var f = st.GetFrame(i); var mb = f.GetMethod(); int off = f.GetILOffset();
            Console.WriteLine($"   {mb?.DeclaringType?.Name}.{mb?.Name} IL {off:x}");
            if (i > 0 || mb == null || mb.DeclaringType.Assembly.GetName().Name != "Assembly-CSharp") continue;
            var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(P.Patched + @"\Assembly-CSharp.dll");
            var type = asm.MainModule.GetType(mb.DeclaringType.FullName.Replace('+', '/'));
            var md = type?.Methods.FirstOrDefault(m => m.Name == mb.Name && m.Parameters.Count == mb.GetParameters().Length);
            if (md == null) continue;
            var ins = md.Body.Instructions.ToList();
            int k = ins.FindIndex(x => x.Offset >= off); if (k < 0) k = ins.Count - 1;
            for (int j = Math.Max(0, k - 8); j <= Math.Min(ins.Count - 1, k + 3); j++)
                if (ins[j].Operand is Mono.Cecil.MemberReference || j == k) Console.WriteLine($"      {(j == k ? ">>" : "  ")} {ins[j].OpCode} {(ins[j].Operand as Mono.Cecil.MemberReference)?.Name}");
        }
    }
}


