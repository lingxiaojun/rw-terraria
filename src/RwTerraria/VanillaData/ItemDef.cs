using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;

namespace RwTerraria.VanillaDataSys
{
    internal sealed class Placement
    {
        internal int W = 1, H = 1, OriginX, OriginY, CoordWidth = 16, CoordPadding = 2, DrawYOffset, FrameX, FrameY;
        internal int[] CoordHeights = { 16 };
        internal int[] Bottom, Top, Left, Right;
        internal bool Wall;
        /// <summary>0 不限，1 只在朝左时，2 只在朝右时。</summary>
        internal int Dir;
        internal Placement[] Variants;

        internal static bool Has(int[] anchor) => anchor != null && anchor[0] != 0 && anchor[1] > 0;
    }

    internal sealed class TileProps
    {
        internal string NameKey;
        internal bool Solid, SolidTop, Table, FrameImportant;
        internal int[] CountsAs;

        internal static readonly Dictionary<int, TileProps> All = new Dictionary<int, TileProps>();
        internal static readonly HashSet<int> WaterTiles = new HashSet<int> { 172, 207 };
        internal static readonly HashSet<int> RopeTiles = new HashSet<int> { 213, 214, 365, 366 };

        internal static TileProps Get(int tile)
        {
            ItemDef.EnsureLoaded();
            return All.TryGetValue(tile, out TileProps p) ? p : null;
        }
    }

    // 字段与泰拉 Item 同名同义（泰拉单位）；导不出原版数据时用内置后备值。
    internal sealed class ItemDef
    {
        internal int Type;
        internal string NameKey;
        internal int MaxStack = 9999;
        internal int Damage = -1;
        internal float KnockBack;
        internal int UseStyle, UseAnimation, UseTime, HoldStyle;
        internal bool AutoReuse, UseTurn, Consumable, Channel;
        internal float Scale = 1f;
        internal int Pick, Axe, Hammer, TileBoost;
        internal int Shoot, CreateTile = -1, CreateWall = -1, PlaceStyle;
        internal float ShootSpeed;
        internal bool NoMelee, NoUseGraphic, Accessory;
        internal int UseAmmo, Ammo;
        internal bool NotAmmo;
        internal int Width, Height;
        internal int Rare;
        internal int Value, Defense, Crit, Mana, HealLife, HealMana, LifeRegen, ReuseDelay, BuffType, BuffTime, ArmorPenetration, BonusTagDamage;
        internal bool Material, Melee, Ranged, Magic, Summon, Vanity, Potion, Staff;
        internal int HeadSlot = -1, BodySlot = -1, LegSlot = -1;
        internal int FishingPole, Bait, TileWand = -1;
        internal int GlowMask = -1, StringColor;
        internal bool QuestItem, Expert, ExpertOnly;
        /// <summary>专家物品为 -12（彩虹色）。</summary>
        internal int ShownRare => Expert ? -12 : Rare;
        internal int WingSlot = -1;
        internal int MountType = -1;
        internal int BalloonSlot = -1, ShoeSlot = -1, BackSlot = -1, FrontSlot = -1, HandOnSlot = -1, HandOffSlot = -1, ShieldSlot = -1, NeckSlot = -1, FaceSlot = -1, WaistSlot = -1;
        internal string PrefixSet;
        internal byte Prefix;
        internal ItemDef Unprefixed;
        internal Placement Place;
        internal string DisplayName;
        internal RwItem Rw;
        /// <summary>换皮的原版物品号，装备与使用效果照它算；0 为不是换皮。</summary>
        internal int Reskin;
        internal int EquipType => Reskin > 0 ? Reskin : Type;
        internal Audio.TerraSoundStyle UseSound;
        internal float UseSoundPitch;
        internal bool SkipsInitialUseSound;

        internal ItemDef Clone() => (ItemDef)MemberwiseClone();

        internal string Texture => IdStrings.Of(Rw != null ? RwItems.AssetPrefix : "Images/Item_", Type);
        internal bool IsTool => Pick > 0 || Axe > 0 || Hammer > 0;

        private static readonly Dictionary<int, ItemDef> All = new Dictionary<int, ItemDef>();
        private static bool _loaded;

        internal static ItemDef Get(int type)
        {
            EnsureLoaded();
            return All.TryGetValue(type, out ItemDef d) ? d : null;
        }

        private static Dictionary<int, int> _tileItems;

