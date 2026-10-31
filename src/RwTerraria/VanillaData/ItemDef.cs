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
        /// <summary>UseAmmo 为消耗的弹药类别，Ammo 为自身类别；0 为无。</summary>
        internal int UseAmmo, Ammo;
        internal bool NotAmmo;
        internal int Width, Height;
        internal int Rare;
        internal int Value, Defense, Crit, Mana, HealLife, HealMana, LifeRegen, ReuseDelay, BuffType, BuffTime;
        internal bool Material, Melee, Ranged, Magic, Summon, Vanity, Potion;
        internal int HeadSlot = -1, BodySlot = -1, LegSlot = -1;
        internal int FishingPole, Bait, TileWand = -1;
        /// <summary>手持发光贴图号，-1 为无；StringColor 为悠悠球线的颜料色号。</summary>
        internal int GlowMask = -1, StringColor;
        internal bool QuestItem, ExpertOnly;
        internal int WingSlot = -1;
        internal int MountType = -1;
        internal int BalloonSlot = -1, ShoeSlot = -1, BackSlot = -1, FrontSlot = -1, HandOnSlot = -1, HandOffSlot = -1, ShieldSlot = -1, NeckSlot = -1, FaceSlot = -1, WaistSlot = -1;
        internal string PrefixSet;
        internal byte Prefix;
        internal ItemDef Unprefixed;
        internal Placement Place;
        internal string DisplayName;
        internal RwItem Rw;
        /// <summary>换皮的原版物品号：装备与使用效果照它算；0 为不是换皮。</summary>
        internal int Reskin;
        internal int EquipType => Reskin > 0 ? Reskin : Type;
        /// <summary>开始使用时播的声音（泰拉 UseSound，null 为无），UseSoundPitch 为附加音调；SkipsInitialUseSound 为 ItemID.Sets 同名表。</summary>
        internal Audio.TerraSoundStyle UseSound;
        internal float UseSoundPitch;
        internal bool SkipsInitialUseSound;

        internal ItemDef Clone() => (ItemDef)MemberwiseClone();

        internal string Texture => Rw != null ? RwItems.AssetPrefix + Type : "Images/Item_" + Type;
        internal bool IsTool => Pick > 0 || Axe > 0 || Hammer > 0;

        private static readonly Dictionary<int, ItemDef> All = new Dictionary<int, ItemDef>();
        private static bool _loaded;

        internal static bool FromVanilla { get; private set; }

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
            FromVanilla = LoadVanilla();
            if (!FromVanilla) AddFallback();
            RwItems.Register(Add);
            Log.Info($"ItemDef: {All.Count} items, {TileProps.All.Count} tiles, vanilla {FromVanilla}");
        }

        private static bool LoadVanilla()
        {
            List<object> items = VanillaData.List("items");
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
                // 可带前缀的物品实际不会叠在一起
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

        private static Placement ReadPlacement(Dictionary<string, object> p) => new Placement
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
        };

        private static void Add(ItemDef d) => All[d.Type] = d;

        private static void AddFallback()
        {
            Add(new ItemDef { Type = 3507, NameKey = "CopperShortsword", MaxStack = 1, Damage = 5, KnockBack = 4, UseStyle = 13, UseAnimation = 13, UseTime = 13, Scale = 0.8f, Shoot = 938, ShootSpeed = 2.1f, NoMelee = true, NoUseGraphic = true, Width = 50, Height = 18, Melee = true });
            Add(new ItemDef { Type = 3509, NameKey = "CopperPickaxe", MaxStack = 1, Damage = 4, KnockBack = 2, UseStyle = 1, UseAnimation = 23, UseTime = 15, AutoReuse = true, UseTurn = true, Scale = 0.9f, Pick = 35, TileBoost = -1, Width = 24, Height = 28, Melee = true });
            Add(new ItemDef { Type = 3506, NameKey = "CopperAxe", MaxStack = 1, Damage = 3, KnockBack = 4.5f, UseStyle = 1, UseAnimation = 30, UseTime = 21, AutoReuse = true, UseTurn = true, Axe = 7, TileBoost = -1, Width = 24, Height = 28, Melee = true });
            Add(new ItemDef { Type = 39, NameKey = "WoodenBow", MaxStack = 1, Damage = 4, UseStyle = 5, UseAnimation = 30, UseTime = 30, Shoot = 1, ShootSpeed = 6.1f, UseAmmo = 40, NoMelee = true, Width = 12, Height = 28, Ranged = true });
            Add(new ItemDef { Type = 40, NameKey = "WoodenArrow", Damage = 5, KnockBack = 2, Shoot = 1, ShootSpeed = 3f, Consumable = true, Ammo = 40, Width = 10, Height = 28, Ranged = true });
            Add(new ItemDef { Type = 187, NameKey = "Flipper", MaxStack = 1, Rare = 1, Accessory = true, Width = 28, Height = 28 });
            Add(new ItemDef { Type = 953, NameKey = "ClimbingClaws", MaxStack = 1, Rare = 1, Accessory = true, Width = 16, Height = 24 });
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
