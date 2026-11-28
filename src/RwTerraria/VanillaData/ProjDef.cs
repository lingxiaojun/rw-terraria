using System.Collections.Generic;

namespace RwTerraria.VanillaDataSys
{
    internal sealed class ProjDef
    {
        internal int Type, Width = 10, Height = 10, AiStyle, Penetrate = 1, TimeLeft = 3600, ExtraUpdates, Alpha, Frames = 1;
        internal int LocalCooldown = -2, StaticCooldown = -1, TrailLength = 10, TrailingMode = -1, ArmorPenetration;
        internal bool TileCollide = true, IgnoreWater, Friendly, Hostile, Melee, Ranged, Magic, Minion, Sentry, LocalImmunity, StaticImmunity, OwnerHitCheck;
        internal bool Pet, Whip, Arrow, Sacrificable, TargetingFeature, NoMeleeSpeedScaling, MinionShot, SentryShot, DestroyedByWater;
        internal bool SingleHitImmunity, StopsAfterPenetrate;
        internal float MinionSlots, Scale = 1f, Light, YoyoLife = -1f, YoyoRange = 200f, YoyoSpeed = 10f, TagDamageScale = 1f;

        private string _texture;
        internal string Texture => _texture ?? "Images/Projectile_" + Type;

        private static Dictionary<int, ProjDef> _all;

        internal static ProjDef Get(int type)
        {
            if (_all == null) Load();
            return _all.TryGetValue(type, out ProjDef d) ? d : null;
        }