        internal static int ItemForTile(int tile)
        {
            if (_tileItems == null)
            {
                _tileItems = new Dictionary<int, int>();
                foreach (ItemDef d in Each())
                    if (d.CreateTile >= 0 && d.PlaceStyle == 0 && !_tileItems.ContainsKey(d.CreateTile)) _tileItems[d.CreateTile] = d.Type;
            }
            return _tileItems.TryGetValue(tile, out int t) ? t : -1;
        }

        internal static IEnumerable<ItemDef> Each()
        {
            EnsureLoaded();
            return All.Values;
        }

        internal static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            bool vanilla = LoadVanilla();
            if (!vanilla) AddFallback();
            RwItems.Register(Add);
            BuildingItems.Register(Add);
            Log.Info($"ItemDef: {All.Count} items, {TileProps.All.Count} tiles, vanilla {vanilla}");
        }

        private static bool LoadVanilla()
        {
            ItemNames.EnsureBuilt();
            List<object> items = VanillaData.Take("items");
            if (items == null) return false;
            foreach (object o in items)
            {
                var r = (Dictionary<string, object>)o;
                var d = new ItemDef
                {
                    Type = VanillaData.Int(r, "id"),
                    NameKey = VanillaData.Str(r, "name"),
                    Width = VanillaData.Int(r, "width"),
                    Height = VanillaData.Int(r, "height"),
                    MaxStack = VanillaData.Int(r, "maxStack", 9999),
                    Damage = VanillaData.Int(r, "damage", 0),
                    KnockBack = VanillaData.Float(r, "knockBack"),
                    UseStyle = VanillaData.Int(r, "useStyle"),
                    UseAnimation = VanillaData.Int(r, "useAnimation"),
                    UseTime = VanillaData.Int(r, "useTime"),
                    HoldStyle = VanillaData.Int(r, "holdStyle"),
                    AutoReuse = VanillaData.Bool(r, "autoReuse"),
                    UseTurn = VanillaData.Bool(r, "useTurn"),
                    Consumable = VanillaData.Bool(r, "consumable"),
                    Channel = VanillaData.Bool(r, "channel"),
                    Scale = VanillaData.Float(r, "scale", 1f),
                    Pick = VanillaData.Int(r, "pick"),
                    Axe = VanillaData.Int(r, "axe"),
                    Hammer = VanillaData.Int(r, "hammer"),
                    TileBoost = VanillaData.Int(r, "tileBoost"),
                    Shoot = VanillaData.Int(r, "shoot"),
                    ShootSpeed = VanillaData.Float(r, "shootSpeed"),
                    CreateTile = VanillaData.Int(r, "createTile", -1),
                    CreateWall = VanillaData.Int(r, "createWall", -1),
                    PlaceStyle = VanillaData.Int(r, "placeStyle"),
                    NoMelee = VanillaData.Bool(r, "noMelee"),
                    NoUseGraphic = VanillaData.Bool(r, "noUseGraphic"),
                    Accessory = VanillaData.Bool(r, "accessory"),
                    UseAmmo = VanillaData.Int(r, "useAmmo"),
                    Ammo = VanillaData.Int(r, "ammo"),
                    NotAmmo = VanillaData.Bool(r, "notAmmo"),
                    Rare = VanillaData.Int(r, "rare"),
                    Value = VanillaData.Int(r, "value"),
                    Material = VanillaData.Bool(r, "material"),
                    Staff = VanillaData.Bool(r, "staff"),
                    Defense = VanillaData.Int(r, "defense"),
                    Crit = VanillaData.Int(r, "crit"),
                    Mana = VanillaData.Int(r, "mana"),
                    HealLife = VanillaData.Int(r, "healLife"),
                    HealMana = VanillaData.Int(r, "healMana"),
                    LifeRegen = VanillaData.Int(r, "lifeRegen"),
                    ReuseDelay = VanillaData.Int(r, "reuseDelay"),
                    BuffType = VanillaData.Int(r, "buffType"),
                    BuffTime = VanillaData.Int(r, "buffTime"),
                    Potion = VanillaData.Bool(r, "potion"),
                    Melee = VanillaData.Bool(r, "melee"),
                    Ranged = VanillaData.Bool(r, "ranged"),
                    Magic = VanillaData.Bool(r, "magic"),
                    Summon = VanillaData.Bool(r, "summon"),
                    Vanity = VanillaData.Bool(r, "vanity"),
                    HeadSlot = VanillaData.Int(r, "headSlot", -1),
                    BodySlot = VanillaData.Int(r, "bodySlot", -1),
                    LegSlot = VanillaData.Int(r, "legSlot", -1),
                    FishingPole = VanillaData.Int(r, "fishingPole"),
                    Bait = VanillaData.Int(r, "bait"),
                    QuestItem = VanillaData.Bool(r, "questItem"),
                    TileWand = VanillaData.Int(r, "tileWand", -1),
                    Expert = VanillaData.Bool(r, "expert"),
                    ExpertOnly = VanillaData.Bool(r, "expertOnly"),
                    WingSlot = VanillaData.Int(r, "wingSlot", -1),
                    MountType = VanillaData.Int(r, "mountType", -1),
                    BalloonSlot = VanillaData.Int(r, "balloonSlot", -1),
                    ShoeSlot = VanillaData.Int(r, "shoeSlot", -1),
                    BackSlot = VanillaData.Int(r, "backSlot", -1),
                    FrontSlot = VanillaData.Int(r, "frontSlot", -1),
                    HandOnSlot = VanillaData.Int(r, "handOnSlot", -1),
                    HandOffSlot = VanillaData.Int(r, "handOffSlot", -1),
                    ShieldSlot = VanillaData.Int(r, "shieldSlot", -1),
                    NeckSlot = VanillaData.Int(r, "neckSlot", -1),
                    FaceSlot = VanillaData.Int(r, "faceSlot", -1),
                    WaistSlot = VanillaData.Int(r, "waistSlot", -1),
                    GlowMask = VanillaData.Int(r, "glowMask", -1),
                    StringColor = VanillaData.Int(r, "stringColor"),
                    UseSound = r.TryGetValue("useSound", out object snd) ? Audio.TerraSoundStyle.Parse(snd) : null,
                    UseSoundPitch = VanillaData.Float(r, "useSoundPitch"),
                    SkipsInitialUseSound = VanillaData.Bool(r, "skipsInitialUseSound"),
                };
                if (VanillaData.Bool(r, "prefixable"))
                {
                    d.MaxStack = 1;
                    d.PrefixSet = VanillaData.Str(r, "prefixes") ?? Prefixes.GuessSet(d);
                }
                if (r.TryGetValue("place", out object p) && p is Dictionary<string, object> pd) d.Place = ReadPlacement(pd);
                All[d.Type] = d;
            }
            var tiles = VanillaData.Dict("tiles");
            if (tiles != null)
                foreach (KeyValuePair<string, object> kv in tiles)
                {
                    var t = (Dictionary<string, object>)kv.Value;
                    TileProps.All[int.Parse(kv.Key)] = new TileProps
                    {
                        NameKey = VanillaData.Str(t, "nameKey"),
                        Solid = VanillaData.Bool(t, "tileSolid"),
                        SolidTop = VanillaData.Bool(t, "tileSolidTop"),
                        Table = VanillaData.Bool(t, "tileTable"),
                        FrameImportant = VanillaData.Bool(t, "tileFrameImportant"),
                        CountsAs = t.TryGetValue("countsAs", out object c) ? VanillaData.Ints(c) : null,
                    };
                }
            int[] water = VanillaData.Ints(VanillaData.Root?["waterTiles"]);
            if (water != null) { TileProps.WaterTiles.Clear(); foreach (int w in water) TileProps.WaterTiles.Add(w); }
            return All.Count > 0;
        }

