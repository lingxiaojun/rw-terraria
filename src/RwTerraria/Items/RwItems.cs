using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    internal enum ThrowAi { None, Javelin, Spin, Toss }

    internal enum EatEffect { None, Karma, Mushroom }

    internal sealed class RwItem
    {
        internal int Type;
        internal string IconAsset;
        internal string NameKey => "item." + Type;
        internal string Name => Core.Lang.Get(NameKey);
        private AbstractPhysicalObject.AbstractObjectType _object;
        /// <summary>DLC 物件类型在本类初始化时还没注册，按名字（Dlc）用到时再取。</summary>
        internal string Dlc;
        internal AbstractPhysicalObject.AbstractObjectType Object
        {
            get => _object ?? (Dlc != null && ExtEnumBase.TryParse(typeof(AbstractPhysicalObject.AbstractObjectType), Dlc, false, out ExtEnumBase e)
                ? _object = (AbstractPhysicalObject.AbstractObjectType)e : null);
            set => _object = value;
        }
        internal (string element, Color tint)[] Layers;
        internal bool Edible;
        internal ThrowAi Throw;
        internal bool Explosive, Electric;
        internal EatEffect Effect;
        internal bool Stateful;
        internal bool HeldEffect;
        internal int AutoPickup;
    }

    // 雨世界物品与自定义物品的注册；自定义 id 从 100000 起，避开泰拉物品。
    internal static class RwItems
    {
        internal const int FirstId = 100000;
        internal const int MimicMembrane = 100070;
        internal const int CompressedAirSac = 100071;
        internal const int SteelBeakBlade = 100073, MirosShears = 100074;
        internal const int KingTuskHook = 100077;
        internal const int CentiwingWings = 100079;
        internal const int KelpWhip = 100080;
        internal const int LizardSkullShield = 100090, VultureFeatherCape = 100091;
        internal const int SuLizardBag = 100092, HiVultureBag = 100093, SpiderQueenBag = 100094, VsVultureBag = 100099, SiCentiwingBag = 100101;
        /// <summary>网弹同号。</summary>
        internal const int SpiderGland = 100096;
        internal const int MirosWings = 100098;
        /// <summary>持握弹幕同号。</summary>
        internal const int MirosEye = 100102;
        /// <summary>召唤增益同号；随从的头、两种身节、尾连号。</summary>
        internal const int CentiwingStaff = 100103, CentiwingMinion = 100104;
        /// <summary>巨口弹幕同号。</summary>
        internal const int LeviathanMaw = 100155;
        internal const int SuLizardRelic = 100156, HiVultureRelic = 100157, SpiderQueenRelic = 100158, VsVultureRelic = 100159, SiCentiwingRelic = 100160;
        internal static readonly Dictionary<int, string> Relics = new Dictionary<int, string>
        {
            [SuLizardRelic] = "su_lizard_relic", [HiVultureRelic] = "hi_vulture_relic", [SpiderQueenRelic] = "spider_queen_relic",
            [VsVultureRelic] = "vs_vulture_relic", [SiCentiwingRelic] = "si_centiwing_relic",
        };
        /// <summary>蜥鳞套的穿戴槽号同物品号。</summary>
        internal const int LizardScale = 100110, LizardHelmet = 100111, LizardMail = 100112, LizardGreaves = 100113,
            LizardAntennae = 100114, LizardWhiskers = 100115, LizardGills = 100116, QuakeHammer = 100126;
        internal const int Whistle = 100117, WhistleGather = 100124, WhistleDismiss = 100125;
        /// <summary>毒针、蛛卵与各自弹幕同号，蛛群杖与召唤增益同号。</summary>
        internal const int SpiderFang = 100118, SpiderFangDagger = 100119, PoisonNeedle = 100120, SpiderEgg = 100121,
            SpiderSwarmStaff = 100122, SwarmSpider = 100123;
        internal const string LizardSetKey = "item.lizardSet";
        internal const string LizardHelmetSheet = "items/sprites/lizard_helmet_worn.png", LizardMailSheet = "items/sprites/lizard_mail_worn.png",
            LizardGreavesSheet = "items/sprites/lizard_greaves_worn.png", JetRingBootsSheet = "items/sprites/jet_ring_boots_worn.png";
        private const int ShadowArmorSlot = 5;

        internal static int ArmorBase(int slot) => slot == LizardHelmet || slot == LizardMail || slot == LizardGreaves || CentiItems.IsArmor(slot) ? ShadowArmorSlot : slot;
        /// <summary>6 帧竖排：0 地面半抬、1 空中展开、2~5 振翅。</summary>
        internal const string CentiwingWingsSheet = "items/sprites/centiwing_wings_worn.png";
        /// <summary>8 帧竖排：0 收起、1 展开、2~7 一轮振翅。</summary>
        internal const string MirosWingsSheet = "items/sprites/miros_wings_worn.png";
        internal const string LizardSkullShieldSheet = "items/sprites/lizard_skull_shield_worn.png";
        internal const string VultureFeatherCapeSheet = "items/sprites/vulture_feather_cape_worn.png";
        internal const string VultureFeatherCapeFrontSheet = "items/sprites/vulture_feather_cape_front.png";
        internal const int BlueRotHook = 100060, YellowRotHook = 100061;
        internal const int BlueDeadFungus = 100062, YellowDeadFungus = 100063;
        internal const int RotSprayer = 100064, RotSolution = 100065;
        internal const int Rock = 100000, Spear = 100001, ExplosiveSpear = 100002, ElectricSpear = 100003;
        internal const int DangleFruit = 100010, EggBugEgg = 100012, SlimeMold = 100013, JellyFish = 100014, KarmaFlower = 100015, Mushroom = 100016, WaterNut = 100017, SwollenWaterNut = 100018;
        internal const int DataPearl = 100040, ScavengerBomb = 100042, FlareBomb = 100043, PuffBall = 100044, FirecrackerPlant = 100045, Lantern = 100046,
            VultureMask = 100047, BubbleGrass = 100048, FlyLure = 100049, NeedleEgg = 100050, OverseerCarcass = 100051, SLOracleSwarmer = 100052, SSOracleSwarmer = 100053,
            OverseerSeed = 100055;
        internal const int MushroomBrew = 100192, WormGrassWard = 100193;
        internal const int SporePlant = 100149, SingularityBomb = 100150, LillyPuck = 100151, GooieDuck = 100152, DandelionPeach = 100153, GlowWeed = 100154;
        /// <summary>监视者胚体是带这个 ownerIterator 的监视者残骸，存档串里保留。</summary>
        internal const int SeedOwner = 55;
        internal static readonly Color FpOverseerColor = new Color(38f / 85f, 46f / 51f, 0.76862746f);
        internal const int WellFedFrames = 7200;

        private static Dictionary<string, object> _kinds, _entries;
        private static Dictionary<string, int> _keys;

        /// <summary>items.json 的 items：rw:名 → 编号与数值（与 tml 共用）。</summary>
        internal static Dictionary<string, object> Entries
        {
            get
            {
                if (_entries == null)
                {
                    Dictionary<string, object> data = ContentDb.Read("items/items.json");
                    _kinds = ContentDb.Obj(data, "kinds") ?? new Dictionary<string, object>();
                    _entries = ContentDb.Obj(data, "items") ?? new Dictionary<string, object>();
                }
                return _entries;
            }
        }

        internal static Dictionary<string, int> Keys
        {
            get
            {
                if (_keys != null) return _keys;
                _keys = new Dictionary<string, int>();
                foreach (KeyValuePair<string, object> kv in Entries) _keys[kv.Key] = ContentDb.Int(kv.Value as Dictionary<string, object>, "id", 0);
                return _keys;
            }
        }

        internal static readonly Dictionary<int, RwItem> All = new Dictionary<int, RwItem>();

        static RwItems()
        {
            var obj = AbstractPhysicalObject.AbstractObjectType.Rock;
            Add(new RwItem { Type = Rock, Object = obj, Throw = ThrowAi.Spin });
            Add(new RwItem { Type = Spear, Object = AbstractPhysicalObject.AbstractObjectType.Spear, Throw = ThrowAi.Javelin });
            Add(new RwItem { Type = ExplosiveSpear, Object = AbstractPhysicalObject.AbstractObjectType.Spear, Throw = ThrowAi.Javelin, Explosive = true,
                Layers = new[] { ("Symbol_FireSpear", new Color(46f / 51f, 0.05490196f, 0.05490196f)) } });
            Add(new RwItem { Type = ElectricSpear, Object = AbstractPhysicalObject.AbstractObjectType.Spear, Throw = ThrowAi.Javelin, Electric = true, Stateful = true,
                Layers = new[] { ("Symbol_ElectricSpear", new Color(0f, 0f, 1f)) } });
            Add(new RwItem { Type = DangleFruit, Object = AbstractPhysicalObject.AbstractObjectType.DangleFruit, Edible = true });
            Add(new RwItem { Type = EggBugEgg, Object = AbstractPhysicalObject.AbstractObjectType.EggBugEgg, Edible = true });
            Add(new RwItem { Type = SlimeMold, Object = AbstractPhysicalObject.AbstractObjectType.SlimeMold, Edible = true });
            Add(new RwItem { Type = JellyFish, Object = AbstractPhysicalObject.AbstractObjectType.JellyFish, Edible = true });
            Add(new RwItem { Type = KarmaFlower, Object = AbstractPhysicalObject.AbstractObjectType.KarmaFlower, Effect = EatEffect.Karma,
                Layers = new[] { ("FlowerMarker", Color.Lerp(Color.white, RainWorld.GoldRGB, 0.5f)) } });
            Add(new RwItem { Type = Mushroom, Object = AbstractPhysicalObject.AbstractObjectType.Mushroom, Effect = EatEffect.Mushroom });
            Add(new RwItem { Type = WaterNut, Object = AbstractPhysicalObject.AbstractObjectType.WaterNut, Throw = ThrowAi.Spin });
            Add(new RwItem { Type = SwollenWaterNut, Object = AbstractPhysicalObject.AbstractObjectType.WaterNut, Edible = true,
                Layers = new[] { ("Symbol_WaterNut", new Color(0.3f, 0.6f, 1f)) } });
            Other(ScavengerBomb, AbstractPhysicalObject.AbstractObjectType.ScavengerBomb, ThrowAi.Spin, false);
            Other(FlareBomb, AbstractPhysicalObject.AbstractObjectType.FlareBomb, ThrowAi.Spin, false);
            Other(PuffBall, AbstractPhysicalObject.AbstractObjectType.PuffBall, ThrowAi.Spin, false);
            Other(FirecrackerPlant, AbstractPhysicalObject.AbstractObjectType.FirecrackerPlant, ThrowAi.Spin, false);
            Other(DataPearl, AbstractPhysicalObject.AbstractObjectType.DataPearl, ThrowAi.None, true);
            Other(Lantern, AbstractPhysicalObject.AbstractObjectType.Lantern, ThrowAi.None, false);
            Other(VultureMask, AbstractPhysicalObject.AbstractObjectType.VultureMask, ThrowAi.None, true);
            Other(BubbleGrass, AbstractPhysicalObject.AbstractObjectType.BubbleGrass, ThrowAi.None, true);
            Other(FlyLure, AbstractPhysicalObject.AbstractObjectType.FlyLure, ThrowAi.None, false);
            Other(NeedleEgg, AbstractPhysicalObject.AbstractObjectType.NeedleEgg, ThrowAi.None, false);
            Other(OverseerCarcass, AbstractPhysicalObject.AbstractObjectType.OverseerCarcass, ThrowAi.None, true);
            Add(new RwItem { Type = OverseerSeed, Object = AbstractPhysicalObject.AbstractObjectType.OverseerCarcass, Stateful = true,
                Layers = new[] { ("Kill_Overseer", FpOverseerColor) } });
            All[Lantern].HeldEffect = true;
            All[FlyLure].HeldEffect = true;
            Add(new RwItem { Type = SLOracleSwarmer, Object = AbstractPhysicalObject.AbstractObjectType.SLOracleSwarmer, Edible = true, Stateful = true });
            Add(new RwItem { Type = SSOracleSwarmer, Object = AbstractPhysicalObject.AbstractObjectType.SSOracleSwarmer, Edible = true, Stateful = true });
            Other(SporePlant, AbstractPhysicalObject.AbstractObjectType.SporePlant, ThrowAi.Spin, false);
            Add(new RwItem { Type = SingularityBomb, Dlc = "SingularityBomb", Throw = ThrowAi.Spin });
            Add(new RwItem { Type = LillyPuck, Dlc = "LillyPuck", Edible = true });
            Add(new RwItem { Type = GooieDuck, Dlc = "GooieDuck", Edible = true, HeldEffect = true });
            Add(new RwItem { Type = DandelionPeach, Dlc = "DandelionPeach", Edible = true });
            Add(new RwItem { Type = GlowWeed, Dlc = "GlowWeed", Edible = true, HeldEffect = true });
        }

        private static void Other(int type, AbstractPhysicalObject.AbstractObjectType obj, ThrowAi use, bool stateful) =>
            Add(new RwItem { Type = type, Object = obj, Throw = use, Stateful = stateful });

        private static void Add(RwItem r) => All[r.Type] = r;

        internal static RwItem Get(int type) => All.TryGetValue(type, out RwItem r) ? r : null;

        internal const string LookPrefix = "rwlook:";
        private static readonly Dictionary<int, string> Looks = new Dictionary<int, string>();

        /// <summary>手持、吃、投出时用实物渲染图；还没画好或没有的返回 null，照旧用图标。</summary>
        internal static string Look(int type)
        {
            if (Looks.TryGetValue(type, out string look)) return look;
            string name = null;
            foreach (KeyValuePair<string, int> kv in Keys) if (kv.Value == type) name = kv.Key;
            look = name != null && System.IO.File.Exists(System.IO.Path.Combine(Saves.TmlRenders.Dir, name + ".png")) ? LookPrefix + name : null;
            if (look != null || Saves.TmlRenders.Done != null) Looks[type] = look;
            return look;
        }

        internal static void Register(Action<ItemDef> add)
        {
            CritterItems.AddObjects();
            foreach (KeyValuePair<string, object> kv in Entries)
            {
                var e = (Dictionary<string, object>)kv.Value;
                if (ContentDb.Has(e, "building")) continue;
                ItemDef d = Def(kv.Key, e);
                RwItem r = Get(d.Type) ?? (All[d.Type] = new RwItem { Type = d.Type });
                if (ContentDb.Str(e, "sprite") is string sprite) r.IconAsset = "items/sprites/" + sprite + ".png";
                d.Rw = r;
                d.DisplayName = r.NameKey;
                if (r.Object != null || r.Dlc != null)
                    r.AutoPickup = r.Type == ElectricSpear ? 0 : r.Stateful ? 1 : r.Type == Rock || r.Type == WaterNut ? 20 : r.Type == Spear || r.Type == ExplosiveSpear ? d.MaxStack : d.Consumable ? 10 : 5;
                add(d);
            }
            ArmorSet.Add(new ArmorSet { Head = LizardHelmet, Body = LizardMail, Legs = LizardGreaves, TextKey = LizardSetKey });
            ArmorSet.Add(new ArmorSet { Head = CentiItems.HelmBase, Body = CentiItems.Mail, Legs = CentiItems.LegsBase, TextKey = CentiItems.SetKey });
        }

        internal static ItemDef Def(string key, Dictionary<string, object> e)
        {
            int original = ContentDb.Int(e, "base", 0);
            ItemDef d = original > 0 ? ItemDef.Get(original)?.Clone() ?? new ItemDef() : new ItemDef();
            d.Type = ContentDb.Int(e, "id", 0);
            d.NameKey = key;
            if (ContentDb.Bool(e, "reskin")) d.Reskin = original;
            Apply(d, e, key);
            return d;
        }

        private static readonly HashSet<string> NotFields = new HashSet<string> { "id", "sprite", "base", "kind", "reskin", "wing", "building" };

        private static void Apply(ItemDef d, Dictionary<string, object> layer, string key)
        {
            if (ContentDb.Str(layer, "kind") is string kind)
            {
                if (ContentDb.Obj(_kinds, kind) is Dictionary<string, object> k) Apply(d, k, key);
                else Log.Error($"items.json {key}: unknown kind {kind}");
            }
            foreach (KeyValuePair<string, object> kv in layer)
            {
                if (NotFields.Contains(kv.Key)) continue;
                FieldInfo f = typeof(ItemDef).GetField(char.ToUpperInvariant(kv.Key[0]) + kv.Key.Substring(1), BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null) { Log.Error($"items.json {key}: unknown field {kv.Key}"); continue; }
                object v = kv.Value as string == "self" ? d.Type : kv.Value;
                f.SetValue(d, v == null || f.FieldType == typeof(string) ? v : Convert.ChangeType(v, f.FieldType, CultureInfo.InvariantCulture));
            }
            if (layer.ContainsKey("useTime") && !layer.ContainsKey("useAnimation")) d.UseAnimation = d.UseTime;
        }

        internal static RwItem For(PhysicalObject o)
        {
            if (o is Creature c) return CritterItems.For(c);
            if (o is global::SporePlant sp && (sp.Used || sp.Swarming || sp.releaseBeesDelay > 0)) return null;
            if (o is MoreSlugcats.SingularityBomb sg && sg.ignited) return null;
            if (o is global::ExplosiveSpear) return All[ExplosiveSpear];
            if (o is global::Spear s) return s.abstractSpear.needle || s.bugSpear ? null : All[s.abstractSpear.electric ? ElectricSpear : Spear];
            if (o is global::SwollenWaterNut) return All[SwollenWaterNut];
            if (o is global::WaterNut) return All[WaterNut];
            return ByType(o.abstractPhysicalObject);
        }

        internal static RwItem For(AbstractPhysicalObject a)
        {
            if (a.realizedObject != null) return For(a.realizedObject);
            if (a is AbstractCreature) return null;
            if (a is AbstractSpear s) return s.needle ? null : All[s.explosive ? ExplosiveSpear : s.electric ? ElectricSpear : Spear];
            return ByType(a);
        }

        private static RwItem ByType(AbstractPhysicalObject a)
        {
            AbstractPhysicalObject.AbstractObjectType t = a.type;
            if (a is global::OverseerCarcass.AbstractOverseerCarcass oc) return All[oc.ownerIterator == SeedOwner ? OverseerSeed : OverseerCarcass];
            if (_byObjectFor != All.Count)
            {
                _byObjectFor = All.Count;
                _byObject.Clear();
                foreach (RwItem r in All.Values)
                    if (r.Object != null && r.Type != ExplosiveSpear && r.Type != ElectricSpear && r.Type != Spear && !_byObject.ContainsKey(r.Object)) _byObject[r.Object] = r;
            }
            return _byObject.TryGetValue(t, out RwItem hit) ? hit : null;
        }

        // 每拍都要查，逐项比对太慢；All 增删后重建
        private static readonly Dictionary<AbstractPhysicalObject.AbstractObjectType, RwItem> _byObject = new Dictionary<AbstractPhysicalObject.AbstractObjectType, RwItem>();
        private static int _byObjectFor = -1;

        /// <summary>带状态实物的背包数据："图标参数|存档串"。</summary>
        internal static string DataOf(RwItem r, PhysicalObject o)
        {
            if (o is Creature c) return CritterItems.Stamp(r.Type == CritterItems.Corpse ? c.Template.type.value : c.dead ? CritterItems.Dead : "");
            if (!r.Stateful) return null;
            IconSymbol.IconSymbolData? icon = ItemSymbol.SymbolDataFromItem(o.abstractPhysicalObject);
            if (r.Type == DataPearl && (icon?.intData ?? 0) <= 0) return null;
            return (icon?.intData ?? 0) + "|" + o.abstractPhysicalObject.ToString();
        }

        internal static int IconData(string data)
        {
            int bar = data?.IndexOf('|') ?? -1;
            return bar > 0 && int.TryParse(data.Substring(0, bar), out int v) ? v : 0;
        }

        internal static bool IsWorldObject(int type) => Get(type) is RwItem r && (r.Object != null || CritterItems.Is(type));

        /// <summary>不经 ReleaseGrasp，免得记成玩家放在地上的东西。</summary>
        internal static void Delete(PhysicalObject o)
        {
            if (o.room?.game.session is StoryGameSession s && AbstractPhysicalObject.UsesAPersistantTracker(o.abstractPhysicalObject)) s.RemovePersistentTracker(o.abstractPhysicalObject);
            o.AllGraspsLetGoOfThisObject(true);
            o.Destroy();
            o.abstractPhysicalObject.Destroy();
        }

        internal static PhysicalObject SpawnObject(Room room, RwItem r, Vector2 pos, string data = null)
        {
            if (CritterItems.Is(r.Type)) return CritterItems.Spawn(room, r.Type, pos, data);
            WorldCoordinate wc = room.GetWorldCoordinate(pos);
            int bar = data?.IndexOf('|') ?? -1;
            AbstractPhysicalObject restored = bar >= 0 ? SaveState.AbstractPhysicalObjectFromString(room.world, data.Substring(bar + 1)) : null;
            if (restored != null)
            {
                restored.pos = wc;
                room.abstractRoom.AddEntity(restored);
                restored.RealizeInRoom();
                foreach (BodyChunk ch in restored.realizedObject.bodyChunks) ch.HardSetPosition(pos);
                if (ModManager.MMF && MoreSlugcats.MMF.cfgKeyItemTracking.Value && room.game.session is StoryGameSession s && AbstractPhysicalObject.UsesAPersistantTracker(restored))
                    s.AddNewPersistentTracker(restored, room.world);
                return restored.realizedObject;
            }
            AbstractPhysicalObject a = NewAbstract(room, r, wc, room.game.GetNewID());
            room.abstractRoom.AddEntity(a);
            a.RealizeInRoom();
            foreach (BodyChunk ch in a.realizedObject.bodyChunks) ch.HardSetPosition(pos);
            return a.realizedObject;
        }

        // 有专门抽象类的要用它的构造，否则实体化后取不到自己的字段
        internal static AbstractPhysicalObject NewAbstract(Room room, RwItem r, WorldCoordinate wc, EntityID id)
        {
            var t = r.Object;
            return t == AbstractPhysicalObject.AbstractObjectType.Spear ? new AbstractSpear(room.world, null, wc, id, r.Explosive, r.Electric)
                : t == AbstractPhysicalObject.AbstractObjectType.WaterNut ? new global::WaterNut.AbstractWaterNut(room.world, null, wc, id, -1, -1, null, r.Type == SwollenWaterNut)
                : t == AbstractPhysicalObject.AbstractObjectType.OverseerCarcass
                    ? new global::OverseerCarcass.AbstractOverseerCarcass(room.world, null, wc, id, FpOverseerColor, r.Type == OverseerSeed ? SeedOwner : 0)
                : t == AbstractPhysicalObject.AbstractObjectType.DangleFruit ? new global::DangleFruit.AbstractDangleFruit(room.world, null, wc, id, -1, -1, false, null)
                : t == AbstractPhysicalObject.AbstractObjectType.EggBugEgg
                    ? new global::EggBugEgg.AbstractBugEgg(room.world, null, wc, id, Mathf.Lerp(-0.15f, 0.1f, RWCustom.Custom.ClampedRandomVariation(0.5f, 0.5f, 2f)))
                : t == AbstractPhysicalObject.AbstractObjectType.BubbleGrass ? new global::BubbleGrass.AbstractBubbleGrass(room.world, null, wc, id, 1f, -1, -1, null)
                : t == AbstractPhysicalObject.AbstractObjectType.DataPearl
                    ? new global::DataPearl.AbstractDataPearl(room.world, t, null, wc, id, -1, -1, null, global::DataPearl.AbstractDataPearl.DataPearlType.Misc)
                : t == AbstractPhysicalObject.AbstractObjectType.SporePlant ? new global::SporePlant.AbstractSporePlant(room.world, null, wc, id, -1, -1, null, false, true)
                : t == DLCSharedEnums.AbstractObjectType.LillyPuck ? new MoreSlugcats.LillyPuck.AbstractLillyPuck(room.world, null, wc, id, 3, -1, -1, null)
                : t == AbstractPhysicalObject.AbstractObjectType.VultureMask ? new global::VultureMask.AbstractVultureMask(room.world, null, wc, id, id.RandomSeed, false)
                : AbstractConsumable.IsTypeConsumable(t) ? new AbstractConsumable(room.world, t, null, wc, id, -1, -1, null)
                : new AbstractPhysicalObject(room.world, t, null, wc, id);
        }

        internal const string AssetPrefix = "rw:";

        internal static string Asset(int type, string data) => data == null ? AssetPrefix + type : AssetPrefix + type + ":" + IconOf(type, data);

        internal static int IconOf(int type, string data) => type == CritterItems.Corpse ? CritterItems.CorpseIcon(data) : IconData(data);

        internal static (string element, Color tint)[] LayersOf(RwItem r, int intData) =>
            r.Type == CritterItems.Corpse ? new[] { CritterItems.Symbol(new CreatureTemplate.Type(ExtEnum<CreatureTemplate.Type>.values.GetEntry(intData) ?? ""), null) }
            : r.Layers ?? new[] { (ItemSymbol.SpriteNameForItem(r.Object, intData), ItemSymbol.ColorForItem(r.Object, intData)) };

        /// <summary>white：不上物品色。</summary>
        internal static Texture2D Icon(string asset, bool white = false)
        {
            string[] parts = asset.Substring(AssetPrefix.Length).Split(':');
            if (!int.TryParse(parts[0], out int type) || !(Get(type) is RwItem r)) return null;
            if (r.IconAsset != null) return Core.Textures.Load(r.IconAsset);
            int intData = parts.Length > 1 && int.TryParse(parts[1], out int v) ? v : 0;
            var layers = new List<(Color[] px, int w, int h, Color tint)>();
            int w = 1, h = 1;
            (string element, Color tint)[] own = LayersOf(r, intData);
            // 没开 DLC 时它的符号不在图集里，退回基础物件的符号
            if (r.Object != null && !System.Array.Exists(own, l => Futile.atlasManager.DoesContainElementWithName(l.element)))
                own = new[] { (ItemSymbol.SpriteNameForItem(r.Object, intData), ItemSymbol.ColorForItem(r.Object, intData)) };
            foreach ((string el, Color tint) in own)
            {
                Color[] px = ReadElement(el, out int ew, out int eh);
                if (px == null) continue;
                layers.Add((px, ew, eh, tint));
                w = Mathf.Max(w, ew);
                h = Mathf.Max(h, eh);
            }
            if (layers.Count == 0) return null;
            var outPx = new Color[w * h];
            foreach (var l in layers)
            {
                int ox = (w - l.w) / 2, oy = (h - l.h) / 2;
                for (int y = 0; y < l.h; y++)
                    for (int x = 0; x < l.w; x++)
                    {
                        Color s = l.px[y * l.w + x];
                        if (s.a <= 0.01f) continue;
                        Color c = white ? s : new Color(s.r * l.tint.r, s.g * l.tint.g, s.b * l.tint.b, s.a);
                        int i = (y + oy) * w + x + ox;
                        outPx[i] = Color.Lerp(outPx[i], new Color(c.r, c.g, c.b, 1f), c.a);
                        outPx[i].a = Mathf.Max(outPx[i].a, c.a);
                    }
            }
            var tex = new Texture2D(w * 2, h * 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var big = new Color[w * h * 4];
            for (int y = 0; y < h * 2; y++)
                for (int x = 0; x < w * 2; x++) big[y * w * 2 + x] = outPx[(y / 2) * w + x / 2];
            tex.SetPixels(big);
            tex.Apply(false, false);
            return tex;
        }

        // atlas 贴图通常不可读，先 Blit 到临时 RenderTexture 再读回
        internal static Color[] ReadElement(string name, out int w, out int h)
        {
            w = h = 0;
            if (!Futile.atlasManager.DoesContainElementWithName(name)) return null;
            FAtlasElement e = Futile.atlasManager.GetElementWithName(name);
            Texture src = e.atlas?.texture;
            if (src == null) return null;
            w = Mathf.Max(1, Mathf.RoundToInt(e.uvRect.width * src.width));
            h = Mathf.Max(1, Mathf.RoundToInt(e.uvRect.height * src.height));
            return ReadTexture(src, e.uvRect, w, h);
        }

        internal static Color[] ReadTexture(Texture src, Rect uv, int w, int h)
        {
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            RenderTexture prev = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt, new Vector2(uv.width, uv.height), new Vector2(uv.x, uv.y));
                RenderTexture.active = rt;
                var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tmp.Apply(false, false);
                Color[] px = tmp.GetPixels();
                UnityEngine.Object.Destroy(tmp);
                return px;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
