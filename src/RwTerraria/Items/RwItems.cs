using System;
using System.Collections.Generic;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>使用方式：矛照标枪，其余武器旋转扔出，非武器轻抛（无伤害）。</summary>
    internal enum ThrowAi { None, Javelin, Spin, Toss }

    internal enum EatEffect { None, Karma, Mushroom }

    internal sealed class RwItem
    {
        internal int Type;
        internal string IconAsset;
        internal string NameKey => "item." + Type;
        internal string Name => Core.Lang.Get(NameKey);
        internal AbstractPhysicalObject.AbstractObjectType Object;
        internal (string element, Color tint)[] Layers;
        internal int FoodPoints;
        internal ThrowAi Throw;
        internal bool Explosive;
        internal EatEffect Effect;
        /// <summary>带状态（珍珠种类、面具款式等）：背包里存实物存档串，不叠放。</summary>
        internal bool Stateful;
        /// <summary>选中在快捷栏时算拿在手上（见 HeldRwObject）。</summary>
        internal bool HeldEffect;
    }

    // 自定义物品 id 从 100000 起，避开泰拉物品。
    internal static class RwItems
    {
        internal const int FirstId = 100000;
        internal const int MimicMembrane = 100070;
        internal const int CompressedAirSac = 100071;
        internal const int DischargeRing = 100072;
        internal const int SteelBeakBlade = 100073, MirosShears = 100074, GreaterMirosShears = 100075;
        internal const int KingVultureTusk = 100076, KingTuskHook = 100077;
        internal const int CentiwingMembrane = 100078, CentiwingWings = 100079;
        internal const int KelpWhip = 100080, Blowgun = 100081;
        internal const int LizardSkullShield = 100090, VultureFeatherCape = 100091;
        internal const int SuLizardBag = 100092, HiVultureBag = 100093, SpiderQueenBag = 100094, SiLizardBag = 100095;
        /// <summary>蛛丝腺，网弹同号（见 Projectiles.SpiderGland）。</summary>
        internal const int SpiderGland = 100096, RedLizardHeart = 100097;
        internal const int MirosWings = 100098, VsVultureBag = 100099;
        internal const int CentiwingPlates = 100100, SiCentiwingBag = 100101;
        /// <summary>钢鹫眼，持握弹幕同号（见 Projectiles.MirosEye）。</summary>
        internal const int MirosEye = 100102;
        /// <summary>断节杖与它的召唤增益同号；随从飞蜈蚣是龙形随从一族，头、两种身节、尾连号（见 Projectiles.CentiwingMinion）。</summary>
        internal const int CentiwingStaff = 100103, CentiwingMinion = 100104;
        /// <summary>蜈翼穿戴图：6 帧竖排（0 收起、1 展开、2~5 扇动），帧尺寸同泰拉通用翅膀。</summary>
        internal const string CentiwingWingsSheet = "base/items/sprites/centiwing_wings_worn.png";
        /// <summary>钢鹫翅膀穿戴图：8 帧竖排（0 收起、1 展开、2~7 一轮振翅：2~4 下压、5~7 上抬）。</summary>
        internal const string MirosWingsSheet = "base/items/sprites/miros_wings_worn.png";
        /// <summary>蜈甲护片穿戴图：按身体帧竖排，横排 3 列为剩 1~3 片。</summary>
        internal const string CentiwingPlatesSheet = "base/items/sprites/centiwing_plates_worn.png";
        internal const string LizardSkullShieldSheet = "base/items/sprites/lizard_skull_shield_worn.png";
        internal const string VultureFeatherCapeSheet = "base/items/sprites/vulture_feather_cape_worn.png";
        internal const int BlueRotHook = 100060, YellowRotHook = 100061;
        internal const int BlueDeadFungus = 100062, YellowDeadFungus = 100063;
        internal const int RotSprayer = 100064, RotSolution = 100065;
        internal const int Rock = 100000, Spear = 100001, ExplosiveSpear = 100002;
        internal const int DangleFruit = 100010, EggBugEgg = 100012, SlimeMold = 100013, JellyFish = 100014, KarmaFlower = 100015, Mushroom = 100016, WaterNut = 100017, SwollenWaterNut = 100018;
        internal const int DataPearl = 100040, PebblesPearl = 100041, ScavengerBomb = 100042, FlareBomb = 100043, PuffBall = 100044, FirecrackerPlant = 100045, Lantern = 100046,
            VultureMask = 100047, BubbleGrass = 100048, FlyLure = 100049, NeedleEgg = 100050, OverseerCarcass = 100051, SLOracleSwarmer = 100052, SSOracleSwarmer = 100053, NSHSwarmer = 100054,
            OverseerSeed = 100055;
        /// <summary>监视者胚体是带这个 ownerIterator 的监视者残骸（存档串里保留，丢出再捡回仍是胚体）。</summary>
        internal const int SeedOwner = 55;
        internal static readonly Color FpOverseerColor = new Color(38f / 85f, 46f / 51f, 0.76862746f);
        internal const int WellFedFrames = 7200;

        internal static readonly Dictionary<string, int> Keys = new Dictionary<string, int>
        {
            ["MimicMembrane"] = MimicMembrane,
            ["CompressedAirSac"] = CompressedAirSac,
            ["DischargeRing"] = DischargeRing,
            ["SteelBeakBlade"] = SteelBeakBlade, ["MirosShears"] = MirosShears, ["GreaterMirosShears"] = GreaterMirosShears,
            ["KingVultureTusk"] = KingVultureTusk, ["KingTuskHook"] = KingTuskHook,
            ["CentiwingMembrane"] = CentiwingMembrane, ["CentiwingWings"] = CentiwingWings,
            ["KelpWhip"] = KelpWhip, ["Blowgun"] = Blowgun,
            ["LizardSkullShield"] = LizardSkullShield, ["VultureFeatherCape"] = VultureFeatherCape,
            ["SuLizardBag"] = SuLizardBag, ["HiVultureBag"] = HiVultureBag, ["SpiderQueenBag"] = SpiderQueenBag, ["SiLizardBag"] = SiLizardBag,
            ["SpiderGland"] = SpiderGland, ["RedLizardHeart"] = RedLizardHeart,
            ["MirosWings"] = MirosWings, ["VsVultureBag"] = VsVultureBag,
            ["CentiwingPlates"] = CentiwingPlates, ["SiCentiwingBag"] = SiCentiwingBag, ["MirosEye"] = MirosEye, ["CentiwingStaff"] = CentiwingStaff,
            ["BlueRotHook"] = BlueRotHook, ["YellowRotHook"] = YellowRotHook,
            ["BlueDeadFungus"] = BlueDeadFungus, ["YellowDeadFungus"] = YellowDeadFungus,
            ["RotSprayer"] = RotSprayer, ["RotSolution"] = RotSolution,
            ["Rock"] = Rock, ["Spear"] = Spear, ["ExplosiveSpear"] = ExplosiveSpear, ["DangleFruit"] = DangleFruit, ["EggBugEgg"] = EggBugEgg,
            ["SlimeMold"] = SlimeMold, ["JellyFish"] = JellyFish, ["KarmaFlower"] = KarmaFlower, ["Mushroom"] = Mushroom, ["WaterNut"] = WaterNut,
            ["SwollenWaterNut"] = SwollenWaterNut, ["DataPearl"] = DataPearl, ["PebblesPearl"] = PebblesPearl, ["ScavengerBomb"] = ScavengerBomb, ["FlareBomb"] = FlareBomb,
            ["PuffBall"] = PuffBall, ["FirecrackerPlant"] = FirecrackerPlant, ["Lantern"] = Lantern, ["VultureMask"] = VultureMask, ["BubbleGrass"] = BubbleGrass, ["FlyLure"] = FlyLure,
            ["NeedleEgg"] = NeedleEgg, ["OverseerCarcass"] = OverseerCarcass, ["SLOracleSwarmer"] = SLOracleSwarmer, ["SSOracleSwarmer"] = SSOracleSwarmer, ["NSHSwarmer"] = NSHSwarmer,
            ["OverseerSeed"] = OverseerSeed,
        };

        private static readonly Color Stone = new Color(0.55f, 0.55f, 0.6f), Shaft = new Color(0.82f, 0.8f, 0.76f), Dark = new Color(0.16f, 0.16f, 0.22f);

        internal static readonly Dictionary<int, RwItem> All = new Dictionary<int, RwItem>();

        static RwItems()
        {
            var obj = AbstractPhysicalObject.AbstractObjectType.Rock;
            Add(new RwItem { Type = Rock, Object = obj, Throw = ThrowAi.Spin, Layers = new[] { ("Pebble5", Stone) } });
            Add(new RwItem { Type = Spear, Object = AbstractPhysicalObject.AbstractObjectType.Spear, Throw = ThrowAi.Javelin, Layers = new[] { ("SmallSpear", Shaft) } });
            Add(new RwItem { Type = ExplosiveSpear, Object = AbstractPhysicalObject.AbstractObjectType.Spear, Throw = ThrowAi.Javelin, Explosive = true,
                Layers = new[] { ("SmallSpear", Shaft), ("SpearRag", new Color(0.9f, 0.15f, 0.1f)) } });
            Add(new RwItem { Type = DangleFruit, Object = AbstractPhysicalObject.AbstractObjectType.DangleFruit, FoodPoints = 1,
                Layers = new[] { ("DangleFruit0A", Dark), ("DangleFruit0B", new Color(0.25f, 0.4f, 1f)) } });
            Add(new RwItem { Type = EggBugEgg, Object = AbstractPhysicalObject.AbstractObjectType.EggBugEgg, FoodPoints = 1,
                Layers = new[] { ("DangleFruit0A", Dark), ("EggBugEggColor", new Color(0.3f, 0.9f, 0.7f)) } });
            Add(new RwItem { Type = SlimeMold, Object = AbstractPhysicalObject.AbstractObjectType.SlimeMold, FoodPoints = 1,
                Layers = new[] { ("DangleFruit0A", new Color(1f, 0.55f, 0.15f)) } });
            Add(new RwItem { Type = JellyFish, Object = AbstractPhysicalObject.AbstractObjectType.JellyFish, FoodPoints = 1,
                Layers = new[] { ("JellyFish0A", new Color(0.7f, 0.8f, 1f)), ("JellyFish0B", new Color(0.4f, 0.6f, 1f)) } });
            Add(new RwItem { Type = KarmaFlower, Object = AbstractPhysicalObject.AbstractObjectType.KarmaFlower, Effect = EatEffect.Karma,
                Layers = new[] { ("KarmaPetal", new Color(1f, 0.85f, 0.3f)) } });
            Add(new RwItem { Type = Mushroom, Object = AbstractPhysicalObject.AbstractObjectType.Mushroom, Effect = EatEffect.Mushroom,
                Layers = new[] { ("MushroomA", new Color(1f, 0.95f, 0.85f)) } });
            Add(new RwItem { Type = WaterNut, Object = AbstractPhysicalObject.AbstractObjectType.WaterNut, Throw = ThrowAi.Spin,
                Layers = new[] { ("JetFishEyeA", new Color(0.2f, 0.3f, 0.75f)) } });
            Add(new RwItem { Type = SwollenWaterNut, Object = AbstractPhysicalObject.AbstractObjectType.WaterNut, FoodPoints = 1,
                Layers = new[] { ("JetFishEyeA", new Color(0.45f, 0.65f, 1f)), ("tinyStar", Color.white) } });
            Other(ScavengerBomb, AbstractPhysicalObject.AbstractObjectType.ScavengerBomb, ThrowAi.Spin, false);
            Other(FlareBomb, AbstractPhysicalObject.AbstractObjectType.FlareBomb, ThrowAi.Spin, false);
            Other(PuffBall, AbstractPhysicalObject.AbstractObjectType.PuffBall, ThrowAi.Spin, false);
            Other(FirecrackerPlant, AbstractPhysicalObject.AbstractObjectType.FirecrackerPlant, ThrowAi.Spin, false);
            Other(DataPearl, AbstractPhysicalObject.AbstractObjectType.DataPearl, ThrowAi.None, true);
            Other(PebblesPearl, AbstractPhysicalObject.AbstractObjectType.PebblesPearl, ThrowAi.None, true);
            Other(Lantern, AbstractPhysicalObject.AbstractObjectType.Lantern, ThrowAi.None, false);
            Other(VultureMask, AbstractPhysicalObject.AbstractObjectType.VultureMask, ThrowAi.None, true);
            Other(BubbleGrass, AbstractPhysicalObject.AbstractObjectType.BubbleGrass, ThrowAi.None, true);
            Other(FlyLure, AbstractPhysicalObject.AbstractObjectType.FlyLure, ThrowAi.None, false);
            Other(NeedleEgg, AbstractPhysicalObject.AbstractObjectType.NeedleEgg, ThrowAi.None, false);
            Other(OverseerCarcass, AbstractPhysicalObject.AbstractObjectType.OverseerCarcass, ThrowAi.None, true);
            Other(NSHSwarmer, AbstractPhysicalObject.AbstractObjectType.NSHSwarmer, ThrowAi.None, true);
            // 监视者胚体不能扔，在部署点使用（见 FpOverseers）
            Add(new RwItem { Type = OverseerSeed, Object = AbstractPhysicalObject.AbstractObjectType.OverseerCarcass, Stateful = true,
                Layers = new[] { ("Kill_Overseer", FpOverseerColor) } });
            All[Lantern].HeldEffect = true;
            Add(new RwItem { Type = SLOracleSwarmer, Object = AbstractPhysicalObject.AbstractObjectType.SLOracleSwarmer, FoodPoints = 1, Stateful = true });
            Add(new RwItem { Type = SSOracleSwarmer, Object = AbstractPhysicalObject.AbstractObjectType.SSOracleSwarmer, FoodPoints = 1, Stateful = true });
        }

        private static void Other(int type, AbstractPhysicalObject.AbstractObjectType obj, ThrowAi use, bool stateful) =>
            Add(new RwItem { Type = type, Object = obj, Throw = use, Stateful = stateful });

        private static void Add(RwItem r) => All[r.Type] = r;

        internal static RwItem Get(int type) => All.TryGetValue(type, out RwItem r) ? r : null;

        internal static int Damage(int type) => Get(type)?.Throw == ThrowAi.Toss ? 0 : type == Spear || type == ExplosiveSpear ? 14 : 6;

        /// <summary>
        /// 爆炸物的满额泰拉伤害（按爆炸源物件，照泰拉炸弹类按物品本身定），按雨世界伤害值 0~1 缩放；玩家扔出的再乘远程伤害，炸到自己同值。
        /// 生物扔出的按与拾荒者炸弹的比例放缩扔出者的 explosion 伤害（BlastRatio）。
        /// </summary>
        internal static int BlastDamage(PhysicalObject source) =>
            source is global::ExplosiveSpear ? 100 : source is MoreSlugcats.SingularityBomb ? 500 : source is MoreSlugcats.FireEgg ? 120 : 150;

        internal static float BlastRatio(PhysicalObject source) => BlastDamage(source) / (float)BlastDamage(null);

        internal static void Register(Action<ItemDef> add)
        {
            foreach (RwItem r in All.Values)
            {
                var d = new ItemDef { Type = r.Type, DisplayName = r.NameKey, Rw = r, Width = 20, Height = 20 };
                if (r.Throw != ThrowAi.None)
                {
                    bool rock = r.Throw != ThrowAi.Javelin;
                    d.MaxStack = r.Stateful ? 1 : rock ? 20 : 10;
                    d.Consumable = true;
                    d.UseStyle = 1;
                    d.UseAnimation = d.UseTime = rock ? 15 : 24;
                    d.ShootSpeed = !rock ? 11.5f : r.Type == Rock || r.Type == WaterNut ? 10f : 8.5f;
                    d.Damage = Damage(r.Type);
                    d.KnockBack = r.Throw == ThrowAi.Toss ? 0f : rock ? 2f : 4.75f;
                    d.NoMelee = d.NoUseGraphic = true;
                    d.Ranged = d.Damage > 0;
                }
                else if (r.FoodPoints > 0 || r.Effect != EatEffect.None || r.Type == OverseerSeed)
                {
                    d.MaxStack = r.Stateful ? 1 : 30;
                    d.Consumable = true;
                    d.UseStyle = 2;
                    d.UseAnimation = d.UseTime = 17;
                    d.UseTurn = true;
                }
                else d.MaxStack = r.Stateful ? 1 : 20;
                if (r.Type == VultureMask)
                {
                    d.HeadSlot = VultureMask;
                    d.Defense = 2;
                    d.Value = 20000;
                }
                add(d);
            }
            CritterItems.Register(add);
            foreach (int type in new[] { MirosShears, GreaterMirosShears })
            {
                bool greater = type == GreaterMirosShears;
                var r = new RwItem { Type = type, IconAsset = "base/items/sprites/" + (greater ? "greater_miros_shears" : "miros_shears") + ".png" };
                All[type] = r;
                add(new ItemDef { Type = type, NameKey = r.NameKey, DisplayName = r.NameKey, Rw = r,
                    MaxStack = 1, Width = 40, Height = 40, Melee = true, Damage = greater ? 68 : 40,
                    KnockBack = 5f, UseStyle = 5, UseTime = greater ? 21 : 24, UseAnimation = greater ? 21 : 24,
                    AutoReuse = true, NoMelee = true, NoUseGraphic = true, Shoot = type, ShootSpeed = 1f,
                    PrefixSet = "Spears", Rare = greater ? 4 : 3, Value = greater ? 80000 : 30000 });
            }
            var blade = new RwItem { Type = SteelBeakBlade, IconAsset = "base/items/sprites/steel_beak_blade.png" };
            All[blade.Type] = blade;
            add(new ItemDef { Type = blade.Type, NameKey = blade.NameKey, DisplayName = blade.NameKey, Rw = blade,
                MaxStack = 99, Width = 28, Height = 28, Material = true, Rare = 2, Value = 1500 });
            foreach (var entry in new[] { (MimicMembrane, "mimic_membrane", 32, 24),
                (CompressedAirSac, "compressed_air_sac", 28, 28), (DischargeRing, "discharge_ring", 28, 28) })
            {
                int type = entry.Item1;
                var accessory = new RwItem { Type = type, IconAsset = "base/items/sprites/" + entry.Item2 + ".png" };
                All[type] = accessory;
                add(new ItemDef { Type = type, NameKey = accessory.NameKey, DisplayName = accessory.NameKey,
                    Rw = accessory, Accessory = true, PrefixSet = "Accessories", MaxStack = 1,
                    Width = entry.Item3, Height = entry.Item4,
                    Damage = 0, Rare = 2, Value = 20000 });
            }
            foreach (int type in new[] { BlueRotHook, YellowRotHook })
            {
                var r = new RwItem { Type = type, IconAsset = "base/items/sprites/" + (type == BlueRotHook ? "hook_blueleg" : "hook_yellowleg") + ".png" };
                All[type] = r;
                add(new ItemDef { Type = type, NameKey = r.NameKey, DisplayName = r.NameKey, Rw = r,
                    MaxStack = 1, Damage = 0, Width = 30, Height = 30, UseStyle = 1, UseTime = 20,
                    UseAnimation = 20, Shoot = type, ShootSpeed = 13f, NoMelee = true, NoUseGraphic = true,
                    Rare = type == BlueRotHook ? 3 : 2, Value = 20000 });
            }
            var tusk = new RwItem { Type = KingVultureTusk, Layers = new[] { ("Kill_KingVulture", new Color(0.85f, 0.83f, 0.78f)) } };
            All[tusk.Type] = tusk;
            add(new ItemDef { Type = tusk.Type, NameKey = tusk.NameKey, DisplayName = tusk.NameKey, Rw = tusk,
                MaxStack = 99, Width = 28, Height = 28, Material = true, Rare = 3, Value = 3000 });
            var tuskHook = new RwItem { Type = KingTuskHook, Layers = new[] { ("Symbol_Spear", new Color(0.85f, 0.83f, 0.78f)) } };
            All[tuskHook.Type] = tuskHook;
            add(new ItemDef { Type = tuskHook.Type, NameKey = tuskHook.NameKey, DisplayName = tuskHook.NameKey, Rw = tuskHook,
                MaxStack = 1, Damage = 0, Width = 30, Height = 30, UseStyle = 1, UseTime = 20,
                UseAnimation = 20, Shoot = KingTuskHook, ShootSpeed = 1f, NoMelee = true, NoUseGraphic = true,
                Rare = 3, Value = 30000 });
            var membrane = new RwItem { Type = CentiwingMembrane, Layers = new[] { ("Kill_Centiwing", new Color(0.55f, 0.75f, 0.35f)) } };
            All[membrane.Type] = membrane;
            add(new ItemDef { Type = membrane.Type, NameKey = membrane.NameKey, DisplayName = membrane.NameKey, Rw = membrane,
                MaxStack = 99, Width = 28, Height = 28, Material = true, Rare = 4, Value = 2000 });
            var wings = new RwItem { Type = CentiwingWings, IconAsset = "base/items/sprites/centiwing_wings.png" };
            All[wings.Type] = wings;
            add(new ItemDef { Type = wings.Type, NameKey = wings.NameKey, DisplayName = wings.NameKey, Rw = wings,
                Accessory = true, PrefixSet = "Accessories", WingSlot = CentiwingWings, MaxStack = 1, Width = 32, Height = 28,
                Damage = 0, Rare = 5, Value = 400000 });
            var miros = new RwItem { Type = MirosWings, IconAsset = "base/items/sprites/miros_wings.png" };
            All[miros.Type] = miros;
            add(new ItemDef { Type = miros.Type, NameKey = miros.NameKey, DisplayName = miros.NameKey, Rw = miros,
                Accessory = true, PrefixSet = "Accessories", WingSlot = MirosWings, MaxStack = 1, Width = 32, Height = 28,
                Damage = 0, Rare = 8, Value = 400000 });
            var plates = new RwItem { Type = CentiwingPlates, IconAsset = "base/items/sprites/centiwing_plates.png" };
            All[plates.Type] = plates;
            add(new ItemDef { Type = plates.Type, NameKey = plates.NameKey, DisplayName = plates.NameKey, Rw = plates,
                Accessory = true, PrefixSet = "Accessories", MaxStack = 1, Width = 26, Height = 24,
                Damage = 0, Rare = 8, Value = 400000 });
            // 红带鞭：鞭子弹幕同号（见 ProjDef）
            var kelp = new RwItem { Type = KelpWhip, IconAsset = "base/items/sprites/kelp_whip.png" };
            All[KelpWhip] = kelp;
            ItemDef whip = ItemDef.Get(4672)?.Clone() ?? new ItemDef();
            whip.Type = KelpWhip;
            whip.NameKey = whip.DisplayName = kelp.NameKey;
            whip.Rw = kelp;
            whip.Width = whip.Height = 32;
            whip.Damage = 22;
            whip.Shoot = KelpWhip;
            whip.Rare = 3;
            whip.Value = 50000;
            add(whip);
            var blowgun = new RwItem { Type = Blowgun, Layers = new[] { ("Symbol_Spear", new Color(0.75f, 0.55f, 0.5f)) } };
            All[Blowgun] = blowgun;
            ItemDef tube = ItemDef.Get(986)?.Clone() ?? new ItemDef();
            tube.Type = Blowgun;
            tube.NameKey = tube.DisplayName = blowgun.NameKey;
            tube.Rw = blowgun;
            tube.UseAmmo = 0;
            tube.Damage = 26;
            tube.UseTime = tube.UseAnimation = 10;
            tube.Shoot = Blowgun;
            tube.ShootSpeed = 9f;
            tube.Rare = 3;
            add(tube);
            var eye = new RwItem { Type = MirosEye, Layers = new[] { ("Kill_MirosBird", new Color(1f, 0.25f, 0.2f)) } };
            All[MirosEye] = eye;
            ItemDef rifle = ItemDef.Get(1254)?.Clone() ?? new ItemDef();
            rifle.Type = MirosEye;
            rifle.NameKey = rifle.DisplayName = eye.NameKey;
            rifle.Rw = eye;
            rifle.UseAmmo = 0;
            rifle.UseSound = null;
            rifle.Channel = true;
            rifle.AutoReuse = false;
            rifle.Damage = 160;
            rifle.UseTime = rifle.UseAnimation = 60;
            rifle.Shoot = MirosEye;
            rifle.ShootSpeed = 1f;
            add(rifle);
            var staff = new RwItem { Type = CentiwingStaff, Layers = new[] { ("Kill_Centiwing", new Color(0.55f, 0.8f, 0.4f)) } };
            All[CentiwingStaff] = staff;
            ItemDef summon = ItemDef.Get(3531)?.Clone() ?? new ItemDef();
            summon.Type = CentiwingStaff;
            summon.NameKey = summon.DisplayName = staff.NameKey;
            summon.Rw = staff;
            summon.Damage = 30;
            summon.Shoot = CentiwingMinion;
            summon.BuffType = CentiwingStaff;
            summon.Rare = 8;
            summon.Value = 400000;
            add(summon);
            foreach ((int type, int vanilla, bool reskin, string sprite) in new[]
            {
                (LizardSkullShield, 3097, true, "lizard_skull_shield"),
                (VultureFeatherCape, 3223, false, "vulture_feather_cape"),
                (SpiderGland, 3245, false, "spider_gland"),
                (RedLizardHeart, 3335, true, "red_lizard_heart"),
                (SuLizardBag, 3319, true, "su_lizard_bag"),
                (HiVultureBag, 3320, true, "hi_vulture_bag"),
                (SpiderQueenBag, 3323, true, "spider_queen_bag"),
                (SiLizardBag, 3324, true, "si_lizard_bag"),
                (VsVultureBag, 3326, true, "vs_vulture_bag"),
                (SiCentiwingBag, 3325, true, "si_centiwing_bag"),
            })
            {
                var r = new RwItem { Type = type, IconAsset = "base/items/sprites/" + sprite + ".png" };
                All[type] = r;
                ItemDef d = ItemDef.Get(vanilla)?.Clone() ?? new ItemDef();
                d.Type = type;
                d.NameKey = d.DisplayName = r.NameKey;
                d.Rw = r;
                if (reskin) d.Reskin = vanilla;
                if (type == LizardSkullShield) d.ShieldSlot = LizardSkullShield;
                if (type == VultureFeatherCape)
                {
                    d.BackSlot = VultureFeatherCape;
                    d.Width = 26;
                    d.Height = 30;
                }
                if (type == SpiderGland) d.HandOnSlot = d.HandOffSlot = -1;
                add(d);
            }
            var sprayer = new RwItem { Type = RotSprayer, IconAsset = "base/items/sprites/rot_sprayer.png" };
            All[RotSprayer] = sprayer;
            ItemDef gun = ItemDef.Get(779)?.Clone() ?? new ItemDef();
            gun.Type = RotSprayer;
            gun.NameKey = gun.DisplayName = sprayer.NameKey;
            gun.Rw = sprayer;
            gun.MaxStack = 1;
            gun.UseAmmo = RotSolution;
            // 一次使用只耗第一发的弹药（见 Ammo.Consumes），使用时长定每秒耗瓶数
            gun.UseAnimation = Mathf.RoundToInt(60f / WorldSys.RotGrowth.Tuning("bottlesPerSecond"));
            gun.Value = 0;
            add(gun);
            var solution = new RwItem { Type = RotSolution, IconAsset = "base/items/sprites/rot_solution.png" };
            All[RotSolution] = solution;
            add(new ItemDef { Type = RotSolution, NameKey = solution.NameKey, DisplayName = solution.NameKey, Rw = solution,
                Width = 10, Height = 12, Ammo = RotSolution, Consumable = true, Rare = 3 });
            foreach (int type in new[] { BlueDeadFungus, YellowDeadFungus })
            {
                var r = new RwItem { Type = type, IconAsset = "base/items/sprites/" + (type == BlueDeadFungus ? "blue_dead_fungus" : "yellow_dead_fungus") + ".png" };
                All[type] = r;
                add(new ItemDef { Type = type, NameKey = r.NameKey, DisplayName = r.NameKey, Rw = r,
                    MaxStack = 99, Width = 14, Height = 14, Material = true, Rare = type == BlueDeadFungus ? 1 : 0, Value = 1000 });
            }
        }

        internal static RwItem For(PhysicalObject o)
        {
            if (o is Creature c) return CritterItems.For(c);
            if (o is SporePlant) return null;
            AbstractPhysicalObject.AbstractObjectType t = o.abstractPhysicalObject.type;
            if (o is global::ExplosiveSpear) return All[ExplosiveSpear];
            if (o is global::Spear s) return s.abstractSpear.electric || s.abstractSpear.needle || s.bugSpear ? null : All[Spear];
            if (o is global::SwollenWaterNut) return All[SwollenWaterNut];
            if (o is global::WaterNut) return All[WaterNut];
            if (o.abstractPhysicalObject is global::OverseerCarcass.AbstractOverseerCarcass oc) return All[oc.ownerIterator == SeedOwner ? OverseerSeed : OverseerCarcass];
            foreach (RwItem r in All.Values)
                if (r.Object != null && r.Object == t && r.Type != ExplosiveSpear && r.Type != Spear) return r;
            return null;
        }

        /// <summary>带状态实物的背包数据："图标参数|存档串"。</summary>
        internal static string DataOf(RwItem r, PhysicalObject o)
        {
            if (o is Creature c) return c.dead && r.Type != CritterItems.EmptyHazer ? CritterItems.Dead : null;
            if (!r.Stateful) return null;
            IconSymbol.IconSymbolData? icon = ItemSymbol.SymbolDataFromItem(o.abstractPhysicalObject);
            return (icon?.intData ?? 0) + "|" + o.abstractPhysicalObject.ToString();
        }

        internal static int IconData(string data)
        {
            int bar = data?.IndexOf('|') ?? -1;
            return bar > 0 && int.TryParse(data.Substring(0, bar), out int v) ? v : 0;
        }

        internal static bool IsWorldObject(int type) => Get(type) is RwItem r && (r.Object != null || CritterItems.CreatureOf(type) != null);

        /// <summary>移出世界（小动物连同抽象生物）；不经 ReleaseGrasp，免得记成玩家放在地上的东西。</summary>
        internal static void Delete(PhysicalObject o)
        {
            o.AllGraspsLetGoOfThisObject(true);
            o.Destroy();
            if (o is Creature c) c.abstractCreature.Destroy();
        }

        internal static PhysicalObject SpawnObject(Room room, RwItem r, Vector2 pos, string data = null)
        {
            if (CritterItems.CreatureOf(r.Type) != null) return CritterItems.Spawn(room, r.Type, pos, data == CritterItems.Dead);
            WorldCoordinate wc = room.GetWorldCoordinate(pos);
            int bar = data?.IndexOf('|') ?? -1;
            AbstractPhysicalObject restored = bar >= 0 ? SaveState.AbstractPhysicalObjectFromString(room.world, data.Substring(bar + 1)) : null;
            if (restored != null)
            {
                restored.pos = wc;
                room.abstractRoom.AddEntity(restored);
                restored.RealizeInRoom();
                foreach (BodyChunk ch in restored.realizedObject.bodyChunks) ch.HardSetPosition(pos);
                return restored.realizedObject;
            }
            // 有专门抽象类的照原版读档（SaveState.AbstractPhysicalObjectFromString）的构造，否则实体化后取不到自己的字段
            var t = r.Object;
            EntityID id = room.game.GetNewID();
            AbstractPhysicalObject a = t == AbstractPhysicalObject.AbstractObjectType.Spear ? new AbstractSpear(room.world, null, wc, id, r.Explosive)
                : t == AbstractPhysicalObject.AbstractObjectType.WaterNut ? new global::WaterNut.AbstractWaterNut(room.world, null, wc, id, -1, -1, null, r.Type == SwollenWaterNut)
                : t == AbstractPhysicalObject.AbstractObjectType.OverseerCarcass
                    ? new global::OverseerCarcass.AbstractOverseerCarcass(room.world, null, wc, id, FpOverseerColor, r.Type == OverseerSeed ? SeedOwner : 0)
                : t == AbstractPhysicalObject.AbstractObjectType.DangleFruit ? new global::DangleFruit.AbstractDangleFruit(room.world, null, wc, id, -1, -1, false, null)
                : t == AbstractPhysicalObject.AbstractObjectType.EggBugEgg
                    ? new global::EggBugEgg.AbstractBugEgg(room.world, null, wc, id, Mathf.Lerp(-0.15f, 0.1f, RWCustom.Custom.ClampedRandomVariation(0.5f, 0.5f, 2f)))
                : t == AbstractPhysicalObject.AbstractObjectType.BubbleGrass ? new global::BubbleGrass.AbstractBubbleGrass(room.world, null, wc, id, 1f, -1, -1, null)
                : t == AbstractPhysicalObject.AbstractObjectType.PebblesPearl ? new global::PebblesPearl.AbstractPebblesPearl(room.world, null, wc, id, -1, -1, null, 0, 0)
                : t == AbstractPhysicalObject.AbstractObjectType.DataPearl
                    ? new global::DataPearl.AbstractDataPearl(room.world, t, null, wc, id, -1, -1, null, global::DataPearl.AbstractDataPearl.DataPearlType.Misc)
                : t == AbstractPhysicalObject.AbstractObjectType.VultureMask ? new global::VultureMask.AbstractVultureMask(room.world, null, wc, id, id.RandomSeed, false)
                : AbstractConsumable.IsTypeConsumable(t) ? new AbstractConsumable(room.world, t, null, wc, id, -1, -1, null)
                : new AbstractPhysicalObject(room.world, t, null, wc, id);
            room.abstractRoom.AddEntity(a);
            a.RealizeInRoom();
            foreach (BodyChunk ch in a.realizedObject.bodyChunks) ch.HardSetPosition(pos);
            return a.realizedObject;
        }


        internal const string AssetPrefix = "rw:";

        /// <summary>"rw:类型"，带状态的加 ":图标参数"（如珍珠颜色）。</summary>
        internal static string Asset(int type, string data) => data == null ? AssetPrefix + type : AssetPrefix + type + ":" + IconData(data);

        internal static (string element, Color tint)[] LayersOf(RwItem r, int intData) =>
            r.Layers ?? new[] { (ItemSymbol.SpriteNameForItem(r.Object, intData), ItemSymbol.ColorForItem(r.Object, intData)) };

        internal static Texture2D Icon(string asset)
        {
            string[] parts = asset.Substring(AssetPrefix.Length).Split(':');
            if (!int.TryParse(parts[0], out int type) || !(Get(type) is RwItem r)) return null;
            if (r.IconAsset != null)
            {
                Texture2D source = Core.Textures.Load(r.IconAsset);
                if (source == null) return null;
                ItemDef def = ItemDef.Get(type);
                if ((source.width == def.Width && source.height == def.Height) || BossBags.IsBag(type)) return source;
                Color[] pixels = source.GetPixels();
                RectInt bounds = Core.Textures.VisibleBounds(source);
                int left = bounds.xMin, right = bounds.xMax - 1, bottom = bounds.yMin, top = bounds.yMax - 1;
                int width = def.Width, height = def.Height;
                var colors = new Color[width * height];
                for (int y = 1; y < height - 1; y++)
                    for (int x = 1; x < width - 1; x++)
                    {
                        int sx = left + Mathf.Min(right - left, (int)((x - 0.5f) * (right - left + 1) / (width - 2)));
                        int sy = bottom + Mathf.Min(top - bottom, (int)((y - 0.5f) * (top - bottom + 1) / (height - 2)));
                        colors[y * width + x] = pixels[sy * source.width + sx];
                    }
                return PointTex(colors, width, height);
            }
            int intData = parts.Length > 1 && int.TryParse(parts[1], out int v) ? v : 0;
            var layers = new List<(Color[] px, int w, int h, Color tint)>();
            int w = 1, h = 1;
            foreach ((string el, Color tint) in LayersOf(r, intData))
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
                        Color c = new Color(s.r * l.tint.r, s.g * l.tint.g, s.b * l.tint.b, s.a);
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

        private static Texture2D PointTex(Color[] px, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        // atlas 贴图通常不可读，先 Blit 到临时 RenderTexture 再读回
        private static Color[] ReadElement(string name, out int w, out int h)
        {
            w = h = 0;
            if (!Futile.atlasManager.DoesContainElementWithName(name)) return null;
            FAtlasElement e = Futile.atlasManager.GetElementWithName(name);
            Texture src = e.atlas?.texture;
            if (src == null) return null;
            w = Mathf.Max(1, Mathf.RoundToInt(e.uvRect.width * src.width));
            h = Mathf.Max(1, Mathf.RoundToInt(e.uvRect.height * src.height));
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            RenderTexture prev = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt, new Vector2(e.uvRect.width, e.uvRect.height), new Vector2(e.uvRect.x, e.uvRect.y));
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