        private static Placement ReadPlacement(Dictionary<string, object> p)
        {
            Placement main = ReadOne(p);
            var all = new List<Placement> { main };
            if (p.TryGetValue("alts", out object a) && a is List<object> alts)
                foreach (object o in alts)
                    if (o is Dictionary<string, object> d) all.Add(ReadOne(d));
            main.Variants = all.ToArray();
            return main;
        }

        private static Placement ReadOne(Dictionary<string, object> p) => new Placement
        {
            W = VanillaData.Int(p, "w", 1),
            H = VanillaData.Int(p, "h", 1),
            OriginX = VanillaData.Int(p, "ox"),
            OriginY = VanillaData.Int(p, "oy"),
            CoordWidth = VanillaData.Int(p, "cw", 16),
            CoordPadding = VanillaData.Int(p, "cp", 2),
            CoordHeights = VanillaData.Ints(p.TryGetValue("ch", out object ch) ? ch : null) ?? new[] { 16 },
            DrawYOffset = VanillaData.Int(p, "dy"),
            FrameX = VanillaData.Int(p, "fx"),
            FrameY = VanillaData.Int(p, "fy"),
            Bottom = VanillaData.Ints(p.TryGetValue("bottom", out object b) ? b : null),
            Top = VanillaData.Ints(p.TryGetValue("top", out object t) ? t : null),
            Left = VanillaData.Ints(p.TryGetValue("left", out object l) ? l : null),
            Right = VanillaData.Ints(p.TryGetValue("right", out object r) ? r : null),
            Wall = VanillaData.Bool(p, "wall"),
            Dir = VanillaData.Int(p, "dir"),
        };