        private static void Load()
        {
            _all = new Dictionary<int, ProjDef>();
            _all[Items.RwItems.MirosShears] = new ProjDef { Type = Items.RwItems.MirosShears, AiStyle = 19, Width = 2, Height = 2,
                TileCollide = false, IgnoreWater = true, Friendly = true, Melee = true, OwnerHitCheck = true,
                LocalImmunity = true, LocalCooldown = -1, Penetrate = -1, TimeLeft = 120, TrailLength = 1 };
            foreach (int type in new[] { Items.RwItems.BlueRotHook, Items.RwItems.YellowRotHook, Items.RwItems.KingTuskHook })
                _all[type] = new ProjDef { Type = type, AiStyle = 7, Width = 10, Height = 10,
                    TileCollide = false, IgnoreWater = true, Penetrate = -1, TimeLeft = 36000 };
            List<object> rows = VanillaData.Take("projectiles");
            if (rows == null)
            {
                _all[1] = new ProjDef { Type = 1, AiStyle = 1, TimeLeft = 1200, Friendly = true, Ranged = true, Arrow = true };
                return;
            }
            foreach (object o in rows)
            {
                var r = (Dictionary<string, object>)o;
                var d = new ProjDef
                {
                    Type = VanillaData.Int(r, "id"),
                    Width = VanillaData.Int(r, "width"),
                    Height = VanillaData.Int(r, "height"),
                    AiStyle = VanillaData.Int(r, "aiStyle"),
                    Penetrate = VanillaData.Int(r, "penetrate", 1),
                    TimeLeft = VanillaData.Int(r, "timeLeft", 3600),
                    ExtraUpdates = VanillaData.Int(r, "extraUpdates"),
                    TileCollide = !r.ContainsKey("tileCollide") || VanillaData.Bool(r, "tileCollide"),
                    IgnoreWater = VanillaData.Bool(r, "ignoreWater"),
                    Friendly = VanillaData.Bool(r, "friendly"),
                    Hostile = VanillaData.Bool(r, "hostile"),
                    Sentry = VanillaData.Bool(r, "sentry"),
                    SingleHitImmunity = VanillaData.Bool(r, "appliesImmunityTimeOnSingleHits"),
                    StopsAfterPenetrate = VanillaData.Bool(r, "stopsDealingDamageAfterPenetrateHits"),
                    ArmorPenetration = VanillaData.Int(r, "armorPenetration"),
                    MinionShot = VanillaData.Bool(r, "MinionShot"),
                    SentryShot = VanillaData.Bool(r, "SentryShot"),
                    DestroyedByWater = VanillaData.Bool(r, "IsDestroyedByWater"),
                    Melee = VanillaData.Bool(r, "melee"),
                    Ranged = VanillaData.Bool(r, "ranged"),
                    Magic = VanillaData.Bool(r, "magic"),
                    Minion = VanillaData.Bool(r, "minion"),
                    MinionSlots = VanillaData.Float(r, "minionSlots"),
                    LocalImmunity = VanillaData.Bool(r, "usesLocalNPCImmunity"),
                    LocalCooldown = VanillaData.Int(r, "localNPCHitCooldown", -2),
                    StaticImmunity = VanillaData.Bool(r, "usesIDStaticNPCImmunity"),
                    StaticCooldown = VanillaData.Int(r, "idStaticNPCHitCooldown", -1),
                    OwnerHitCheck = VanillaData.Bool(r, "ownerHitCheck"),
                    Scale = VanillaData.Float(r, "scale", 1f),
                    Alpha = VanillaData.Int(r, "alpha"),
                    Light = VanillaData.Float(r, "light"),
                    Arrow = VanillaData.Bool(r, "arrow"),
                    Frames = VanillaData.Int(r, "frames", 1),
                    Pet = VanillaData.Bool(r, "pet"),
                    TrailLength = VanillaData.Int(r, "TrailCacheLength", 10),
                    TrailingMode = VanillaData.Int(r, "TrailingMode", -1),
                    YoyoLife = VanillaData.Float(r, "YoyosLifeTimeMultiplier", -1f),
                    YoyoRange = VanillaData.Float(r, "YoyosMaximumRange", 200f),
                    YoyoSpeed = VanillaData.Float(r, "YoyosTopSpeed", 10f),
                    Whip = VanillaData.Bool(r, "IsAWhip"),
                    TargetingFeature = VanillaData.Bool(r, "MinionTargetingFeature"),
                    Sacrificable = VanillaData.Bool(r, "MinionSacrificable"),
                    TagDamageScale = VanillaData.Float(r, "SummonTagDamageMultiplier", 1f),
                    NoMeleeSpeedScaling = VanillaData.Bool(r, "NoMeleeSpeedVelocityScaling"),
                };
                _all[d.Type] = d;
            }
            _all[Items.RwItems.PoisonNeedle] = new ProjDef { Type = Items.RwItems.PoisonNeedle, Width = 6, Height = 6, Friendly = true, Ranged = true, ExtraUpdates = 1, TimeLeft = 600 };
            _all[Items.RwItems.SpiderEgg] = new ProjDef { Type = Items.RwItems.SpiderEgg, Width = 12, Height = 12, Friendly = true, Ranged = true, TimeLeft = 300,
                _texture = "items/sprites/spider_egg.png" };
            // 三只合占一栏：加起来超过 1 会被当成超出召唤上限。
            if (_all.TryGetValue(390, out ProjDef venom))
            {
                var d = (ProjDef)venom.MemberwiseClone();
                d.Type = Items.RwItems.SwarmSpider;
                d.MinionSlots = 0.333f;
                d.TileCollide = false;
                _all[d.Type] = d;
            }
            _all[Items.RwItems.MirosEye] = new ProjDef { Type = Items.RwItems.MirosEye, Width = 2, Height = 2, TileCollide = false, IgnoreWater = true,
                Friendly = true, Ranged = true, Penetrate = -1, LocalImmunity = true, LocalCooldown = -1, TimeLeft = 2, TrailLength = 1 };
            _all[Items.RwItems.LeviathanMaw] = new ProjDef { Type = Items.RwItems.LeviathanMaw, Width = 2, Height = 2, TileCollide = false, IgnoreWater = true,
                Friendly = true, Magic = true, Penetrate = -1, TimeLeft = 2, TrailLength = 1 };
            for (int i = 0; i < 4; i++)
                if (_all.TryGetValue(625 + i, out ProjDef dragon))
                {
                    var centi = (ProjDef)dragon.MemberwiseClone();
                    centi.Type = Items.RwItems.CentiwingMinion + i;
                    centi.AiStyle = 0;
                    centi.LocalCooldown = 30;
                    _all[centi.Type] = centi;
                }
            if (_all.TryGetValue(841, out ProjDef leather))
            {
                var kelp = (ProjDef)leather.MemberwiseClone();
                kelp.Type = Items.RwItems.KelpWhip;
                kelp._texture = "items/sprites/kelp_whip_proj.png";
                _all[kelp.Type] = kelp;
            }
            _all[Items.RwItems.SpiderGland] = new ProjDef { Type = Items.RwItems.SpiderGland, Width = 8, Height = 8, Friendly = true, ExtraUpdates = 1, TimeLeft = 90,
                _texture = "Images/Projectile_472" };
        }
    }
}