        private static void Add(ItemDef d) => All[d.Type] = d;

        private static void AddFallback()
        {
            Add(new ItemDef { Type = 4, NameKey = "IronBroadsword", MaxStack = 1, Damage = 12, KnockBack = 5.5f, UseStyle = 1, UseAnimation = 20, UseTime = 20, Width = 24, Height = 28, Value = 1800, Melee = true });
            Add(new ItemDef { Type = 1, NameKey = "IronPickaxe", MaxStack = 1, Damage = 5, KnockBack = 2, UseStyle = 1, UseAnimation = 20, UseTime = 13, AutoReuse = true, UseTurn = true, Pick = 40, Width = 24, Height = 28, Value = 2000, Melee = true });
            Add(new ItemDef { Type = 7, NameKey = "IronHammer", MaxStack = 1, Damage = 7, KnockBack = 5.5f, UseStyle = 1, UseAnimation = 30, UseTime = 20, AutoReuse = true, UseTurn = true, Hammer = 40, Width = 24, Height = 28, Value = 1600, Melee = true });
            Add(new ItemDef { Type = 90, NameKey = "IronHelmet", MaxStack = 1, Defense = 2, HeadSlot = 2, Width = 18, Height = 18, Value = 3000 });
            Add(new ItemDef { Type = 81, NameKey = "IronChainmail", MaxStack = 1, Defense = 3, BodySlot = 2, Width = 18, Height = 18, Value = 5000 });
            Add(new ItemDef { Type = 77, NameKey = "IronGreaves", MaxStack = 1, Defense = 2, LegSlot = 2, Width = 18, Height = 18, Value = 4000 });
            Add(new ItemDef { Type = 20, NameKey = "CopperBar", Width = 20, Height = 20, Material = true });
            Add(new ItemDef { Type = 22, NameKey = "IronBar", Width = 20, Height = 20, Material = true });
            Add(new ItemDef { Type = 703, NameKey = "TinBar", Width = 20, Height = 20, Material = true });
            Add(new ItemDef { Type = 704, NameKey = "LeadBar", Width = 20, Height = 20, Material = true });
            Add(new ItemDef { Type = 58, NameKey = "Heart", MaxStack = 1, Width = 12, Height = 12 });
            Add(new ItemDef { Type = 71, NameKey = "CopperCoin", MaxStack = 100, Width = 10, Height = 10 });
            Add(new ItemDef { Type = 72, NameKey = "SilverCoin", MaxStack = 100, Width = 10, Height = 12 });
            Add(new ItemDef { Type = 73, NameKey = "GoldCoin", MaxStack = 100, Width = 10, Height = 12 });
            Add(new ItemDef { Type = 74, NameKey = "PlatinumCoin", MaxStack = 999, Width = 10, Height = 12 });
            AddBlock(2, "DirtBlock", 0, 12, 12);
            AddBlock(3, "StoneBlock", 1, 12, 12);
            AddBlock(9, "Wood", 30, 8, 10);
            foreach (int t in new[] { 0, 1, 30 }) TileProps.All[t] = new TileProps { Solid = true };
            foreach (ItemDef d in All.Values)
                if (d.MaxStack == 1 && (d.Damage > 0 || d.Accessory)) d.PrefixSet = Prefixes.GuessSet(d);
        }

        private static void AddBlock(int type, string key, int tile, int w, int h) =>
            Add(new ItemDef { Type = type, NameKey = key, UseStyle = 1, UseAnimation = 15, UseTime = 10, AutoReuse = true, UseTurn = true, Consumable = true, CreateTile = tile, Width = w, Height = h, Material = true });
    }
}
